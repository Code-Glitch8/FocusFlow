package com.example.data.remote

import com.example.data.local.FocusSessionEntity
import com.google.firebase.Firebase
import com.google.firebase.auth.auth
import com.google.firebase.firestore.FieldValue
import com.google.firebase.firestore.FirebaseFirestore
import com.google.firebase.firestore.snapshots
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.emitAll
import kotlinx.coroutines.flow.flow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.tasks.await
import java.util.UUID

data class FocusClockDevice(
    val deviceId: String,
    val online: Boolean = false,
    val lastAckCommandId: String = ""
)

/**
 * Pairs ESP8266 devices that authenticate with Firebase Anonymous Authentication.
 * The device receives access only to its own registry entry, its paired command
 * document, and focus sessions explicitly tagged with its sourceDeviceId.
 */
class FocusClockSyncRepository(
    private val firestore: FirebaseFirestore
) {
    private fun requireOwner(userId: String) {
        check(Firebase.auth.currentUser?.uid == userId) {
            "Sign in to the matching FocusFlow account before managing a Focus Clock."
        }
    }

    private fun validateDeviceId(deviceId: String): String {
        val clean = deviceId.trim()
        require(clean.matches(Regex("^[A-Za-z0-9_-]{20,128}$"))) {
            "Enter the complete Firebase device UID printed by the ESP8266."
        }
        return clean
    }

    fun observePairedDevices(userId: String): Flow<List<FocusClockDevice>> = flow {
        requireOwner(userId)
        emitAll(
            firestore.collection("users").document(userId).collection("focusDevices")
                .snapshots()
                .map { snapshot ->
                    snapshot.documents.map { doc ->
                        FocusClockDevice(
                            deviceId = doc.getString("deviceId") ?: doc.id,
                            online = doc.getBoolean("online") ?: false,
                            lastAckCommandId = doc.getString("lastAckCommandId").orEmpty()
                        )
                    }
                }
        )
    }

    suspend fun pairDevice(userId: String, rawDeviceId: String) {
        requireOwner(userId)
        val deviceId = validateDeviceId(rawDeviceId)
        val registryRef = firestore.collection("deviceRegistry").document(deviceId)
        // A conflicting pairing is rejected by Firestore Security Rules. Avoid a
        // pre-read because an unpaired UID must not be readable by other accounts.
        val deviceRef = firestore.collection("users").document(userId)
            .collection("focusDevices").document(deviceId)
        val batch = firestore.batch()
        batch.set(
            registryRef,
            mapOf(
                "deviceId" to deviceId,
                "ownerUid" to userId,
                "enabled" to true,
                "updatedAt" to FieldValue.serverTimestamp()
            )
        )
        batch.set(
            deviceRef,
            mapOf(
                "deviceId" to deviceId,
                "enabled" to true,
                "online" to false,
                "lastAckCommandId" to "",
                "pairedAt" to FieldValue.serverTimestamp(),
                "updatedAt" to FieldValue.serverTimestamp()
            )
        )
        batch.commit().await()
    }

    suspend fun unpairDevice(userId: String, rawDeviceId: String) {
        requireOwner(userId)
        val deviceId = validateDeviceId(rawDeviceId)
        val batch = firestore.batch()
        batch.delete(
            firestore.collection("deviceRegistry").document(deviceId)
        )
        batch.delete(
            firestore.collection("users").document(userId)
                .collection("focusDevices").document(deviceId)
        )
        batch.delete(
            firestore.collection("users").document(userId)
                .collection("focusDevices").document(deviceId)
                .collection("commands").document("current")
        )
        batch.commit().await()
    }

    /**
     * Sends the phone-side callback only after Android has received a completed session
     * from Firestore. The ESP8266 polls this device document before displaying SESSION SAVED.
     */
    fun observeAndAcknowledgeCompletedSessions(userId: String): Flow<Unit> = flow {
        requireOwner(userId)
        val acknowledgedThisRun = mutableSetOf<String>()
        emitAll(
            firestore.collection("users").document(userId).collection("focusSessions")
                .snapshots()
                .map { snapshot ->
                    snapshot.documents.forEach { session ->
                        val sourceDeviceId = session.getString("sourceDeviceId")
                        val status = session.getString("status")
                        if (
                            !sourceDeviceId.isNullOrBlank() &&
                            status in setOf("COMPLETED", "ABANDONED") &&
                            session.id !in acknowledgedThisRun
                        ) {
                            val ackResult = runCatching {
                                firestore.collection("users").document(userId)
                                    .collection("focusDevices").document(sourceDeviceId)
                                    .update(
                                        mapOf(
                                            "lastSessionAckId" to session.id,
                                            "lastSessionAckAt" to FieldValue.serverTimestamp(),
                                            "updatedAt" to FieldValue.serverTimestamp()
                                        )
                                    ).await()
                            }
                            if (ackResult.isSuccess) acknowledgedThisRun.add(session.id)
                        }
                    }
                    Unit
                }
        )
    }

    suspend fun publishStartCommand(
        userId: String,
        deviceId: String,
        session: FocusSessionEntity
    ): String {
        requireOwner(userId)
        val cleanDeviceId = validateDeviceId(deviceId)
        val commandId = UUID.randomUUID().toString()
        val sessionRef = firestore.collection("users").document(userId)
            .collection("focusSessions").document("session_${session.id}")

        // This tag grants only the paired device permission to finish this particular session.
        sessionRef.update("sourceDeviceId", cleanDeviceId).await()

        val command = mutableMapOf<String, Any>(
            "commandId" to commandId,
            "action" to "START",
            "sessionDocumentId" to "session_${session.id}",
            "sessionLocalId" to session.id,
            "mode" to session.mode.name,
            "label" to session.label.take(120),
            "startedAtMs" to session.startedAt,
            "strictMode" to session.strictMode,
            "issuedAtMs" to System.currentTimeMillis(),
            "createdAt" to FieldValue.serverTimestamp()
        )
        session.plannedDurationMinutes?.let {
            command["plannedDurationMinutes"] = it
        }

        firestore.collection("users").document(userId)
            .collection("focusDevices").document(cleanDeviceId)
            .collection("commands").document("current")
            .set(command).await()
        return commandId
    }

    suspend fun publishStopCommand(
        userId: String,
        deviceId: String,
        sessionId: Long,
        endedAtMs: Long
    ): String {
        requireOwner(userId)
        val cleanDeviceId = validateDeviceId(deviceId)
        val commandId = UUID.randomUUID().toString()
        val command = mapOf(
            "commandId" to commandId,
            "action" to "STOP",
            "sessionDocumentId" to "session_$sessionId",
            "sessionLocalId" to sessionId,
            "endedAtMs" to endedAtMs,
            "issuedAtMs" to System.currentTimeMillis(),
            "createdAt" to FieldValue.serverTimestamp()
        )
        firestore.collection("users").document(userId)
            .collection("focusDevices").document(cleanDeviceId)
            .collection("commands").document("current")
            .set(command).await()
        return commandId
    }
}
