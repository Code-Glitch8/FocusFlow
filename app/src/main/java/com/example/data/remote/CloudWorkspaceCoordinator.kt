package com.example.data.remote

import android.app.Application
import android.text.format.DateFormat
import com.example.data.FocusFlowRepository
import com.example.data.local.CalendarEventEntity
import com.example.data.local.FocusFlowDao
import com.example.data.local.FocusSessionEntity
import com.example.data.local.StudyGoalEntity
import com.example.data.local.StudyTaskEntity
import com.example.model.ActiveShieldAlert
import com.example.model.FocusMode
import com.example.model.PermissionHealth
import com.example.model.SessionStatus
import com.example.model.ShortsMode
import com.example.model.TaskOrigin
import com.example.model.TaskStatus
import com.example.model.ThemeMode
import com.example.nativebridge.AppLauncherHelper
import com.example.nativebridge.FocusFlowWidgetProvider
import com.example.nativebridge.FocusTimerService
import com.example.nativebridge.LanPeerInfo
import com.example.nativebridge.LanSyncManager
import com.example.nativebridge.MicFocusWidgetProvider
import com.example.nativebridge.ShieldOverlayManager
import com.example.nativebridge.ShieldStateBridge
import com.example.nativebridge.StudyCalendarWidgetProvider
import com.example.nativebridge.TodayTodoWidgetProvider
import com.example.nativebridge.UsageStatsHelper
import com.example.nativebridge.VoiceInputManager
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.combine
import java.util.Date

/**
 * Abstracts Android Application/platform bridges out of FocusFlowViewModel so
 * the ViewModel extends plain androidx.lifecycle.ViewModel with pure constructor injection.
 */
class FocusFlowPlatformBridge(private val application: Application) {
    private val voiceManager = VoiceInputManager(application)
    private var lanSyncManager: LanSyncManager? = null

    fun refreshWidgets() {
        FocusFlowWidgetProvider.refreshAllWidgets(application)
        MicFocusWidgetProvider.refreshAllWidgets(application)
        StudyCalendarWidgetProvider.refreshAllWidgets(application)
        TodayTodoWidgetProvider.refreshAllWidgets(application)
    }

    fun refreshCalendarWidgets() {
        StudyCalendarWidgetProvider.refreshAllWidgets(application)
    }

    fun refreshTodoWidgets() {
        TodayTodoWidgetProvider.refreshAllWidgets(application)
    }

    fun syncTimerService(active: Boolean, title: String, subtitle: String) {
        FocusTimerService.sync(application, active, title, subtitle)
    }

    fun checkPermissions(): PermissionHealth = ShieldStateBridge.checkPermissions(application)

    fun queryRecentForegroundPackage(): String? = UsageStatsHelper.queryRecentForegroundPackage(application)

    fun launchPackage(pkg: String): Boolean = AppLauncherHelper.launchPackage(application, pkg)

    fun openYoutube(shorts: Boolean): Boolean = AppLauncherHelper.openYoutube(application, shorts = shorts)

    fun showShieldOverlay(alert: ActiveShieldAlert) {
        ShieldOverlayManager.showShield(application, alert)
    }

    fun dismissShieldOverlay() {
        ShieldOverlayManager.dismissOverlay(application)
    }

    fun startVoiceListening(
        preferOffline: Boolean,
        onPartial: (String) -> Unit,
        onFinal: (String) -> Unit,
        onFailure: (String) -> Unit
    ) {
        voiceManager.startListening(preferOffline, onPartial, onFinal, onFailure)
    }

    fun stopVoiceListening() {
        voiceManager.stopListening()
    }

    fun startLanHost(
        scope: CoroutineScope,
        pairingCodeProvider: () -> String,
        snapshotExporter: suspend () -> String,
        onIncomingSnapshot: suspend (String, String) -> Unit
    ) {
        val manager = LanSyncManager(application, scope)
        lanSyncManager = manager
        manager.startHostServer(pairingCodeProvider, snapshotExporter, onIncomingSnapshot)
    }

    suspend fun discoverLanPeers(pairingCode: String): List<LanPeerInfo> {
        return lanSyncManager?.discoverPeers(pairingCode).orEmpty()
    }

    suspend fun syncWithLanPeer(
        hostAddress: String,
        port: Int,
        pairingCode: String,
        localSnapshotJson: String
    ): Pair<String, String> {
        val manager = lanSyncManager ?: throw IllegalStateException("LAN sync not initialized")
        return manager.syncWithPeer(hostAddress, port, pairingCode, localSnapshotJson)
    }

    fun release() {
        voiceManager.destroy()
        lanSyncManager?.stop()
    }
}

/**
 * Coordinates bi-directional synchronization between local Room/DataStore and the user's
 * isolated Firestore subcollections.
 */
class CloudWorkspaceCoordinator(
    private val dao: FocusFlowDao,
    private val localRepo: FocusFlowRepository,
    private val remoteRepo: FirestoreSyncRepository
) {
    fun observeCloudSummary(userId: String): Flow<CloudSyncSummary> {
        return combine(
            remoteRepo.observeUserProfile(userId),
            remoteRepo.observeStudyTasks(userId),
            remoteRepo.observeFocusSessions(userId),
            remoteRepo.observeCalendarEvents(userId),
            remoteRepo.observeStudyGoals(userId)
        ) { profile, tasks, sessions, events, goals ->
            val tsDate = profile?.lastSyncedAt?.toDate() ?: profile?.updatedAt?.toDate()
            val formatted = tsDate?.let { DateFormat.format("MMM d, h:mm a", it).toString() } ?: "Synced"
            CloudSyncSummary(
                profile = profile,
                taskCount = tasks.size,
                sessionCount = sessions.size,
                eventCount = events.size,
                goalCount = goals.size,
                lastUpdatedLabel = formatted
            )
        }
    }

    suspend fun performBiDirectionalSync(userId: String): Result<Unit> {
        val pullResult = remoteRepo.fetchAllCloudSnapshotOnce(userId)
        val cloud = pullResult.getOrElse { return Result.failure(it) }

        val subjects = dao.getSubjectsOnce()
        val subjectByName = subjects.associateBy { it.name.lowercase() }
        val subjectNameById = subjects.associate { it.id to it.name }

        // 1. Merge Cloud -> Local Room (for items created on other devices)
        val localTasks = dao.getStudyTasksOnce()
        val localTaskIds = localTasks.map { it.id }.toSet()
        cloud.tasks.filter { it.localId >= 1L && it.localId !in localTaskIds }.forEach { ct ->
            val matchedSubjectId = ct.subjectName.lowercase().takeIf { it.isNotBlank() }?.let { subjectByName[it]?.id }
            dao.insertStudyTask(
                StudyTaskEntity(
                    id = ct.localId,
                    title = ct.title,
                    subjectId = matchedSubjectId,
                    estimatedMinutes = ct.estimatedMinutes?.toInt()?.coerceIn(5, 600),
                    scheduledDateKey = ct.scheduledDateKey,
                    carryoverDismissed = ct.carryoverDismissed,
                    status = runCatching { TaskStatus.valueOf(ct.status) }.getOrDefault(TaskStatus.PENDING),
                    origin = runCatching { TaskOrigin.valueOf(ct.origin) }.getOrDefault(TaskOrigin.MANUAL),
                    createdAt = ct.createdAt?.toDate()?.time ?: System.currentTimeMillis()
                )
            )
        }

        val localSessions = dao.getSessionsOnce()
        val localSessionIds = localSessions.map { it.id }.toSet()
        cloud.sessions.filter { it.localId >= 1L && it.localId !in localSessionIds }.forEach { cs ->
            dao.insertSession(
                FocusSessionEntity(
                    id = cs.localId,
                    label = cs.label,
                    mode = runCatching { FocusMode.valueOf(cs.mode) }.getOrDefault(FocusMode.TIMED),
                    status = runCatching { SessionStatus.valueOf(cs.status) }.getOrDefault(SessionStatus.COMPLETED),
                    plannedDurationMinutes = cs.plannedDurationMinutes?.toInt(),
                    startedAt = cs.startedAtMs,
                    endedAt = cs.endedAtMs,
                    breakMsCompleted = cs.breakMsCompleted,
                    strictMode = cs.strictMode
                )
            )
        }

        val localEvents = dao.getCalendarEventsOnce()
        val localEventIds = localEvents.map { it.id }.toSet()
        cloud.events.filter { it.localId >= 1L && it.localId !in localEventIds }.forEach { ce ->
            dao.insertCalendarEvent(
                CalendarEventEntity(
                    id = ce.localId,
                    title = ce.title,
                    description = ce.description,
                    eventType = ce.eventType,
                    startDateTime = ce.startDateTime,
                    endDateTime = ce.endDateTime,
                    durationMinutes = ce.durationMinutes.toInt().coerceIn(1, 1440),
                    status = ce.status
                )
            )
        }

        val localGoals = dao.getStudyGoalsOnce()
        val localGoalIds = localGoals.map { it.id }.toSet()
        cloud.goals.filter { it.localId >= 1L && it.localId !in localGoalIds }.forEach { cg ->
            dao.insertStudyGoal(
                StudyGoalEntity(
                    id = cg.localId,
                    title = cg.title,
                    totalTarget = cg.totalTarget.toInt().coerceAtLeast(1),
                    completedTarget = cg.completedTarget.toInt().coerceAtLeast(0),
                    unit = cg.unit,
                    startDate = cg.startDate,
                    endDate = cg.endDate,
                    dailyTarget = cg.dailyTarget.toInt().coerceAtLeast(1),
                    estimatedTotalMinutes = cg.estimatedTotalMinutes.toInt().coerceAtLeast(1),
                    status = cg.status
                )
            )
        }

        cloud.preferences?.let { cp ->
            localRepo.updateSettings { current ->
                current.copy(
                    themeMode = runCatching { ThemeMode.valueOf(cp.themeMode) }.getOrDefault(current.themeMode),
                    strictDefault = cp.strictDefault,
                    assistantBubbleEnabled = cp.assistantBubbleEnabled,
                    autoSummaryEnabled = cp.autoSummaryEnabled,
                    voiceOfflineOnly = cp.voiceOfflineOnly,
                    blockYoutubeShorts = runCatching { ShortsMode.valueOf(cp.blockYoutubeShorts) }.getOrDefault(current.blockYoutubeShorts),
                    wifiSyncCode = cp.wifiSyncCode.ifBlank { current.wifiSyncCode }
                )
            }
        }

        // 2. Push Local -> Cloud (for any records created offline or prior to sign-in)
        val cloudTaskIds = cloud.tasks.map { it.localId }.toSet()
        localTasks.filter { it.id !in cloudTaskIds }.forEach { task ->
            val subjName = task.subjectId?.let { subjectNameById[it] } ?: ""
            remoteRepo.upsertStudyTask(userId, task, subjName).onFailure { return Result.failure(it) }
        }

        val cloudSessionIds = cloud.sessions.map { it.localId }.toSet()
        localSessions.filter { it.id !in cloudSessionIds }.forEach { session ->
            remoteRepo.upsertFocusSession(userId, session).onFailure { return Result.failure(it) }
        }

        val cloudEventIds = cloud.events.map { it.localId }.toSet()
        localEvents.filter { it.id !in cloudEventIds }.forEach { ev ->
            remoteRepo.upsertCalendarEvent(userId, ev).onFailure { return Result.failure(it) }
        }

        val cloudGoalIds = cloud.goals.map { it.localId }.toSet()
        localGoals.filter { it.id !in cloudGoalIds }.forEach { goal ->
            remoteRepo.upsertStudyGoal(userId, goal).onFailure { return Result.failure(it) }
        }

        if (cloud.preferences == null) {
            remoteRepo.upsertPreferences(userId, localRepo.getSettingsOnce()).onFailure { return Result.failure(it) }
        }

        return remoteRepo.recordSyncHeartbeat(userId)
    }

    suspend fun syncSingleTaskById(userId: String, taskId: Long) {
        if (taskId <= 0L) return
        val task = dao.getStudyTasksOnce().find { it.id == taskId } ?: return
        val subjectName = task.subjectId?.let { sId ->
            dao.getSubjectsOnce().find { it.id == sId }?.name
        }.orEmpty()
        remoteRepo.upsertStudyTask(userId, task, subjectName)
    }

    suspend fun syncSessionById(userId: String, sessionId: Long) {
        if (sessionId <= 0L) return
        val session = dao.getSessionById(sessionId) ?: return
        remoteRepo.upsertFocusSession(userId, session)
    }
}
