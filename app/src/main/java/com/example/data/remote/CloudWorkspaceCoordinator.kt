package com.example.data.remote

import android.app.Application
import android.text.format.DateFormat
import com.example.data.FocusFlowRepository
import com.example.data.SeedData
import com.example.data.local.AllowedAppEntity
import com.example.data.local.BlockedAppEntity
import com.example.data.local.BreakConfigEntity
import com.example.data.local.CalendarEventEntity
import com.example.data.local.ChapterEntity
import com.example.data.local.DashboardWidgetEntity
import com.example.data.local.FocusFlowDao
import com.example.data.local.FocusSessionEntity
import com.example.data.local.PresetChapterEntity
import com.example.data.local.PresetEntity
import com.example.data.local.PresetTaskEntity
import com.example.data.local.SessionSummaryEntity
import com.example.data.local.SessionTaskEntity
import com.example.data.local.StudyGoalEntity
import com.example.data.local.StudyTaskEntity
import com.example.data.local.SubjectEntity
import com.example.data.local.SubtaskEntity
import com.example.model.ActiveShieldAlert
import com.example.model.AppCategory
import com.example.model.FocusMode
import com.example.model.PermissionHealth
import com.example.model.ProgressRange
import com.example.model.SessionStatus
import com.example.model.ShortsMode
import com.example.model.TaskOrigin
import com.example.model.TaskStatus
import com.example.model.ThemeMode
import com.example.model.WidgetAccent
import com.example.model.WidgetAction
import com.example.model.WidgetIcon
import com.example.model.WidgetPresetTask
import com.example.model.WidgetSize
import com.example.model.WidgetType
import com.example.nativebridge.AppLauncherHelper
import com.example.nativebridge.FocusFlowWidgetProvider
import com.example.nativebridge.FocusTimerService
import com.example.nativebridge.MicFocusWidgetProvider
import com.example.nativebridge.ShieldOverlayManager
import com.example.nativebridge.ShieldStateBridge
import com.example.nativebridge.StudyCalendarWidgetProvider
import com.example.nativebridge.TodayTodoWidgetProvider
import com.example.nativebridge.UsageStatsHelper
import com.example.nativebridge.VoiceInputManager
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.catch
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

/**
 * Abstracts Android Application/platform bridges out of FocusFlowViewModel so
 * the ViewModel extends plain androidx.lifecycle.ViewModel with pure constructor injection.
 */
class FocusFlowPlatformBridge(private val application: Application) {
    private val voiceManager = VoiceInputManager(application)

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

    fun release() {
        voiceManager.destroy()
    }
}

/**
 * Coordinates full bi-directional & real-time synchronization between local Room/DataStore
 * and the user's isolated Firestore subcollections across all phones & Chrome sessions.
 */
class CloudWorkspaceCoordinator(
    private val dao: FocusFlowDao,
    private val localRepo: FocusFlowRepository,
    private val remoteRepo: FirestoreSyncRepository
) {
    private val syncMutex = Mutex()

    // Tracks confirmed synced IDs in memory so real-time deletions on Device A
    // remove deleted items on Device B without deleting unsynced offline creations.
    private val syncedSubjectIds = mutableSetOf<Long>()
    private val syncedChapterIds = mutableSetOf<Long>()
    private val syncedTaskIds = mutableSetOf<Long>()
    private val syncedSessionIds = mutableSetOf<Long>()
    private val syncedEventIds = mutableSetOf<Long>()
    private val syncedGoalIds = mutableSetOf<Long>()
    private val syncedWidgetIds = mutableSetOf<Long>()
    private val syncedPresetIds = mutableSetOf<Long>()
    private val syncedAndroidBlockedPackages = mutableSetOf<String>()
    private val syncedAndroidAllowedPackages = mutableSetOf<String>()

    fun observeCloudSummary(userId: String): Flow<CloudSyncSummary> {
        val coreFlow = combine(
            remoteRepo.observeUserProfile(userId),
            remoteRepo.observeStudyTasks(userId),
            remoteRepo.observeFocusSessions(userId),
            remoteRepo.observeCalendarEvents(userId),
            remoteRepo.observeStudyGoals(userId)
        ) { profile, tasks, sessions, events, goals ->
            CoreSummarySlice(profile, tasks.size, sessions.size, events.size, goals.size)
        }
        return combine(
            coreFlow,
            remoteRepo.observeDashboardWidgets(userId),
            remoteRepo.observeSubjects(userId)
        ) { core, widgets, subjects ->
            val tsDate = core.profile?.lastSyncedAt?.toDate() ?: core.profile?.updatedAt?.toDate()
            val formatted = tsDate?.let { DateFormat.format("MMM d, h:mm a", it).toString() } ?: "Synced"
            CloudSyncSummary(
                profile = core.profile,
                taskCount = core.taskCount,
                sessionCount = core.sessionCount,
                eventCount = core.eventCount,
                goalCount = core.goalCount,
                widgetCount = widgets.size,
                subjectCount = subjects.size,
                lastUpdatedLabel = formatted
            )
        }
    }

    fun startRealtimeObservers(
        userId: String,
        scope: CoroutineScope,
        onRemoteApplied: () -> Unit
    ): Job = scope.launch {
        launch {
            remoteRepo.observeSubjects(userId)
                .catch { /* logged inside repository flow */ }
                .collect { remote ->
                    val changed = syncMutex.withLock { applyRemoteSubjects(remote, allowDeletes = syncedSubjectIds.isNotEmpty()) }
                    if (changed) onRemoteApplied()
                }
        }
        launch {
            remoteRepo.observeChapters(userId)
                .catch { }
                .collect { remote ->
                    val changed = syncMutex.withLock { applyRemoteChapters(remote, allowDeletes = syncedChapterIds.isNotEmpty()) }
                    if (changed) onRemoteApplied()
                }
        }
        launch {
            remoteRepo.observeStudyTasks(userId)
                .catch { }
                .collect { remote ->
                    val changed = syncMutex.withLock { applyRemoteTasks(remote, allowDeletes = syncedTaskIds.isNotEmpty()) }
                    if (changed) onRemoteApplied()
                }
        }
        launch {
            remoteRepo.observeFocusSessions(userId)
                .catch { }
                .collect { remote ->
                    val changed = syncMutex.withLock { applyRemoteSessions(remote, allowDeletes = syncedSessionIds.isNotEmpty()) }
                    if (changed) onRemoteApplied()
                }
        }
        launch {
            remoteRepo.observeCalendarEvents(userId)
                .catch { }
                .collect { remote ->
                    val changed = syncMutex.withLock { applyRemoteEvents(remote, allowDeletes = syncedEventIds.isNotEmpty()) }
                    if (changed) onRemoteApplied()
                }
        }
        launch {
            remoteRepo.observeStudyGoals(userId)
                .catch { }
                .collect { remote ->
                    val changed = syncMutex.withLock { applyRemoteGoals(remote, allowDeletes = syncedGoalIds.isNotEmpty()) }
                    if (changed) onRemoteApplied()
                }
        }
        launch {
            remoteRepo.observeDashboardWidgets(userId)
                .catch { }
                .collect { remote ->
                    val changed = syncMutex.withLock { applyRemoteWidgets(remote, allowDeletes = syncedWidgetIds.isNotEmpty()) }
                    if (changed) onRemoteApplied()
                }
        }
        launch {
            remoteRepo.observePresets(userId)
                .catch { }
                .collect { remote ->
                    val changed = syncMutex.withLock { applyRemotePresets(remote, allowDeletes = syncedPresetIds.isNotEmpty()) }
                    if (changed) onRemoteApplied()
                }
        }
        launch {
            remoteRepo.observeShieldRules(userId)
                .catch { }
                .collect { remote ->
                    val changed = syncMutex.withLock { applyRemoteShieldRules(remote, allowDeletes = true) }
                    if (changed) onRemoteApplied()
                }
        }
        launch {
            remoteRepo.observePreferences(userId)
                .catch { }
                .collect { prefs ->
                    if (prefs != null) {
                        val changed = syncMutex.withLock { applyRemotePreferences(prefs) }
                        if (changed) onRemoteApplied()
                    }
                }
        }
    }

    suspend fun performBiDirectionalSync(userId: String): Result<Unit> = syncMutex.withLock {
        val pullResult = remoteRepo.fetchAllCloudSnapshotOnce(userId)
        val cloud = pullResult.getOrElse { return@withLock Result.failure(it) }

        // 1. Merge Cloud -> Local (dependency order: subjects -> chapters -> widgets/tasks/sessions/events/goals/presets/shield/prefs)
        applyRemoteSubjects(cloud.subjects, allowDeletes = syncedSubjectIds.isNotEmpty())
        applyRemoteChapters(cloud.chapters, allowDeletes = syncedChapterIds.isNotEmpty())
        applyRemoteTasks(cloud.tasks, allowDeletes = syncedTaskIds.isNotEmpty())
        applyRemoteSessions(cloud.sessions, allowDeletes = syncedSessionIds.isNotEmpty())
        applyRemoteEvents(cloud.events, allowDeletes = syncedEventIds.isNotEmpty())
        applyRemoteGoals(cloud.goals, allowDeletes = syncedGoalIds.isNotEmpty())
        applyRemoteWidgets(cloud.widgets, allowDeletes = syncedWidgetIds.isNotEmpty())
        applyRemotePresets(cloud.presets, allowDeletes = syncedPresetIds.isNotEmpty())
        applyRemoteShieldRules(cloud.shieldRules, allowDeletes = syncedAndroidBlockedPackages.isNotEmpty() || syncedAndroidAllowedPackages.isNotEmpty())
        cloud.preferences?.let { applyRemotePreferences(it) }

        // 2. Push Local -> Cloud for records created locally/offline or missing on cloud
        val localSubjects = dao.getSubjectsOnce()
        val subjectNameById = localSubjects.associate { it.id to it.name }
        val cloudSubjectIds = cloud.subjects.map { it.localId }.toSet()
        val cloudSubjectNames = cloud.subjects.map { it.name.lowercase() }.toSet()
        localSubjects.filter { s ->
            s.id !in cloudSubjectIds && (!s.builtIn || s.name.lowercase() !in cloudSubjectNames)
        }.forEach { subject ->
            remoteRepo.upsertSubject(userId, subject).onFailure { return@withLock Result.failure(it) }
            syncedSubjectIds.add(subject.id)
        }

        val currentSettings = localRepo.getSettingsOnce()
        val localChapters = dao.getChaptersOnce()
        val cloudChapterIds = cloud.chapters.map { it.localId }.toSet()
        localChapters.filter { it.id !in cloudChapterIds }.forEach { ch ->
            val sName = subjectNameById[ch.subjectId] ?: "Subject"
            remoteRepo.upsertChapter(userId, ch, sName, currentSettings.chapterConfidence[ch.id])
                .onFailure { return@withLock Result.failure(it) }
            syncedChapterIds.add(ch.id)
        }

        val allSubtasksByTask = dao.getSubtasksOnce().groupBy { it.taskId }
        val localTasks = dao.getStudyTasksOnce()
        val cloudTaskIds = cloud.tasks.map { it.localId }.toSet()
        localTasks.filter { it.id !in cloudTaskIds }.forEach { task ->
            val subjName = task.subjectId?.let { subjectNameById[it] } ?: ""
            remoteRepo.upsertStudyTask(userId, task, subjName, allSubtasksByTask[task.id].orEmpty())
                .onFailure { return@withLock Result.failure(it) }
            syncedTaskIds.add(task.id)
        }

        val summariesBySession = dao.getSummariesOnce().associateBy { it.sessionId }
        val sessionTasksBySession = dao.getSessionTasksOnce().groupBy { it.sessionId }
        val localSessions = dao.getSessionsOnce()
        val cloudSessionIds = cloud.sessions.map { it.localId }.toSet()
        localSessions.filter { it.id !in cloudSessionIds }.forEach { session ->
            remoteRepo.upsertFocusSession(
                userId = userId,
                session = session,
                summary = summariesBySession[session.id],
                sessionTasks = sessionTasksBySession[session.id].orEmpty(),
                subjectNamesById = subjectNameById
            ).onFailure { return@withLock Result.failure(it) }
            syncedSessionIds.add(session.id)
        }

        val localEvents = dao.getCalendarEventsOnce()
        val cloudEventIds = cloud.events.map { it.localId }.toSet()
        localEvents.filter { it.id !in cloudEventIds }.forEach { ev ->
            remoteRepo.upsertCalendarEvent(userId, ev).onFailure { return@withLock Result.failure(it) }
            syncedEventIds.add(ev.id)
        }

        val localGoals = dao.getStudyGoalsOnce()
        val cloudGoalIds = cloud.goals.map { it.localId }.toSet()
        localGoals.filter { it.id !in cloudGoalIds }.forEach { goal ->
            remoteRepo.upsertStudyGoal(userId, goal).onFailure { return@withLock Result.failure(it) }
            syncedGoalIds.add(goal.id)
        }

        val localWidgets = dao.getWidgetsOnce()
        val cloudWidgetIds = cloud.widgets.map { it.localId }.toSet()
        localWidgets.filter { it.id !in cloudWidgetIds }.forEach { w ->
            remoteRepo.upsertDashboardWidget(
                userId = userId,
                widget = w,
                subjectName = w.subjectId?.let { subjectNameById[it] },
                presetTasks = currentSettings.widgetPresetTasks[w.id].orEmpty()
            ).onFailure { return@withLock Result.failure(it) }
            syncedWidgetIds.add(w.id)
        }

        val presetChaptersByPreset = dao.getPresetChaptersOnce().groupBy { it.presetId }
        val presetTasksByPreset = dao.getPresetTasksOnce().groupBy { it.presetId }
        val localPresets = dao.getPresetsOnce()
        val cloudPresetIds = cloud.presets.map { it.localId }.toSet()
        localPresets.filter { it.id !in cloudPresetIds }.forEach { preset ->
            val sNames = presetChaptersByPreset[preset.id].orEmpty().mapNotNull { subjectNameById[it.subjectId] }
            remoteRepo.upsertPreset(userId, preset, sNames, presetTasksByPreset[preset.id].orEmpty())
                .onFailure { return@withLock Result.failure(it) }
            syncedPresetIds.add(preset.id)
        }

        val cloudAndroidBlocked = cloud.shieldRules
            .filter { it.ruleType == "BLOCKED" && it.platform != "CHROME" }
            .map { it.identifier }
            .toSet()
        dao.getBlockedAppsOnce().filter { it.packageName !in cloudAndroidBlocked }.forEach { app ->
            remoteRepo.upsertShieldRule(
                userId = userId,
                identifier = app.packageName,
                label = app.label,
                category = app.category,
                ruleType = "BLOCKED",
                blockedDuringBreak = app.blockedDuringBreak
            ).onFailure { return@withLock Result.failure(it) }
            syncedAndroidBlockedPackages.add(app.packageName)
        }

        val cloudAndroidAllowed = cloud.shieldRules
            .filter { it.ruleType == "ALLOWED" && it.platform != "CHROME" }
            .map { it.identifier }
            .toSet()
        dao.getAllowedAppsOnce().filter { it.packageName !in cloudAndroidAllowed }.forEach { app ->
            remoteRepo.upsertShieldRule(
                userId = userId,
                identifier = app.packageName,
                label = app.label,
                category = app.category,
                ruleType = "ALLOWED",
                blockedDuringBreak = false
            ).onFailure { return@withLock Result.failure(it) }
            syncedAndroidAllowedPackages.add(app.packageName)
        }

        if (cloud.preferences == null) {
            val bc = dao.getBreakConfigOnce() ?: SeedData.defaultBreakConfig()
            remoteRepo.upsertPreferences(userId, currentSettings, bc)
                .onFailure { return@withLock Result.failure(it) }
        }

        return@withLock remoteRepo.recordSyncHeartbeat(userId)
    }

    // --- Single-record cloud push helpers ---

    suspend fun syncSingleTaskById(userId: String, taskId: Long) {
        if (taskId <= 0L) return
        val task = dao.getStudyTasksOnce().find { it.id == taskId } ?: return
        val subjectName = task.subjectId?.let { sId ->
            dao.getSubjectsOnce().find { it.id == sId }?.name
        }.orEmpty()
        val subtasks = dao.getSubtasksOnce().filter { it.taskId == taskId }
        remoteRepo.upsertStudyTask(userId, task, subjectName, subtasks).onSuccess {
            syncedTaskIds.add(taskId)
        }
    }

    suspend fun syncSessionById(userId: String, sessionId: Long) {
        if (sessionId <= 0L) return
        val session = dao.getSessionById(sessionId) ?: return
        val summary = dao.getSummariesOnce().find { it.sessionId == sessionId }
        val tasks = dao.getSessionTasksOnce().filter { it.sessionId == sessionId }
        val subjectNames = dao.getSubjectsOnce().associate { it.id to it.name }
        remoteRepo.upsertFocusSession(userId, session, summary, tasks, subjectNames).onSuccess {
            syncedSessionIds.add(sessionId)
        }
    }

    suspend fun syncWidgetById(userId: String, widgetId: Long) {
        if (widgetId <= 0L) return
        val widget = dao.getWidgetsOnce().find { it.id == widgetId } ?: return
        val subjectName = widget.subjectId?.let { sId -> dao.getSubjectsOnce().find { it.id == sId }?.name }
        val presetTasks = localRepo.getSettingsOnce().widgetPresetTasks[widgetId].orEmpty()
        remoteRepo.upsertDashboardWidget(userId, widget, subjectName, presetTasks).onSuccess {
            syncedWidgetIds.add(widgetId)
        }
    }

    suspend fun syncAllWidgets(userId: String) {
        val widgets = dao.getWidgetsOnce()
        val subjectNames = dao.getSubjectsOnce().associate { it.id to it.name }
        val presetTasks = localRepo.getSettingsOnce().widgetPresetTasks
        widgets.forEach { w ->
            remoteRepo.upsertDashboardWidget(userId, w, w.subjectId?.let { subjectNames[it] }, presetTasks[w.id].orEmpty())
                .onSuccess { syncedWidgetIds.add(w.id) }
        }
    }

    suspend fun deleteWidgetCloud(userId: String, widgetId: Long) {
        syncedWidgetIds.remove(widgetId)
        remoteRepo.deleteDashboardWidget(userId, widgetId)
    }

    suspend fun syncSubjectById(userId: String, subjectId: Long) {
        if (subjectId <= 0L) return
        val subj = dao.getSubjectsOnce().find { it.id == subjectId } ?: return
        remoteRepo.upsertSubject(userId, subj).onSuccess { syncedSubjectIds.add(subjectId) }
    }

    suspend fun deleteSubjectCloud(userId: String, subjectId: Long) {
        syncedSubjectIds.remove(subjectId)
        remoteRepo.deleteSubject(userId, subjectId)
    }

    suspend fun syncChapterById(userId: String, chapterId: Long) {
        if (chapterId <= 0L) return
        val ch = dao.getChaptersOnce().find { it.id == chapterId } ?: return
        val subjName = dao.getSubjectsOnce().find { it.id == ch.subjectId }?.name ?: "Subject"
        val confidence = localRepo.getSettingsOnce().chapterConfidence[chapterId]
        remoteRepo.upsertChapter(userId, ch, subjName, confidence).onSuccess {
            syncedChapterIds.add(chapterId)
        }
    }

    suspend fun deleteChapterCloud(userId: String, chapterId: Long) {
        syncedChapterIds.remove(chapterId)
        remoteRepo.deleteChapter(userId, chapterId)
    }

    suspend fun syncPresetById(userId: String, presetId: Long) {
        if (presetId <= 0L) return
        val preset = dao.getPresetsOnce().find { it.id == presetId } ?: return
        val subjectNamesById = dao.getSubjectsOnce().associate { it.id to it.name }
        val sNames = dao.getPresetChaptersOnce().filter { it.presetId == presetId }.mapNotNull { subjectNamesById[it.subjectId] }
        val tasks = dao.getPresetTasksOnce().filter { it.presetId == presetId }
        remoteRepo.upsertPreset(userId, preset, sNames, tasks).onSuccess { syncedPresetIds.add(presetId) }
    }

    suspend fun deletePresetCloud(userId: String, presetId: Long) {
        syncedPresetIds.remove(presetId)
        remoteRepo.deletePreset(userId, presetId)
    }

    suspend fun syncShieldApp(
        userId: String,
        packageName: String,
        label: String,
        category: AppCategory,
        ruleType: String,
        blockedDuringBreak: Boolean,
        enabled: Boolean
    ) {
        if (enabled) {
            val opposite = if (ruleType == "BLOCKED") "ALLOWED" else "BLOCKED"
            remoteRepo.deleteShieldRule(userId, opposite, packageName)
            remoteRepo.upsertShieldRule(userId, packageName, label, category, ruleType, blockedDuringBreak).onSuccess {
                if (ruleType == "BLOCKED") {
                    syncedAndroidAllowedPackages.remove(packageName)
                    syncedAndroidBlockedPackages.add(packageName)
                } else {
                    syncedAndroidBlockedPackages.remove(packageName)
                    syncedAndroidAllowedPackages.add(packageName)
                }
            }
        } else {
            remoteRepo.deleteShieldRule(userId, ruleType, packageName)
            if (ruleType == "BLOCKED") syncedAndroidBlockedPackages.remove(packageName)
            else syncedAndroidAllowedPackages.remove(packageName)
        }
    }

    suspend fun syncPreferencesAndBreakConfig(userId: String) {
        val settings = localRepo.getSettingsOnce()
        val bc = dao.getBreakConfigOnce() ?: SeedData.defaultBreakConfig()
        remoteRepo.upsertPreferences(userId, settings, bc)
    }

    suspend fun pushFullLocalSnapshot(userId: String): Result<Unit> = syncMutex.withLock {
        val subjects = dao.getSubjectsOnce()
        val subjectNameById = subjects.associate { it.id to it.name }
        subjects.forEach { s ->
            remoteRepo.upsertSubject(userId, s).onSuccess { syncedSubjectIds.add(s.id) }
        }
        val settings = localRepo.getSettingsOnce()
        dao.getChaptersOnce().forEach { ch ->
            remoteRepo.upsertChapter(userId, ch, subjectNameById[ch.subjectId] ?: "Subject", settings.chapterConfidence[ch.id])
                .onSuccess { syncedChapterIds.add(ch.id) }
        }
        val subtasksByTask = dao.getSubtasksOnce().groupBy { it.taskId }
        dao.getStudyTasksOnce().forEach { t ->
            remoteRepo.upsertStudyTask(userId, t, t.subjectId?.let { subjectNameById[it] } ?: "", subtasksByTask[t.id].orEmpty())
                .onSuccess { syncedTaskIds.add(t.id) }
        }
        val summariesBySession = dao.getSummariesOnce().associateBy { it.sessionId }
        val sessionTasksBySession = dao.getSessionTasksOnce().groupBy { it.sessionId }
        dao.getSessionsOnce().forEach { sess ->
            remoteRepo.upsertFocusSession(userId, sess, summariesBySession[sess.id], sessionTasksBySession[sess.id].orEmpty(), subjectNameById)
                .onSuccess { syncedSessionIds.add(sess.id) }
        }
        dao.getCalendarEventsOnce().forEach { ev ->
            remoteRepo.upsertCalendarEvent(userId, ev).onSuccess { syncedEventIds.add(ev.id) }
        }
        dao.getStudyGoalsOnce().forEach { g ->
            remoteRepo.upsertStudyGoal(userId, g).onSuccess { syncedGoalIds.add(g.id) }
        }
        dao.getWidgetsOnce().forEach { w ->
            remoteRepo.upsertDashboardWidget(userId, w, w.subjectId?.let { subjectNameById[it] }, settings.widgetPresetTasks[w.id].orEmpty())
                .onSuccess { syncedWidgetIds.add(w.id) }
        }
        val presetChapters = dao.getPresetChaptersOnce().groupBy { it.presetId }
        val presetTasks = dao.getPresetTasksOnce().groupBy { it.presetId }
        dao.getPresetsOnce().forEach { p ->
            val sNames = presetChapters[p.id].orEmpty().mapNotNull { subjectNameById[it.subjectId] }
            remoteRepo.upsertPreset(userId, p, sNames, presetTasks[p.id].orEmpty()).onSuccess { syncedPresetIds.add(p.id) }
        }
        dao.getBlockedAppsOnce().forEach { a ->
            remoteRepo.upsertShieldRule(userId, a.packageName, a.label, a.category, "BLOCKED", a.blockedDuringBreak)
                .onSuccess { syncedAndroidBlockedPackages.add(a.packageName) }
        }
        dao.getAllowedAppsOnce().forEach { a ->
            remoteRepo.upsertShieldRule(userId, a.packageName, a.label, a.category, "ALLOWED", false)
                .onSuccess { syncedAndroidAllowedPackages.add(a.packageName) }
        }
        val bc = dao.getBreakConfigOnce() ?: SeedData.defaultBreakConfig()
        remoteRepo.upsertPreferences(userId, settings, bc)
        remoteRepo.recordSyncHeartbeat(userId)
    }

    // --- Remote Merge Helpers (Create + Update + Safe Delete) ---

    private suspend fun applyRemoteSubjects(remote: List<CloudSubject>, allowDeletes: Boolean): Boolean {
        var changed = false
        val local = dao.getSubjectsOnce()
        val byId = local.associateBy { it.id }
        val builtInByName = local.filter { it.builtIn }.associateBy { it.name.lowercase() }
        val remoteIds = remote.mapNotNull { it.localId.takeIf { id -> id >= 1L } }.toSet()

        remote.filter { it.localId >= 1L }.forEach { cs ->
            syncedSubjectIds.add(cs.localId)
            val matched = byId[cs.localId] ?: if (cs.builtIn) builtInByName[cs.name.lowercase()] else null
            if (matched == null) {
                dao.insertSubject(
                    SubjectEntity(
                        id = cs.localId,
                        name = cs.name,
                        builtIn = cs.builtIn,
                        sortOrder = cs.sortOrder.toInt()
                    )
                )
                changed = true
            } else if (!matched.builtIn && (matched.name != cs.name || matched.sortOrder != cs.sortOrder.toInt())) {
                dao.updateSubject(matched.copy(name = cs.name, sortOrder = cs.sortOrder.toInt()))
                changed = true
            }
        }

        if (allowDeletes) {
            local.filter { !it.builtIn && it.id in syncedSubjectIds && it.id !in remoteIds }.forEach { removed ->
                dao.deleteChaptersForSubject(removed.id)
                dao.deleteCustomSubject(removed.id)
                syncedSubjectIds.remove(removed.id)
                changed = true
            }
        }
        return changed
    }

    private suspend fun applyRemoteChapters(remote: List<CloudChapter>, allowDeletes: Boolean): Boolean {
        var changed = false
        val subjects = dao.getSubjectsOnce()
        val subjById = subjects.associateBy { it.id }
        val subjByName = subjects.associateBy { it.name.lowercase() }
        val localChapters = dao.getChaptersOnce()
        val byId = localChapters.associateBy { it.id }
        val confUpdates = mutableMapOf<Long, Int>()
        val remoteIds = remote.mapNotNull { it.localId.takeIf { id -> id >= 1L } }.toSet()

        remote.filter { it.localId >= 1L }.forEach { cc ->
            syncedChapterIds.add(cc.localId)
            val resolvedSubjectId = subjByName[cc.subjectName.lowercase()]?.id
                ?: subjById[cc.subjectLocalId]?.id
                ?: return@forEach
            val existingByName = localChapters.find {
                it.subjectId == resolvedSubjectId && it.name.equals(cc.name, ignoreCase = true)
            }
            val targetId = byId[cc.localId]?.id ?: existingByName?.id ?: cc.localId
            val existing = byId[targetId]
            if (existing == null) {
                dao.insertChapter(
                    ChapterEntity(
                        id = cc.localId,
                        subjectId = resolvedSubjectId,
                        name = cc.name,
                        sortOrder = cc.sortOrder.toInt()
                    )
                )
                changed = true
            } else if (existing.name != cc.name || existing.sortOrder != cc.sortOrder.toInt()) {
                dao.updateChapter(existing.copy(name = cc.name, sortOrder = cc.sortOrder.toInt()))
                changed = true
            }
            cc.confidence?.toInt()?.coerceIn(1, 5)?.let { stars ->
                confUpdates[targetId] = stars
            }
        }

        if (confUpdates.isNotEmpty()) {
            val currentSettings = localRepo.getSettingsOnce()
            val mergedConf = currentSettings.chapterConfidence + confUpdates
            if (mergedConf != currentSettings.chapterConfidence) {
                localRepo.updateSettings { it.copy(chapterConfidence = mergedConf) }
                changed = true
            }
        }

        if (allowDeletes) {
            localChapters.filter { it.id in syncedChapterIds && it.id !in remoteIds }.forEach { removed ->
                dao.deleteChapter(removed.id)
                syncedChapterIds.remove(removed.id)
                changed = true
            }
        }
        return changed
    }

    private suspend fun applyRemoteTasks(remote: List<CloudStudyTask>, allowDeletes: Boolean): Boolean {
        var changed = false
        val subjects = dao.getSubjectsOnce()
        val subjectByName = subjects.associateBy { it.name.lowercase() }
        val localTasks = dao.getStudyTasksOnce()
        val localById = localTasks.associateBy { it.id }
        val localSubtasksByTask = dao.getSubtasksOnce().groupBy { it.taskId }
        val remoteIds = remote.mapNotNull { it.localId.takeIf { id -> id >= 1L } }.toSet()

        remote.filter { it.localId >= 1L }.forEach { ct ->
            syncedTaskIds.add(ct.localId)
            val matchedSubjectId = ct.subjectName.lowercase().takeIf { it.isNotBlank() }?.let { subjectByName[it]?.id }
            val nextStatus = runCatching { TaskStatus.valueOf(ct.status) }.getOrDefault(TaskStatus.PENDING)
            val nextOrigin = runCatching { TaskOrigin.valueOf(ct.origin) }.getOrDefault(TaskOrigin.MANUAL)
            val nextMins = ct.estimatedMinutes?.toInt()?.coerceIn(1, 600)
            val nextCompletedAt = ct.completedAtMs ?: if (nextStatus == TaskStatus.DONE) System.currentTimeMillis() else null

            val existing = localById[ct.localId]
            if (existing == null) {
                dao.insertStudyTask(
                    StudyTaskEntity(
                        id = ct.localId,
                        title = ct.title,
                        subjectId = matchedSubjectId,
                        estimatedMinutes = nextMins,
                        scheduledDateKey = ct.scheduledDateKey,
                        carryoverDismissed = ct.carryoverDismissed,
                        status = nextStatus,
                        origin = nextOrigin,
                        createdAt = ct.createdAt?.toDate()?.time ?: System.currentTimeMillis(),
                        completedAt = nextCompletedAt
                    )
                )
                changed = true
            } else {
                val updated = existing.copy(
                    title = ct.title,
                    subjectId = matchedSubjectId ?: existing.subjectId,
                    estimatedMinutes = nextMins,
                    scheduledDateKey = ct.scheduledDateKey.ifBlank { existing.scheduledDateKey },
                    carryoverDismissed = ct.carryoverDismissed,
                    status = nextStatus,
                    origin = nextOrigin,
                    completedAt = if (nextStatus == TaskStatus.DONE) (existing.completedAt ?: nextCompletedAt) else null
                )
                if (updated != existing) {
                    dao.updateStudyTask(updated)
                    changed = true
                }
            }

            if (ct.subtasks.isNotEmpty() || localSubtasksByTask[ct.localId]?.isNotEmpty() == true) {
                val remoteSubs = ct.subtasks.mapIndexedNotNull { idx, raw ->
                    val sTitle = (raw["title"] as? String)?.trim()?.takeIf { it.isNotEmpty() } ?: return@mapIndexedNotNull null
                    val sDone = raw["done"] as? Boolean ?: false
                    val sOrder = (raw["sortOrder"] as? Number)?.toInt() ?: idx
                    SubtaskEntity(taskId = ct.localId, title = sTitle, done = sDone, sortOrder = sOrder)
                }
                val currentSubs = localSubtasksByTask[ct.localId].orEmpty()
                val same = remoteSubs.size == currentSubs.size && remoteSubs.zip(currentSubs).all { (a, b) ->
                    a.title == b.title && a.done == b.done && a.sortOrder == b.sortOrder
                }
                if (!same) {
                    dao.deleteSubtasksForTask(ct.localId)
                    if (remoteSubs.isNotEmpty()) dao.insertSubtasks(remoteSubs)
                    changed = true
                }
            }
        }

        if (allowDeletes) {
            localTasks.filter { it.id in syncedTaskIds && it.id !in remoteIds }.forEach { removed ->
                dao.deleteSubtasksForTask(removed.id)
                dao.deleteStudyTask(removed.id)
                syncedTaskIds.remove(removed.id)
                changed = true
            }
        }
        return changed
    }

    private suspend fun applyRemoteSessions(remote: List<CloudFocusSession>, allowDeletes: Boolean): Boolean {
        var changed = false
        val subjects = dao.getSubjectsOnce()
        val subjectByName = subjects.associateBy { it.name.lowercase() }
        val localSessions = dao.getSessionsOnce()
        val localById = localSessions.associateBy { it.id }
        val localSummaries = dao.getSummariesOnce().associateBy { it.sessionId }
        val localSessionTasks = dao.getSessionTasksOnce().groupBy { it.sessionId }
        val remoteIds = remote.mapNotNull { it.localId.takeIf { id -> id >= 1L } }.toSet()

        remote.filter { it.localId >= 1L }.forEach { cs ->
            syncedSessionIds.add(cs.localId)
            val mode = runCatching { FocusMode.valueOf(cs.mode) }.getOrDefault(FocusMode.TIMED)
            val status = runCatching { SessionStatus.valueOf(cs.status) }.getOrDefault(SessionStatus.COMPLETED)
            val plannedMins = cs.plannedDurationMinutes?.toInt()
            val existing = localById[cs.localId]

            if (existing == null) {
                dao.insertSession(
                    FocusSessionEntity(
                        id = cs.localId,
                        label = cs.label,
                        mode = mode,
                        status = status,
                        plannedDurationMinutes = plannedMins,
                        startedAt = cs.startedAtMs,
                        endedAt = cs.endedAtMs,
                        breakMsCompleted = cs.breakMsCompleted,
                        strictMode = cs.strictMode
                    )
                )
                changed = true
            } else {
                val updated = existing.copy(
                    label = cs.label,
                    mode = mode,
                    status = status,
                    plannedDurationMinutes = plannedMins,
                    endedAt = cs.endedAtMs ?: existing.endedAt,
                    breakMsCompleted = cs.breakMsCompleted,
                    strictMode = cs.strictMode
                )
                if (updated != existing) {
                    dao.updateSession(updated)
                    changed = true
                }
            }

            cs.summaryText?.trim()?.takeIf { it.isNotEmpty() }?.let { text ->
                val curSummary = localSummaries[cs.localId]
                val provider = cs.summaryProvider?.ifBlank { "Cloud Sync" } ?: "Cloud Sync"
                if (curSummary == null || curSummary.summaryText != text || curSummary.providerUsed != provider) {
                    dao.insertSummary(SessionSummaryEntity(cs.localId, text, provider, System.currentTimeMillis()))
                    changed = true
                }
            }

            if (cs.sessionTasks.isNotEmpty()) {
                val remoteSessionTasks = cs.sessionTasks.mapIndexedNotNull { idx, raw ->
                    val tTitle = (raw["title"] as? String)?.trim()?.takeIf { it.isNotEmpty() } ?: return@mapIndexedNotNull null
                    val sName = (raw["subjectName"] as? String).orEmpty().lowercase()
                    val sId = sName.takeIf { it.isNotBlank() }?.let { subjectByName[it]?.id }
                    val mins = (raw["estimatedMinutes"] as? Number)?.toInt()?.coerceIn(1, 600) ?: 25
                    val done = raw["completed"] as? Boolean ?: false
                    val order = (raw["sortOrder"] as? Number)?.toInt() ?: idx
                    val studyTaskId = (raw["studyTaskId"] as? Number)?.toLong()
                    SessionTaskEntity(
                        sessionId = cs.localId,
                        studyTaskId = studyTaskId,
                        title = tTitle,
                        subjectId = sId,
                        estimatedMinutes = mins,
                        completed = done,
                        sortOrder = order
                    )
                }
                val curTasks = localSessionTasks[cs.localId].orEmpty()
                val same = remoteSessionTasks.size == curTasks.size && remoteSessionTasks.zip(curTasks).all { (a, b) ->
                    a.title == b.title && a.completed == b.completed && a.estimatedMinutes == b.estimatedMinutes
                }
                if (!same) {
                    dao.deleteSessionTasksForSession(cs.localId)
                    dao.insertSessionTasks(remoteSessionTasks)
                    changed = true
                }
            }
        }

        if (allowDeletes) {
            localSessions.filter { it.id in syncedSessionIds && it.id !in remoteIds }.forEach { removed ->
                dao.deleteSessionChapters(removed.id)
                dao.deleteSessionTasksForSession(removed.id)
                dao.deleteSummary(removed.id)
                dao.deleteSession(removed.id)
                syncedSessionIds.remove(removed.id)
                changed = true
            }
        }
        return changed
    }

    private suspend fun applyRemoteEvents(remote: List<CloudCalendarEvent>, allowDeletes: Boolean): Boolean {
        var changed = false
        val localEvents = dao.getCalendarEventsOnce()
        val localById = localEvents.associateBy { it.id }
        val remoteIds = remote.mapNotNull { it.localId.takeIf { id -> id >= 1L } }.toSet()

        remote.filter { it.localId >= 1L }.forEach { ce ->
            syncedEventIds.add(ce.localId)
            val existing = localById[ce.localId]
            val target = CalendarEventEntity(
                id = ce.localId,
                title = ce.title,
                description = ce.description,
                eventType = ce.eventType,
                startDateTime = ce.startDateTime,
                endDateTime = ce.endDateTime,
                durationMinutes = ce.durationMinutes.toInt().coerceIn(1, 1440),
                status = ce.status
            )
            if (existing == null) {
                dao.insertCalendarEvent(target)
                changed = true
            } else {
                val updated = existing.copy(
                    title = target.title,
                    description = target.description,
                    eventType = target.eventType,
                    startDateTime = target.startDateTime,
                    endDateTime = target.endDateTime,
                    durationMinutes = target.durationMinutes,
                    status = target.status
                )
                if (updated != existing) {
                    dao.updateCalendarEvent(updated)
                    changed = true
                }
            }
        }

        if (allowDeletes) {
            localEvents.filter { it.id in syncedEventIds && it.id !in remoteIds }.forEach { removed ->
                dao.deleteCalendarEvent(removed.id)
                syncedEventIds.remove(removed.id)
                changed = true
            }
        }
        return changed
    }

    private suspend fun applyRemoteGoals(remote: List<CloudStudyGoal>, allowDeletes: Boolean): Boolean {
        var changed = false
        val localGoals = dao.getStudyGoalsOnce()
        val localById = localGoals.associateBy { it.id }
        val remoteIds = remote.mapNotNull { it.localId.takeIf { id -> id >= 1L } }.toSet()

        remote.filter { it.localId >= 1L }.forEach { cg ->
            syncedGoalIds.add(cg.localId)
            val existing = localById[cg.localId]
            val target = StudyGoalEntity(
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
            if (existing == null) {
                dao.insertStudyGoal(target)
                changed = true
            } else {
                val updated = existing.copy(
                    title = target.title,
                    totalTarget = target.totalTarget,
                    completedTarget = target.completedTarget,
                    unit = target.unit,
                    startDate = target.startDate,
                    endDate = target.endDate,
                    dailyTarget = target.dailyTarget,
                    estimatedTotalMinutes = target.estimatedTotalMinutes,
                    status = target.status
                )
                if (updated != existing) {
                    dao.updateStudyGoal(updated)
                    changed = true
                }
            }
        }

        if (allowDeletes) {
            localGoals.filter { it.id in syncedGoalIds && it.id !in remoteIds }.forEach { removed ->
                dao.deleteStudyGoal(removed.id)
                syncedGoalIds.remove(removed.id)
                changed = true
            }
        }
        return changed
    }

    private suspend fun applyRemoteWidgets(remote: List<CloudDashboardWidget>, allowDeletes: Boolean): Boolean {
        var changed = false
        val subjects = dao.getSubjectsOnce()
        val subjByName = subjects.associateBy { it.name.lowercase() }
        val localWidgets = dao.getWidgetsOnce()
        val localById = localWidgets.associateBy { it.id }
        val remoteIds = remote.mapNotNull { it.localId.takeIf { id -> id >= 1L } }.toSet()
        val widgetTasksUpdates = mutableMapOf<Long, List<WidgetPresetTask>>()

        remote.filter { it.localId >= 1L }.forEach { cw ->
            syncedWidgetIds.add(cw.localId)
            val resolvedSubjId = cw.subjectName?.trim()?.lowercase()?.takeIf { it.isNotEmpty() }?.let { subjByName[it]?.id }
            val existing = localById[cw.localId]
            val target = DashboardWidgetEntity(
                id = cw.localId,
                title = cw.title,
                type = runCatching { WidgetType.valueOf(cw.type) }.getOrDefault(WidgetType.TIMER),
                action = runCatching { WidgetAction.valueOf(cw.action) }.getOrDefault(WidgetAction.START_SESSION),
                icon = runCatching { WidgetIcon.valueOf(cw.icon) }.getOrDefault(WidgetIcon.TIMER),
                accent = runCatching { WidgetAccent.valueOf(cw.accent) }.getOrDefault(WidgetAccent.INDIGO),
                size = runCatching { WidgetSize.valueOf(cw.size) }.getOrDefault(WidgetSize.SMALL),
                mode = runCatching { FocusMode.valueOf(cw.mode) }.getOrDefault(FocusMode.TIMED),
                durationMinutes = cw.durationMinutes?.toInt()?.coerceIn(1, 720),
                strictMode = cw.strictMode,
                subjectId = resolvedSubjId,
                progressRange = runCatching { ProgressRange.valueOf(cw.progressRange) }.getOrDefault(ProgressRange.DAYS),
                sortOrder = cw.sortOrder.toInt()
            )
            if (existing == null) {
                dao.insertWidget(target)
                changed = true
            } else if (existing != target) {
                dao.updateWidget(target)
                changed = true
            }

            val parsedTasks = cw.presetTasks.mapNotNull { raw ->
                val tTitle = (raw["title"] as? String)?.trim()?.takeIf { it.isNotEmpty() } ?: return@mapNotNull null
                val mins = (raw["estimatedMinutes"] as? Number)?.toInt()?.coerceIn(5, 240) ?: 25
                WidgetPresetTask(title = tTitle, estimatedMinutes = mins)
            }
            widgetTasksUpdates[cw.localId] = parsedTasks
        }

        if (widgetTasksUpdates.isNotEmpty()) {
            val currentSettings = localRepo.getSettingsOnce()
            val nextMap = currentSettings.widgetPresetTasks.toMutableMap()
            widgetTasksUpdates.forEach { (wId, list) ->
                if (list.isEmpty()) nextMap.remove(wId) else nextMap[wId] = list
            }
            if (nextMap != currentSettings.widgetPresetTasks) {
                localRepo.updateSettings { it.copy(widgetPresetTasks = nextMap) }
                changed = true
            }
        }

        if (allowDeletes) {
            localWidgets.filter { it.id in syncedWidgetIds && it.id !in remoteIds }.forEach { removed ->
                dao.deleteWidget(removed.id)
                localRepo.updateSettings { s ->
                    s.copy(
                        widgetPresetTasks = s.widgetPresetTasks - removed.id,
                        androidWidgetBindings = s.androidWidgetBindings.filterValues { it != removed.id }
                    )
                }
                syncedWidgetIds.remove(removed.id)
                changed = true
            }
        }
        return changed
    }

    private suspend fun applyRemotePresets(remote: List<CloudPreset>, allowDeletes: Boolean): Boolean {
        var changed = false
        val subjects = dao.getSubjectsOnce()
        val subjByName = subjects.associateBy { it.name.lowercase() }
        val localPresets = dao.getPresetsOnce()
        val localById = localPresets.associateBy { it.id }
        val localChaptersByPreset = dao.getPresetChaptersOnce().groupBy { it.presetId }
        val localTasksByPreset = dao.getPresetTasksOnce().groupBy { it.presetId }
        val remoteIds = remote.mapNotNull { it.localId.takeIf { id -> id >= 1L } }.toSet()

        remote.filter { it.localId >= 1L }.forEach { cp ->
            syncedPresetIds.add(cp.localId)
            val target = PresetEntity(
                id = cp.localId,
                name = cp.name,
                mode = runCatching { FocusMode.valueOf(cp.mode) }.getOrDefault(FocusMode.TIMED),
                plannedDurationMinutes = cp.plannedDurationMinutes?.toInt(),
                strictMode = cp.strictMode,
                createdAt = cp.createdAt?.toDate()?.time ?: localById[cp.localId]?.createdAt ?: System.currentTimeMillis()
            )
            val existing = localById[cp.localId]
            if (existing == null || existing.name != target.name || existing.mode != target.mode ||
                existing.plannedDurationMinutes != target.plannedDurationMinutes || existing.strictMode != target.strictMode
            ) {
                dao.insertPreset(target)
                changed = true
            }

            val mappedSubjIds = cp.subjectNames.mapNotNull { sName -> subjByName[sName.lowercase()]?.id }.distinct()
            val curChapters = localChaptersByPreset[cp.localId].orEmpty().map { it.subjectId }
            if (mappedSubjIds != curChapters) {
                dao.deletePresetChapters(cp.localId)
                if (mappedSubjIds.isNotEmpty()) {
                    dao.insertPresetChapters(mappedSubjIds.map { sId -> PresetChapterEntity(presetId = cp.localId, subjectId = sId, chapterId = null) })
                }
                changed = true
            }

            val remoteTasks = cp.tasks.mapIndexedNotNull { idx, raw ->
                val tTitle = (raw["title"] as? String)?.trim()?.takeIf { it.isNotEmpty() } ?: return@mapIndexedNotNull null
                val mins = (raw["estimatedMinutes"] as? Number)?.toInt()?.coerceIn(1, 360) ?: 25
                PresetTaskEntity(presetId = cp.localId, title = tTitle, estimatedMinutes = mins, sortOrder = idx)
            }
            val curTasks = localTasksByPreset[cp.localId].orEmpty()
            val sameTasks = remoteTasks.size == curTasks.size && remoteTasks.zip(curTasks).all { (a, b) ->
                a.title == b.title && a.estimatedMinutes == b.estimatedMinutes
            }
            if (!sameTasks) {
                dao.deletePresetTasks(cp.localId)
                if (remoteTasks.isNotEmpty()) dao.insertPresetTasks(remoteTasks)
                changed = true
            }
        }

        if (allowDeletes) {
            localPresets.filter { it.id in syncedPresetIds && it.id !in remoteIds }.forEach { removed ->
                dao.deletePresetChapters(removed.id)
                dao.deletePresetTasks(removed.id)
                dao.deletePreset(removed.id)
                syncedPresetIds.remove(removed.id)
                changed = true
            }
        }
        return changed
    }

    private suspend fun applyRemoteShieldRules(remote: List<CloudShieldRule>, allowDeletes: Boolean): Boolean {
        var changed = false
        val androidRules = remote.filter { it.platform == "ANDROID" || it.platform == "ALL" }
        val localBlocked = dao.getBlockedAppsOnce().associateBy { it.packageName }
        val localAllowed = dao.getAllowedAppsOnce().associateBy { it.packageName }

        val remoteBlockedIds = mutableSetOf<String>()
        val remoteAllowedIds = mutableSetOf<String>()

        androidRules.forEach { rule ->
            val pkg = rule.identifier.trim()
            if (pkg.isEmpty()) return@forEach
            val cat = runCatching { AppCategory.valueOf(rule.category) }.getOrDefault(AppCategory.CUSTOM)
            if (rule.ruleType == "ALLOWED") {
                remoteAllowedIds.add(pkg)
                syncedAndroidAllowedPackages.add(pkg)
                val existing = localAllowed[pkg]
                if (existing == null || existing.label != rule.label || existing.category != cat) {
                    dao.deleteBlockedApp(pkg)
                    dao.insertAllowedApp(AllowedAppEntity(pkg, rule.label, cat))
                    changed = true
                }
            } else {
                remoteBlockedIds.add(pkg)
                syncedAndroidBlockedPackages.add(pkg)
                val existing = localBlocked[pkg]
                if (existing == null || existing.label != rule.label || existing.category != cat || existing.blockedDuringBreak != rule.blockedDuringBreak) {
                    dao.deleteAllowedApp(pkg)
                    dao.insertBlockedApp(BlockedAppEntity(pkg, rule.label, cat, rule.blockedDuringBreak))
                    changed = true
                }
            }
        }

        if (allowDeletes) {
            localBlocked.keys.filter { it in syncedAndroidBlockedPackages && it !in remoteBlockedIds }.forEach { pkg ->
                dao.deleteBlockedApp(pkg)
                syncedAndroidBlockedPackages.remove(pkg)
                changed = true
            }
            localAllowed.keys.filter { it in syncedAndroidAllowedPackages && it !in remoteAllowedIds }.forEach { pkg ->
                dao.deleteAllowedApp(pkg)
                syncedAndroidAllowedPackages.remove(pkg)
                changed = true
            }
        }
        return changed
    }

    private suspend fun applyRemotePreferences(cp: CloudPreferences): Boolean {
        var changed = false
        val current = localRepo.getSettingsOnce()
        val next = current.copy(
            themeMode = runCatching { ThemeMode.valueOf(cp.themeMode) }.getOrDefault(current.themeMode),
            strictDefault = cp.strictDefault,
            assistantBubbleEnabled = cp.assistantBubbleEnabled,
            autoSummaryEnabled = cp.autoSummaryEnabled,
            voiceOfflineOnly = cp.voiceOfflineOnly,
            blockYoutubeShorts = runCatching { ShortsMode.valueOf(cp.blockYoutubeShorts) }.getOrDefault(current.blockYoutubeShorts),
            blockYoutubeApp = cp.blockYoutubeApp,
            blockYoutubeAppDuringBreaks = cp.blockYoutubeAppDuringBreaks,
            skipYoutubeHomeFeed = cp.skipYoutubeHomeFeed,
            blockAllExceptAllowed = cp.blockAllExceptAllowed,
            autoLaunchSnapGpt = cp.autoLaunchSnapGpt,
            snapGptPackage = cp.snapGptPackage.ifBlank { current.snapGptPackage },
            pwLectureOneDurationMinutes = cp.pwLectureOneDurationMinutes.toInt().coerceIn(30, 135),
            pwLectureTwoDurationMinutes = cp.pwLectureTwoDurationMinutes.toInt().coerceIn(30, 135)
        )
        if (next != current) {
            localRepo.updateSettings { next }
            changed = true
        }

        val curBc = dao.getBreakConfigOnce() ?: SeedData.defaultBreakConfig()
        val nextBc = curBc.copy(
            enabled = cp.earnedBreaksEnabled,
            tasksForShortBreak = cp.tasksForShortBreak.toInt().coerceIn(1, 20),
            shortBreakMinutes = cp.shortBreakMinutes.toInt().coerceIn(1, 60),
            tasksForLongBreak = cp.tasksForLongBreak.toInt().coerceIn(1, 30),
            longBreakMinutes = cp.longBreakMinutes.toInt().coerceIn(1, 90)
        )
        if (nextBc != curBc) {
            dao.insertBreakConfig(nextBc)
            changed = true
        }
        return changed
    }
}

private data class CoreSummarySlice(
    val profile: UserProfileDoc?,
    val taskCount: Int,
    val sessionCount: Int,
    val eventCount: Int,
    val goalCount: Int
)
