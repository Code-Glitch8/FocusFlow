package com.example.data.remote

import android.content.Context
import com.example.R
import com.example.data.local.BreakConfigEntity
import com.example.data.local.CalendarEventEntity
import com.example.data.local.ChapterEntity
import com.example.data.local.DashboardWidgetEntity
import com.example.data.local.FocusSessionEntity
import com.example.data.local.PresetEntity
import com.example.data.local.PresetTaskEntity
import com.example.data.local.SessionSummaryEntity
import com.example.data.local.SessionTaskEntity
import com.example.data.local.StudyGoalEntity
import com.example.data.local.StudyTaskEntity
import com.example.data.local.SubjectEntity
import com.example.data.local.SubtaskEntity
import com.example.model.AppCategory
import com.example.model.AppSettings
import com.example.model.WidgetPresetTask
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

    fun observeDashboardWidgets(userId: String): Flow<List<CloudDashboardWidget>> = flow {
        val uid = requireMatchingUser(userId)
        val path = "users/$uid/dashboardWidgets"
        emitAll(
            db.collection("users").document(uid).collection("dashboardWidgets")
                .snapshots()
                .map { snapshot ->
                    snapshot.toObjects(CloudDashboardWidget::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
                }
                .catch { error ->
                    logStreamErrorIfActive(error, uid, OperationType.LIST, path)
                    throw error
                }
        )
    }

    fun observeSubjects(userId: String): Flow<List<CloudSubject>> = flow {
        val uid = requireMatchingUser(userId)
        val path = "users/$uid/subjects"
        emitAll(
            db.collection("users").document(uid).collection("subjects")
                .snapshots()
                .map { snapshot ->
                    snapshot.toObjects(CloudSubject::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
                }
                .catch { error ->
                    logStreamErrorIfActive(error, uid, OperationType.LIST, path)
                    throw error
                }
        )
    }

    fun observeChapters(userId: String): Flow<List<CloudChapter>> = flow {
        val uid = requireMatchingUser(userId)
        val path = "users/$uid/chapters"
        emitAll(
            db.collection("users").document(uid).collection("chapters")
                .snapshots()
                .map { snapshot ->
                    snapshot.toObjects(CloudChapter::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
                }
                .catch { error ->
                    logStreamErrorIfActive(error, uid, OperationType.LIST, path)
                    throw error
                }
        )
    }

    fun observePresets(userId: String): Flow<List<CloudPreset>> = flow {
        val uid = requireMatchingUser(userId)
        val path = "users/$uid/presets"
        emitAll(
            db.collection("users").document(uid).collection("presets")
                .snapshots()
                .map { snapshot ->
                    snapshot.toObjects(CloudPreset::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
                }
                .catch { error ->
                    logStreamErrorIfActive(error, uid, OperationType.LIST, path)
                    throw error
                }
        )
    }

    fun observeShieldRules(userId: String): Flow<List<CloudShieldRule>> = flow {
        val uid = requireMatchingUser(userId)
        val path = "users/$uid/shieldRules"
        emitAll(
            db.collection("users").document(uid).collection("shieldRules")
                .snapshots()
                .map { snapshot ->
                    snapshot.toObjects(CloudShieldRule::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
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

    suspend fun upsertStudyTask(
        userId: String,
        task: StudyTaskEntity,
        subjectName: String,
        subtasks: List<SubtaskEntity> = emptyList()
    ): Result<Unit> {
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
            val completedAtMs = task.completedAt?.coerceAtLeast(0L)
            val subtaskMaps = subtasks.sortedBy { it.sortOrder }.take(50).mapIndexed { idx, sub ->
                mapOf(
                    "title" to sub.title.trim().take(160).ifEmpty { "Step ${idx + 1}" },
                    "done" to sub.done,
                    "sortOrder" to idx.toLong()
                )
            }

            val docRef = db.collection("users").document(uid).collection("studyTasks").document(docId)
            val existing = docRef.get().await()
            if (existing.exists()) {
                val updateMap = mutableMapOf<String, Any>(
                    "title" to cleanTitle,
                    "subjectName" to cleanSubject,
                    "estimatedMinutes" to (mins ?: FieldValue.delete()),
                    "scheduledDateKey" to dateKey,
                    "carryoverDismissed" to dismissed,
                    "subtasks" to subtaskMaps,
                    "completedAtMs" to (completedAtMs ?: FieldValue.delete()),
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
                    "subtasks" to subtaskMaps,
                    "completedAtMs" to completedAtMs,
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

    suspend fun upsertFocusSession(
        userId: String,
        session: FocusSessionEntity,
        summary: SessionSummaryEntity? = null,
        sessionTasks: List<SessionTaskEntity> = emptyList(),
        subjectNamesById: Map<Long, String> = emptyMap()
    ): Result<Unit> {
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
            val cleanSummaryText = summary?.summaryText?.trim()?.take(4000)?.ifBlank { null }
            val cleanSummaryProvider = summary?.providerUsed?.trim()?.take(120)?.ifBlank { null }
            val taskMaps = sessionTasks.sortedBy { it.sortOrder }.take(50).mapIndexed { idx, st ->
                mutableMapOf<String, Any?>(
                    "localId" to st.id,
                    "studyTaskId" to st.studyTaskId,
                    "title" to st.title.trim().take(200).ifEmpty { "Task ${idx + 1}" },
                    "subjectName" to (st.subjectId?.let { subjectNamesById[it] } ?: ""),
                    "estimatedMinutes" to st.estimatedMinutes.toLong().coerceIn(1L, 600L),
                    "completed" to st.completed,
                    "sortOrder" to idx.toLong()
                ).filterValues { it != null }
            }

            val docRef = db.collection("users").document(uid).collection("focusSessions").document(docId)
            val existing = docRef.get().await()
            if (existing.exists()) {
                val existingStatus = existing.getString("status") ?: "ACTIVE"
                if (existingStatus == "ACTIVE") {
                    val updateMap = mutableMapOf<String, Any>(
                        "label" to cleanLabel,
                        "mode" to mode,
                        "status" to status,
                        "plannedDurationMinutes" to (plannedMins ?: FieldValue.delete()),
                        "endedAtMs" to (endedMs ?: FieldValue.delete()),
                        "breakMsCompleted" to breakMs,
                        "strictMode" to session.strictMode,
                        "summaryText" to (cleanSummaryText ?: FieldValue.delete()),
                        "summaryProvider" to (cleanSummaryProvider ?: FieldValue.delete()),
                        "sessionTasks" to taskMaps,
                        "updatedAt" to FieldValue.serverTimestamp()
                    )
                    docRef.update(updateMap).await()
                } else {
                    val updateMap = mutableMapOf<String, Any>(
                        "label" to cleanLabel,
                        "plannedDurationMinutes" to (plannedMins ?: FieldValue.delete()),
                        "breakMsCompleted" to breakMs,
                        "summaryText" to (cleanSummaryText ?: FieldValue.delete()),
                        "summaryProvider" to (cleanSummaryProvider ?: FieldValue.delete()),
                        "sessionTasks" to taskMaps,
                        "updatedAt" to FieldValue.serverTimestamp()
                    )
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
                    "summaryText" to cleanSummaryText,
                    "summaryProvider" to cleanSummaryProvider,
                    "sessionTasks" to taskMaps,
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

    suspend fun upsertDashboardWidget(
        userId: String,
        widget: DashboardWidgetEntity,
        subjectName: String?,
        presetTasks: List<WidgetPresetTask>
    ): Result<Unit> {
        val docId = "widget_${widget.id}"
        val docPath = "users/$userId/dashboardWidgets/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(widget.id >= 1L) { "DashboardWidget localId must be >= 1" }
            val cleanTitle = widget.title.trim().take(120).ifEmpty { "Focus Widget" }
            val durationMins = widget.durationMinutes?.toLong()?.coerceIn(1L, 720L)
            val cleanSubjectName = subjectName?.trim()?.take(80)?.ifBlank { null }
            val sortOrder = widget.sortOrder.toLong().coerceIn(0L, 1000L)
            val taskMaps = presetTasks.take(30).map { wt ->
                mapOf(
                    "title" to wt.title.trim().take(160).ifEmpty { "Focus Task" },
                    "estimatedMinutes" to wt.estimatedMinutes.toLong().coerceIn(1L, 360L)
                )
            }

            val docRef = db.collection("users").document(uid).collection("dashboardWidgets").document(docId)
            val existing = docRef.get().await()
            if (existing.exists()) {
                val updateMap = mutableMapOf<String, Any>(
                    "title" to cleanTitle,
                    "type" to widget.type.name,
                    "action" to widget.action.name,
                    "icon" to widget.icon.name,
                    "accent" to widget.accent.name,
                    "size" to widget.size.name,
                    "mode" to widget.mode.name,
                    "durationMinutes" to (durationMins ?: FieldValue.delete()),
                    "strictMode" to widget.strictMode,
                    "subjectName" to (cleanSubjectName ?: FieldValue.delete()),
                    "progressRange" to widget.progressRange.name,
                    "sortOrder" to sortOrder,
                    "enabled" to true,
                    "presetTasks" to taskMaps,
                    "updatedAt" to FieldValue.serverTimestamp()
                )
                docRef.update(updateMap).await()
            } else {
                val createMap = mutableMapOf<String, Any?>(
                    "localId" to widget.id,
                    "title" to cleanTitle,
                    "type" to widget.type.name,
                    "action" to widget.action.name,
                    "icon" to widget.icon.name,
                    "accent" to widget.accent.name,
                    "size" to widget.size.name,
                    "mode" to widget.mode.name,
                    "durationMinutes" to durationMins,
                    "strictMode" to widget.strictMode,
                    "subjectName" to cleanSubjectName,
                    "progressRange" to widget.progressRange.name,
                    "sortOrder" to sortOrder,
                    "enabled" to true,
                    "presetTasks" to taskMaps,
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

    suspend fun deleteDashboardWidget(userId: String, localWidgetId: Long): Result<Unit> {
        val docId = "widget_$localWidgetId"
        val docPath = "users/$userId/dashboardWidgets/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(localWidgetId >= 1L) { "DashboardWidget localId must be >= 1" }
            db.collection("users").document(uid).collection("dashboardWidgets").document(docId).delete().await()
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.DELETE, docPath)
            Result.failure(e)
        }
    }

    suspend fun upsertSubject(userId: String, subject: SubjectEntity): Result<Unit> {
        val docId = "subject_${subject.id}"
        val docPath = "users/$userId/subjects/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(subject.id >= 1L) { "Subject localId must be >= 1" }
            val cleanName = subject.name.trim().take(80).ifEmpty { "Subject" }
            val sortOrder = subject.sortOrder.toLong().coerceIn(0L, 1000L)
            val docRef = db.collection("users").document(uid).collection("subjects").document(docId)
            val existing = docRef.get().await()
            if (existing.exists()) {
                docRef.update(
                    mapOf(
                        "name" to cleanName,
                        "sortOrder" to sortOrder,
                        "updatedAt" to FieldValue.serverTimestamp()
                    )
                ).await()
            } else {
                docRef.set(
                    mapOf(
                        "localId" to subject.id,
                        "name" to cleanName,
                        "builtIn" to subject.builtIn,
                        "sortOrder" to sortOrder,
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

    suspend fun deleteSubject(userId: String, localSubjectId: Long): Result<Unit> {
        val docId = "subject_$localSubjectId"
        val docPath = "users/$userId/subjects/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(localSubjectId >= 1L) { "Subject localId must be >= 1" }
            db.collection("users").document(uid).collection("subjects").document(docId).delete().await()
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.DELETE, docPath)
            Result.failure(e)
        }
    }

    suspend fun upsertChapter(
        userId: String,
        chapter: ChapterEntity,
        subjectName: String,
        confidence: Int?
    ): Result<Unit> {
        val docId = "chapter_${chapter.id}"
        val docPath = "users/$userId/chapters/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(chapter.id >= 1L && chapter.subjectId >= 1L) { "Chapter & Subject localId must be >= 1" }
            val cleanSubject = subjectName.trim().take(80).ifEmpty { "Subject" }
            val cleanName = chapter.name.trim().take(150).ifEmpty { "Chapter" }
            val sortOrder = chapter.sortOrder.toLong().coerceIn(0L, 1000L)
            val conf = confidence?.toLong()?.coerceIn(1L, 5L)

            val docRef = db.collection("users").document(uid).collection("chapters").document(docId)
            val existing = docRef.get().await()
            if (existing.exists()) {
                val updateMap = mutableMapOf<String, Any>(
                    "subjectLocalId" to chapter.subjectId,
                    "subjectName" to cleanSubject,
                    "name" to cleanName,
                    "sortOrder" to sortOrder,
                    "confidence" to (conf ?: FieldValue.delete()),
                    "updatedAt" to FieldValue.serverTimestamp()
                )
                docRef.update(updateMap).await()
            } else {
                val createMap = mutableMapOf<String, Any?>(
                    "localId" to chapter.id,
                    "subjectLocalId" to chapter.subjectId,
                    "subjectName" to cleanSubject,
                    "name" to cleanName,
                    "sortOrder" to sortOrder,
                    "confidence" to conf,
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

    suspend fun deleteChapter(userId: String, localChapterId: Long): Result<Unit> {
        val docId = "chapter_$localChapterId"
        val docPath = "users/$userId/chapters/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(localChapterId >= 1L) { "Chapter localId must be >= 1" }
            db.collection("users").document(uid).collection("chapters").document(docId).delete().await()
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.DELETE, docPath)
            Result.failure(e)
        }
    }

    suspend fun upsertPreset(
        userId: String,
        preset: PresetEntity,
        subjectNames: List<String>,
        tasks: List<PresetTaskEntity>
    ): Result<Unit> {
        val docId = "preset_${preset.id}"
        val docPath = "users/$userId/presets/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(preset.id >= 1L) { "Preset localId must be >= 1" }
            val cleanName = preset.name.trim().take(120).ifEmpty { "Saved routine" }
            val mode = preset.mode.name.takeIf { it in VALID_FOCUS_MODE } ?: "TIMED"
            val mins = preset.plannedDurationMinutes?.toLong()?.coerceIn(1L, 720L)
            val cleanSubjects = subjectNames.map { it.trim().take(80) }.filter { it.isNotEmpty() }.distinct().take(30)
            val taskMaps = tasks.sortedBy { it.sortOrder }.take(50).map { pt ->
                mapOf(
                    "title" to pt.title.trim().take(160).ifEmpty { "Task" },
                    "estimatedMinutes" to pt.estimatedMinutes.toLong().coerceIn(1L, 360L)
                )
            }

            val docRef = db.collection("users").document(uid).collection("presets").document(docId)
            val existing = docRef.get().await()
            if (existing.exists()) {
                val updateMap = mutableMapOf<String, Any>(
                    "name" to cleanName,
                    "mode" to mode,
                    "plannedDurationMinutes" to (mins ?: FieldValue.delete()),
                    "strictMode" to preset.strictMode,
                    "subjectNames" to cleanSubjects,
                    "tasks" to taskMaps,
                    "updatedAt" to FieldValue.serverTimestamp()
                )
                docRef.update(updateMap).await()
            } else {
                val createMap = mutableMapOf<String, Any?>(
                    "localId" to preset.id,
                    "name" to cleanName,
                    "mode" to mode,
                    "plannedDurationMinutes" to mins,
                    "strictMode" to preset.strictMode,
                    "subjectNames" to cleanSubjects,
                    "tasks" to taskMaps,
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

    suspend fun deletePreset(userId: String, localPresetId: Long): Result<Unit> {
        val docId = "preset_$localPresetId"
        val docPath = "users/$userId/presets/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            require(localPresetId >= 1L) { "Preset localId must be >= 1" }
            db.collection("users").document(uid).collection("presets").document(docId).delete().await()
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.DELETE, docPath)
            Result.failure(e)
        }
    }

    suspend fun upsertShieldRule(
        userId: String,
        identifier: String,
        label: String,
        category: AppCategory,
        ruleType: String,
        blockedDuringBreak: Boolean
    ): Result<Unit> {
        val cleanId = identifier.trim().take(200)
        require(cleanId.isNotEmpty()) { "Shield identifier cannot be blank" }
        val docId = androidShieldDocId(ruleType, cleanId)
        val docPath = "users/$userId/shieldRules/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            val cleanLabel = label.trim().take(120).ifEmpty { cleanId }
            val safeRuleType = if (ruleType == "ALLOWED") "ALLOWED" else "BLOCKED"
            val docRef = db.collection("users").document(uid).collection("shieldRules").document(docId)
            val existing = docRef.get().await()
            if (existing.exists()) {
                docRef.update(
                    mapOf(
                        "label" to cleanLabel,
                        "category" to category.name,
                        "ruleType" to safeRuleType,
                        "blockedDuringBreak" to blockedDuringBreak,
                        "platform" to "ANDROID",
                        "updatedAt" to FieldValue.serverTimestamp()
                    )
                ).await()
            } else {
                docRef.set(
                    mapOf(
                        "identifier" to cleanId,
                        "label" to cleanLabel,
                        "category" to category.name,
                        "ruleType" to safeRuleType,
                        "blockedDuringBreak" to blockedDuringBreak,
                        "platform" to "ANDROID",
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

    suspend fun deleteShieldRule(userId: String, ruleType: String, identifier: String): Result<Unit> {
        val docId = androidShieldDocId(ruleType, identifier.trim())
        val docPath = "users/$userId/shieldRules/$docId"
        return try {
            val uid = requireMatchingUser(userId)
            db.collection("users").document(uid).collection("shieldRules").document(docId).delete().await()
            Result.success(Unit)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            handleFirestoreError(e, OperationType.DELETE, docPath)
            Result.failure(e)
        }
    }

    suspend fun upsertPreferences(
        userId: String,
        settings: AppSettings,
        breakConfig: BreakConfigEntity
    ): Result<Unit> {
        val docPath = "users/$userId/preferences/$PREF_DOC_ID"
        return try {
            val uid = requireMatchingUser(userId)
            val docRef = db.collection("users").document(uid).collection("preferences").document(PREF_DOC_ID)
            val common = mapOf(
                "themeMode" to settings.themeMode.name,
                "strictDefault" to settings.strictDefault,
                "assistantBubbleEnabled" to settings.assistantBubbleEnabled,
                "autoSummaryEnabled" to settings.autoSummaryEnabled,
                "voiceOfflineOnly" to settings.voiceOfflineOnly,
                "blockYoutubeShorts" to settings.blockYoutubeShorts.name,
                "blockYoutubeApp" to settings.blockYoutubeApp,
                "blockYoutubeAppDuringBreaks" to settings.blockYoutubeAppDuringBreaks,
                "skipYoutubeHomeFeed" to settings.skipYoutubeHomeFeed,
                "blockAllExceptAllowed" to settings.blockAllExceptAllowed,
                "autoLaunchSnapGpt" to settings.autoLaunchSnapGpt,
                "snapGptPackage" to settings.snapGptPackage.trim().take(160),
                "earnedBreaksEnabled" to breakConfig.enabled,
                "tasksForShortBreak" to breakConfig.tasksForShortBreak.toLong().coerceIn(1L, 20L),
                "shortBreakMinutes" to breakConfig.shortBreakMinutes.toLong().coerceIn(1L, 60L),
                "tasksForLongBreak" to breakConfig.tasksForLongBreak.toLong().coerceIn(1L, 30L),
                "longBreakMinutes" to breakConfig.longBreakMinutes.toLong().coerceIn(1L, 90L),
                "pwLectureOneDurationMinutes" to settings.pwLectureOneDurationMinutes.toLong().coerceIn(30L, 135L),
                "pwLectureTwoDurationMinutes" to settings.pwLectureTwoDurationMinutes.toLong().coerceIn(30L, 135L),
                "updatedAt" to FieldValue.serverTimestamp()
            )
            val existing = docRef.get().await()
            if (existing.exists()) {
                docRef.update(common).await()
            } else {
                docRef.set(common + ("createdAt" to FieldValue.serverTimestamp())).await()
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
            val widgets = userDoc.collection("dashboardWidgets").get().await()
                .toObjects(CloudDashboardWidget::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
            val subjects = userDoc.collection("subjects").get().await()
                .toObjects(CloudSubject::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
            val chapters = userDoc.collection("chapters").get().await()
                .toObjects(CloudChapter::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
            val presets = userDoc.collection("presets").get().await()
                .toObjects(CloudPreset::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
            val shieldRules = userDoc.collection("shieldRules").get().await()
                .toObjects(CloudShieldRule::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
            val prefs = userDoc.collection("preferences").document(PREF_DOC_ID).get().await()
                .toObject(CloudPreferences::class.java, DocumentSnapshot.ServerTimestampBehavior.ESTIMATE)
            Result.success(
                CloudPullPayload(
                    tasks = tasks,
                    sessions = sessions,
                    events = events,
                    goals = goals,
                    widgets = widgets,
                    subjects = subjects,
                    chapters = chapters,
                    presets = presets,
                    shieldRules = shieldRules,
                    preferences = prefs
                )
            )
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
        val widgets: List<CloudDashboardWidget>,
        val subjects: List<CloudSubject>,
        val chapters: List<CloudChapter>,
        val presets: List<CloudPreset>,
        val shieldRules: List<CloudShieldRule>,
        val preferences: CloudPreferences?
    )

    companion object {
        private const val PREF_DOC_ID = "workspace"
        private val VALID_TASK_STATUS = setOf("PENDING", "DONE")
        private val VALID_TASK_ORIGIN = setOf("MANUAL", "AI_TEXT", "AI_VOICE")
        private val VALID_FOCUS_MODE = setOf("TIMED", "OPEN_ENDED")
        private val VALID_SESSION_STATUS = setOf("ACTIVE", "COMPLETED", "ABANDONED")
        private val VALID_EVENT_TYPE = setOf("STUDY", "PW_CLASS", "SCHOOL_CLASS", "HOLIDAY", "REVISION", "BREAK", "OTHER")
        private val VALID_EVENT_STATUS = setOf("PENDING", "COMPLETED", "RESCHEDULED", "CANCELLED")
        private val VALID_GOAL_STATUS = setOf("ACTIVE", "COMPLETED", "ARCHIVED")

        fun androidShieldDocId(ruleType: String, identifier: String): String {
            val prefix = if (ruleType == "ALLOWED") "android_a_" else "android_b_"
            val safe = identifier.trim().replace(Regex("[^a-zA-Z0-9_-]"), "_").take(100)
            return "$prefix$safe"
        }
    }
}
