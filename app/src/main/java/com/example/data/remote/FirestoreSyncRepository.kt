package com.example.data.remote

import android.content.Context
import com.example.R
import com.example.data.local.CalendarEventEntity
import com.example.data.local.FocusSessionEntity
import com.example.data.local.StudyGoalEntity
import com.example.data.local.StudyTaskEntity
import com.example.model.AppSettings
import com.google.firebase.Firebase
import com.google.firebase.auth.FirebaseAuth
import com.google.firebase.auth.FirebaseUser
import com.google.firebase.auth.auth
import com.google.firebase.firestore.DocumentSnapshot
import com.google.firebase.firestore.FieldValue
import com.google.firebase.firestore.FirebaseFirestore
import com.google.firebase.firestore.FirebaseFirestoreException
import com.google.firebase.firestore.snapshots
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.catch
import kotlinx.coroutines.flow.emitAll
import kotlinx.coroutines.flow.flow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.tasks.await
import kotlin.math.max

class FirestoreSyncRepository(
    private val db: FirebaseFirestore,
    private val auth: FirebaseAuth = Firebase.auth
) {
    constructor(context: Context) : this(
        FirebaseFirestore.getInstance(
            context.applicationContext.getString(R.string.firestore_database_id)
        )
    )

    private fun requireUserId(): String {
        return auth.currentUser?.uid
            ?: throw IllegalStateException("User must be signed in with Google before accessing Firestore.")
    }

    private fun requireMatchingUser(expectedUserId: String): String {
        val uid = requireUserId()
        check(uid == expectedUserId) { "Signed-in user changed; refusing cross-user write." }
        return uid
    }

    // --- Real-Time Listeners (.snapshots() + ESTIMATE + two-tier CancellationException guard) ---

    fun observeUserProfile(userId: String): Flow<UserProfileDoc?> = flow {
        val uid = requireMatchingUser(userId)
        val path = "users/$uid"
        emitAll(
            db.collection("users").document(uid)
                .snapshots()
                .map { snapshot ->
                    snapshot.toObject(UserProfileDoc::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
                }
                .catch { error ->
                    logStreamErrorIfActive(error, uid, OperationType.GET, path)
                    throw error
                }
        )
    }

    fun observeStudyTasks(userId: String): Flow<List<CloudStudyTask>> = flow {
        val uid = requireMatchingUser(userId)
        val path = "users/$uid/studyTasks"
        emitAll(
            db.collection("users").document(uid).collection("studyTasks")
                .snapshots()
                .map { snapshot ->
                    snapshot.toObjects(CloudStudyTask::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
                }
                .catch { error ->
                    logStreamErrorIfActive(error, uid, OperationType.LIST, path)
                    throw error
                }
        )
    }

    fun observeFocusSessions(userId: String): Flow<List<CloudFocusSession>> = flow {
        val uid = requireMatchingUser(userId)
        val path = "users/$uid/focusSessions"
        emitAll(
            db.collection("users").document(uid).collection("focusSessions")
                .snapshots()
                .map { snapshot ->
                    snapshot.toObjects(CloudFocusSession::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
                }
                .catch { error ->
                    logStreamErrorIfActive(error, uid, OperationType.LIST, path)
                    throw error
                }
        )
    }

    fun observeCalendarEvents(userId: String): Flow<List<CloudCalendarEvent>> = flow {
        val uid = requireMatchingUser(userId)
        val path = "users/$uid/calendarEvents"
        emitAll(
            db.collection("users").document(uid).collection("calendarEvents")
                .snapshots()
                .map { snapshot ->
                    snapshot.toObjects(CloudCalendarEvent::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
                }
                .catch { error ->
                    logStreamErrorIfActive(error, uid, OperationType.LIST, path)
                    throw error
                }
        )
    }

    fun observeStudyGoals(userId: String): Flow<List<CloudStudyGoal>> = flow {
        val uid = requireMatchingUser(userId)
        val path = "users/$uid/studyGoals"
        emitAll(
            db.collection("users").document(uid).collection("studyGoals")
                .snapshots()
                .map { snapshot ->
                    snapshot.toObjects(CloudStudyGoal::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
                }
                .catch { error ->
                    logStreamErrorIfActive(error, uid, OperationType.LIST, path)
                    throw error
                }
        )
    }

    fun observePreferences(userId: String): Flow<CloudPreferences?> = flow {
        val uid = requireMatchingUser(userId)
        val path = "users/$uid/preferences/$PREF_DOC_ID"
        emitAll(
            db.collection("users").document(uid).collection("preferences").document(PREF_DOC_ID)
                .snapshots()
                .map { snapshot ->
                    snapshot.toObject(CloudPreferences::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
                }
                .catch { error ->
                    logStreamErrorIfActive(error, uid, OperationType.GET, path)
                    throw error
                }
        )
    }

    private fun logStreamErrorIfActive(error: Throwable, uid: String, op: OperationType, path: String) {
        val firestoreError = generateSequence(error) { it.cause }
            .filterIsInstance<FirebaseFirestoreException>()
            .firstOrNull()
        if (firestoreError == null && error is CancellationException) return
        val exceptionToLog = firestoreError ?: (error as? Exception)
        if (exceptionToLog != null && auth.currentUser?.uid == uid) {
            handleFirestoreError(exceptionToLog, op, path)
        }
    }

    // --- Profile & Mutations (Strict Rules Validation + Server Timestamps + Null Filtering) ---

    suspend fun ensureUserProfile(user: FirebaseUser): Result<Unit> {
        val docPath = "users/${user.uid}"
        return try {
            val uid = requireMatchingUser(user.uid)
            val docRef = db.collection("users").document(uid)
            val displayName = (user.displayName?.trim()?.take(80)).orEmpty().ifEmpty {
                user.email?.substringBefore("@")?.take(80)?.ifEmpty { "FocusFlow Student" } ?: "FocusFlow Student"
            }
            val email = user.email?.trim()?.take(160)?.ifBlank { null }
            val photoUrl = user.photoUrl?.toString()?.trim()?.take(500)?.ifBlank { null }

            val existing = docRef.get().await()
            if (existing.exists()) {
                val updateMap = mutableMapOf<String, Any?>(
                    "displayName" to displayName,
                    "email" to email,
                    "photoUrl" to photoUrl,
                    "lastSyncedAt" to FieldValue.serverTimestamp(),
                    "updatedAt" to FieldValue.serverTimestamp()
                ).filterValues { it != null } as Map<String, Any>
                docRef.update(updateMap).await()
            } else {
                val createMap = mutableMapOf<String, Any?>(
                    "userId" to uid,
                    "displayName" to displayName,
                    "email" to email,
                    "photoUrl" to photoUrl,
                    "lastSyncedAt" to FieldValue.serverTimestamp(),
                    "createdAt" to FieldValue.serverTimestamp(),
                    "updatedAt" to FieldValue.serverTimestamp()
                ).filterValues { it != null } as Map<String, Any>
                docRef.set(createMap).await()
            }
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.WRITE, docPath)
            Result.failure(e)
        }
    }

    suspend fun recordSyncHeartbeat(userId: String): Result<Unit> {
        val docPath = "users/$userId"
        return try {
            val uid = requireMatchingUser(userId)
            val docRef = db.collection("users").document(uid)
            if (docRef.get().await().exists()) {
                docRef.update(
                    mapOf(
                        "lastSyncedAt" to FieldValue.serverTimestamp(),
                        "updatedAt" to FieldValue.serverTimestamp()
                    )
                ).await()
            }
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.UPDATE, docPath)
            Result.failure(e)
        }
    }

    suspend fun upsertStudyTask(userId: String, task: StudyTaskEntity, subjectName: String): Result<Unit> {
        val docId = "task_${task.id}"
        val docPath = "users/$userId/studyTasks/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(task.id >= 1L) { "StudyTask localId must be >= 1" }
            val cleanTitle = task.title.trim().take(200).ifEmpty { "Study task" }
            val cleanSubject = subjectName.trim().take(80)
            val mins: Long? = task.estimatedMinutes?.toLong()?.coerceIn(1L, 600L)
            val dateKey = task.effectiveDateKey().trim().take(10)
            val dismissed = task.carryoverDismissed
            val status = task.status.name.takeIf { it in VALID_TASK_STATUS } ?: "PENDING"
            val origin = task.origin.name.takeIf { it in VALID_TASK_ORIGIN } ?: "MANUAL"

            val docRef = db.collection("users").document(uid).collection("studyTasks").document(docId)
            val existing = docRef.get().await()
            if (existing.exists()) {
                val updateMap = mutableMapOf<String, Any>(
                    "title" to cleanTitle,
                    "subjectName" to cleanSubject,
                    "estimatedMinutes" to (mins ?: FieldValue.delete()),
                    "scheduledDateKey" to dateKey,
                    "carryoverDismissed" to dismissed,
                    "status" to status,
                    "origin" to origin,
                    "updatedAt" to FieldValue.serverTimestamp()
                )
                docRef.update(updateMap).await()
            } else {
                val createMap = mutableMapOf<String, Any?>(
                    "localId" to task.id,
                    "title" to cleanTitle,
                    "subjectName" to cleanSubject,
                    "estimatedMinutes" to mins,
                    "scheduledDateKey" to dateKey,
                    "carryoverDismissed" to dismissed,
                    "status" to status,
                    "origin" to origin,
                    "createdAt" to FieldValue.serverTimestamp(),
                    "updatedAt" to FieldValue.serverTimestamp()
                ).filterValues { it != null } as Map<String, Any>
                docRef.set(createMap).await()
            }
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.WRITE, docPath)
            Result.failure(e)
        }
    }

    suspend fun deleteStudyTask(userId: String, localTaskId: Long): Result<Unit> {
        val docId = "task_$localTaskId"
        val docPath = "users/$userId/studyTasks/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(localTaskId >= 1L) { "StudyTask localId must be >= 1" }
            db.collection("users").document(uid).collection("studyTasks").document(docId).delete().await()
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.DELETE, docPath)
            Result.failure(e)
        }
    }

    suspend fun upsertFocusSession(userId: String, session: FocusSessionEntity): Result<Unit> {
        val docId = "session_${session.id}"
        val docPath = "users/$userId/focusSessions/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(session.id >= 1L) { "FocusSession localId must be >= 1" }
            val cleanLabel = session.label.trim().take(120).ifEmpty { "Focus session" }
            val mode = session.mode.name.takeIf { it in VALID_FOCUS_MODE } ?: "TIMED"
            val status = session.status.name.takeIf { it in VALID_SESSION_STATUS } ?: "ACTIVE"
            val plannedMins = session.plannedDurationMinutes?.toLong()?.coerceIn(1L, 720L)
            val startedMs = session.startedAt.coerceAtLeast(0L)
            val endedMs = session.endedAt?.let { max(startedMs, it) }
            val breakMs = session.breakMsCompleted.coerceAtLeast(0L)

            val docRef = db.collection("users").document(uid).collection("focusSessions").document(docId)
            val existing = docRef.get().await()
            if (existing.exists()) {
                val existingStatus = existing.getString("status") ?: "ACTIVE"
                if (existingStatus == "ACTIVE") {
                    val updateMap = mutableMapOf<String, Any?>(
                        "label" to cleanLabel,
                        "mode" to mode,
                        "status" to status,
                        "plannedDurationMinutes" to plannedMins,
                        "endedAtMs" to endedMs,
                        "breakMsCompleted" to breakMs,
                        "strictMode" to session.strictMode,
                        "updatedAt" to FieldValue.serverTimestamp()
                    ).filterValues { it != null } as Map<String, Any>
                    docRef.update(updateMap).await()
                } else {
                    // Terminal status lock: only update mutable metadata while keeping status & endedAtMs untouched
                    val updateMap = mutableMapOf<String, Any?>(
                        "label" to cleanLabel,
                        "plannedDurationMinutes" to plannedMins,
                        "breakMsCompleted" to breakMs,
                        "updatedAt" to FieldValue.serverTimestamp()
                    ).filterValues { it != null } as Map<String, Any>
                    docRef.update(updateMap).await()
                }
            } else {
                val createMap = mutableMapOf<String, Any?>(
                    "localId" to session.id,
                    "label" to cleanLabel,
                    "mode" to mode,
                    "status" to status,
                    "plannedDurationMinutes" to plannedMins,
                    "startedAtMs" to startedMs,
                    "endedAtMs" to endedMs,
                    "breakMsCompleted" to breakMs,
                    "strictMode" to session.strictMode,
                    "createdAt" to FieldValue.serverTimestamp(),
                    "updatedAt" to FieldValue.serverTimestamp()
                ).filterValues { it != null } as Map<String, Any>
                docRef.set(createMap).await()
            }
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.WRITE, docPath)
            Result.failure(e)
        }
    }

    suspend fun deleteFocusSession(userId: String, localSessionId: Long): Result<Unit> {
        val docId = "session_$localSessionId"
        val docPath = "users/$userId/focusSessions/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(localSessionId >= 1L) { "FocusSession localId must be >= 1" }
            db.collection("users").document(uid).collection("focusSessions").document(docId).delete().await()
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.DELETE, docPath)
            Result.failure(e)
        }
    }

    suspend fun upsertCalendarEvent(userId: String, event: CalendarEventEntity): Result<Unit> {
        val docId = "event_${event.id}"
        val docPath = "users/$userId/calendarEvents/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(event.id >= 1L) { "CalendarEvent localId must be >= 1" }
            val cleanTitle = event.title.trim().take(150).ifEmpty { "Study Block" }
            val cleanDesc = event.description.trim().take(500)
            val eventType = event.eventType.takeIf { it in VALID_EVENT_TYPE } ?: "STUDY"
            val startMs = event.startDateTime.coerceAtLeast(0L)
            val endMs = max(startMs, event.endDateTime)
            val mins = event.durationMinutes.toLong().coerceIn(1L, 1440L)
            val status = event.status.takeIf { it in VALID_EVENT_STATUS } ?: "PENDING"

            val docRef = db.collection("users").document(uid).collection("calendarEvents").document(docId)
            val existing = docRef.get().await()
            if (existing.exists()) {
                docRef.update(
                    mapOf(
                        "title" to cleanTitle,
                        "description" to cleanDesc,
                        "eventType" to eventType,
                        "startDateTime" to startMs,
                        "endDateTime" to endMs,
                        "durationMinutes" to mins,
                        "status" to status,
                        "updatedAt" to FieldValue.serverTimestamp()
                    )
                ).await()
            } else {
                docRef.set(
                    mapOf(
                        "localId" to event.id,
                        "title" to cleanTitle,
                        "description" to cleanDesc,
                        "eventType" to eventType,
                        "startDateTime" to startMs,
                        "endDateTime" to endMs,
                        "durationMinutes" to mins,
                        "status" to status,
                        "createdAt" to FieldValue.serverTimestamp(),
                        "updatedAt" to FieldValue.serverTimestamp()
                    )
                ).await()
            }
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.WRITE, docPath)
            Result.failure(e)
        }
    }

    suspend fun deleteCalendarEvent(userId: String, localEventId: Long): Result<Unit> {
        val docId = "event_$localEventId"
        val docPath = "users/$userId/calendarEvents/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(localEventId >= 1L) { "CalendarEvent localId must be >= 1" }
            db.collection("users").document(uid).collection("calendarEvents").document(docId).delete().await()
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.DELETE, docPath)
            Result.failure(e)
        }
    }

    suspend fun upsertStudyGoal(userId: String, goal: StudyGoalEntity): Result<Unit> {
        val docId = "goal_${goal.id}"
        val docPath = "users/$userId/studyGoals/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(goal.id >= 1L) { "StudyGoal localId must be >= 1" }
            val cleanTitle = goal.title.trim().take(150).ifEmpty { "Study Goal" }
            val totalTarget = goal.totalTarget.toLong().coerceIn(1L, 100000L)
            val completedTarget = goal.completedTarget.toLong().coerceIn(0L, 100000L)
            val cleanUnit = goal.unit.trim().take(40).ifEmpty { "questions" }
            val startDate = goal.startDate.coerceAtLeast(0L)
            val endDate = max(startDate, goal.endDate)
            val dailyTarget = goal.dailyTarget.toLong().coerceIn(1L, 10000L)
            val estMinutes = goal.estimatedTotalMinutes.toLong().coerceIn(1L, 100000L)
            val status = goal.status.takeIf { it in VALID_GOAL_STATUS } ?: "ACTIVE"

            val docRef = db.collection("users").document(uid).collection("studyGoals").document(docId)
            val existing = docRef.get().await()
            if (existing.exists()) {
                val existingStatus = existing.getString("status") ?: "ACTIVE"
                val finalStatus = if (existingStatus == "ACTIVE") status else existingStatus
                docRef.update(
                    mapOf(
                        "title" to cleanTitle,
                        "totalTarget" to totalTarget,
                        "completedTarget" to completedTarget,
                        "unit" to cleanUnit,
                        "startDate" to startDate,
                        "endDate" to endDate,
                        "dailyTarget" to dailyTarget,
                        "estimatedTotalMinutes" to estMinutes,
                        "status" to finalStatus,
                        "updatedAt" to FieldValue.serverTimestamp()
                    )
                ).await()
            } else {
                docRef.set(
                    mapOf(
                        "localId" to goal.id,
                        "title" to cleanTitle,
                        "totalTarget" to totalTarget,
                        "completedTarget" to completedTarget,
                        "unit" to cleanUnit,
                        "startDate" to startDate,
                        "endDate" to endDate,
                        "dailyTarget" to dailyTarget,
                        "estimatedTotalMinutes" to estMinutes,
                        "status" to status,
                        "createdAt" to FieldValue.serverTimestamp(),
                        "updatedAt" to FieldValue.serverTimestamp()
                    )
                ).await()
            }
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.WRITE, docPath)
            Result.failure(e)
        }
    }

    suspend fun upsertPreferences(userId: String, settings: AppSettings): Result<Unit> {
        val docPath = "users/$userId/preferences/$PREF_DOC_ID"
        return try {
            val uid = requireMatchingUser(userId)
            val wifiCode = settings.wifiSyncCode.trim().take(32).ifEmpty { "FF-4821" }
            val docRef = db.collection("users").document(uid).collection("preferences").document(PREF_DOC_ID)
            val existing = docRef.get().await()
            if (existing.exists()) {
                docRef.update(
                    mapOf(
                        "themeMode" to settings.themeMode.name,
                        "strictDefault" to settings.strictDefault,
                        "assistantBubbleEnabled" to settings.assistantBubbleEnabled,
                        "autoSummaryEnabled" to settings.autoSummaryEnabled,
                        "voiceOfflineOnly" to settings.voiceOfflineOnly,
                        "blockYoutubeShorts" to settings.blockYoutubeShorts.name,
                        "wifiSyncCode" to wifiCode,
                        "updatedAt" to FieldValue.serverTimestamp()
                    )
                ).await()
            } else {
                docRef.set(
                    mapOf(
                        "themeMode" to settings.themeMode.name,
                        "strictDefault" to settings.strictDefault,
                        "assistantBubbleEnabled" to settings.assistantBubbleEnabled,
                        "autoSummaryEnabled" to settings.autoSummaryEnabled,
                        "voiceOfflineOnly" to settings.voiceOfflineOnly,
                        "blockYoutubeShorts" to settings.blockYoutubeShorts.name,
                        "wifiSyncCode" to wifiCode,
                        "createdAt" to FieldValue.serverTimestamp(),
                        "updatedAt" to FieldValue.serverTimestamp()
                    )
                ).await()
            }
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.WRITE, docPath)
            Result.failure(e)
        }
    }

    suspend fun fetchAllCloudSnapshotOnce(userId: String): Result<CloudPullPayload> {
        val basePath = "users/$userId"
        return try {
            val uid = requireMatchingUser(userId)
            val userDoc = db.collection("users").document(uid)
            val tasks = userDoc.collection("studyTasks").get().await()
                .toObjects(CloudStudyTask::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
            val sessions = userDoc.collection("focusSessions").get().await()
                .toObjects(CloudFocusSession::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
            val events = userDoc.collection("calendarEvents").get().await()
                .toObjects(CloudCalendarEvent::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
            val goals = userDoc.collection("studyGoals").get().await()
                .toObjects(CloudStudyGoal::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
            val prefs = userDoc.collection("preferences").document(PREF_DOC_ID).get().await()
                .toObject(CloudPreferences::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
            Result.success(CloudPullPayload(tasks, sessions, events, goals, prefs))
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.LIST, basePath)
            Result.failure(e)
        }
    }

    data class CloudPullPayload(
        val tasks: List<CloudStudyTask>,
        val sessions: List<CloudFocusSession>,
        val events: List<CloudCalendarEvent>,
        val goals: List<CloudStudyGoal>,
        val preferences: CloudPreferences?
    )

    private companion object {
        const val PREF_DOC_ID = "workspace"
        val VALID_TASK_STATUS = setOf("PENDING", "DONE")
        val VALID_TASK_ORIGIN = setOf("MANUAL", "AI_TEXT", "AI_VOICE")
        val VALID_FOCUS_MODE = setOf("TIMED", "OPEN_ENDED")
        val VALID_SESSION_STATUS = setOf("ACTIVE", "COMPLETED", "ABANDONED")
        val VALID_EVENT_TYPE = setOf("STUDY", "PW_CLASS", "SCHOOL_CLASS", "HOLIDAY", "REVISION", "BREAK", "OTHER")
        val VALID_EVENT_STATUS = setOf("PENDING", "COMPLETED", "RESCHEDULED", "CANCELLED")
        val VALID_GOAL_STATUS = setOf("ACTIVE", "COMPLETED", "ARCHIVED")
    }
}
