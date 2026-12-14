package com.example.ui

import android.app.Application
import android.util.Log
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import com.example.ai.StudyAiService
import com.example.data.FocusFlowRepository
import com.example.data.SeedData
import com.example.data.local.AllowedAppEntity
import com.example.data.local.BlockedAppEntity
import com.example.data.local.BreakConfigEntity
import com.example.data.local.CalendarEventEntity
import com.example.data.local.ChapterEntity
import com.example.data.local.CustomCatalogAppEntity
import com.example.data.local.DashboardWidgetEntity
import com.example.data.local.FocusFlowDao
import com.example.data.local.FocusFlowDatabase
import com.example.data.local.FocusSessionEntity
import com.example.data.local.PresetChapterEntity
import com.example.data.local.PresetEntity
import com.example.data.local.PresetTaskEntity
import com.example.data.local.SessionChapterEntity
import com.example.data.local.SessionSummaryEntity
import com.example.data.local.SessionTaskEntity
import com.example.data.local.SettingsDataStore
import com.example.data.local.StudyGoalEntity
import com.example.data.local.StudyTaskEntity
import com.example.data.local.SubjectEntity
import com.example.data.local.SubtaskEntity
import com.example.data.remote.CloudSyncSummary
import com.example.data.remote.CloudSyncUiState
import com.example.data.remote.CloudWorkspaceCoordinator
import com.example.data.remote.FirestoreSyncRepository
import com.example.data.remote.FocusFlowPlatformBridge
import com.example.data.remote.FocusClockSyncRepository
import com.example.data.remote.OperationType
import com.example.data.remote.handleFirestoreError
import com.example.domain.BlockPolicy
import com.example.domain.EarnedBreakCalculator
import com.example.domain.SessionClock
import com.example.domain.StudyCalendarEngine
import com.example.domain.StudyPlanParser
import com.example.domain.StudyStatsCalculator
import com.example.model.ActiveShieldAlert
import com.example.model.AiProviderProfile
import com.example.model.AppCategory
import com.example.model.AppSettings
import com.example.model.CatalogApp
import com.example.model.DraftStudyTask
import com.example.model.EarnedBreakSnapshot
import com.example.model.FocusMode
import com.example.model.PermissionHealth
import com.example.model.ProgressRange
import com.example.model.SessionStatus
import com.example.model.SessionTimeSnapshot
import com.example.model.StudyQuote
import com.example.model.StudyStats
import com.example.model.SubjectPlan
import com.example.model.TaskOrigin
import com.example.model.TasksSubTab
import com.example.model.WidgetPresetTask
import com.example.nativebridge.ShieldPolicySnapshot
import com.example.nativebridge.ShieldStateBridge
import com.google.firebase.Firebase
import com.google.firebase.auth.auth
import com.google.firebase.firestore.FirebaseFirestore
import com.google.firebase.firestore.FirebaseFirestoreException
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.catch
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.collect
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch
import java.util.UUID

private const val TAG = "FocusFlowVM"

data class FocusFlowUiState(
    val currentRoute: FocusRoute = FocusRoute.Tab(TopTab.HOME),
    val backStack: List<FocusRoute> = emptyList(),
    val nowMs: Long = System.currentTimeMillis(),
    val settings: AppSettings = AppSettings(),
    val providers: List<AiProviderProfile> = emptyList(),
    val subjects: List<SubjectEntity> = emptyList(),
    val chapters: List<ChapterEntity> = emptyList(),
    val studyTasks: List<StudyTaskEntity> = emptyList(),
    val subtasks: List<SubtaskEntity> = emptyList(),
    val sessions: List<FocusSessionEntity> = emptyList(),
    val sessionChapters: List<SessionChapterEntity> = emptyList(),
    val sessionTasks: List<SessionTaskEntity> = emptyList(),
    val presets: List<PresetEntity> = emptyList(),
    val presetChapters: List<PresetChapterEntity> = emptyList(),
    val presetTasks: List<PresetTaskEntity> = emptyList(),
    val blockedApps: List<BlockedAppEntity> = emptyList(),
    val allowedApps: List<AllowedAppEntity> = emptyList(),
    val customCatalogApps: List<CustomCatalogAppEntity> = emptyList(),
    val breakConfig: BreakConfigEntity = SeedData.defaultBreakConfig(),
    val summaries: List<SessionSummaryEntity> = emptyList(),
    val widgets: List<DashboardWidgetEntity> = emptyList(),
    val calendarEvents: List<CalendarEventEntity> = emptyList(),
    val studyGoals: List<StudyGoalEntity> = emptyList(),
    val activeSession: FocusSessionEntity? = null,
    val activeTime: SessionTimeSnapshot? = null,
    val activeEarnedBreaks: EarnedBreakSnapshot? = null,
    val stats: StudyStats = StudyStats(0, 0, 0, 0, 0, 0, 0, 0, emptyList(), emptyList(), emptyList(), emptyList()),
    val quoteIndex: Int = 0,
    val permissionHealth: PermissionHealth = PermissionHealth(false, false, false, true, false),
    val shieldAlert: ActiveShieldAlert? = null,
    val guardStatusBanner: String? = null,
    val snapGptBanner: String? = null,
    val voiceListening: Boolean = false,
    val voicePartial: String = "",
    val voiceError: String? = null,
    val aiBusy: Boolean = false,
    val aiError: String? = null,
    val aiNotice: String? = null,
    val summaryGeneratingSessionId: Long? = null,
    val summaryError: String? = null,
    val providerTestStatus: String? = null,
    val toastMessage: String? = null,
    val tasksSubTab: TasksSubTab = TasksSubTab.TODAY,
    val dailyTodoBusy: Boolean = false,
    val triggerTodayDictate: Boolean = false,
    val userEmail: String? = null,
    val userDisplayName: String? = null,
    val cloudSyncState: CloudSyncUiState<CloudSyncSummary> = CloudSyncUiState.Loading,
    val cloudSyncBusy: Boolean = false,
    val pairedFocusClockDeviceId: String = "",
    val focusClockSyncMessage: String? = null
) {
    val currentQuote: StudyQuote
        get() = SeedData.STUDY_QUOTES[quoteIndex % SeedData.STUDY_QUOTES.size]

    val allCatalogApps: List<CatalogApp>
        get() {
            val base = SeedData.CATALOG_APPS.associateBy { it.packageName }.toMutableMap()
            customCatalogApps.forEach {
                base[it.packageName] = CatalogApp(it.packageName, it.label, it.category, isCustom = true)
            }
            return base.values.toList()
        }

    val activeProvider: AiProviderProfile?
        get() = providers.find { it.id == settings.activeProviderId }
}

class FocusFlowViewModel(
    private val dao: FocusFlowDao,
    private val repository: FocusFlowRepository,
    private val firestoreRepository: FirestoreSyncRepository,
    private val focusClockRepository: FocusClockSyncRepository,
    private val platformBridge: FocusFlowPlatformBridge,
    private val currentUserId: String,
    private val userEmail: String?,
    private val userDisplayName: String?
) : ViewModel() {

    private val aiService = StudyAiService()
    private val cloudCoordinator = CloudWorkspaceCoordinator(dao, repository, firestoreRepository)
    private var cloudSyncJob: Job? = null
    private var cloudRealtimeJob: Job? = null

    private val _route = MutableStateFlow<FocusRoute>(FocusRoute.Tab(TopTab.HOME))
    private val _backStack = MutableStateFlow<List<FocusRoute>>(emptyList())
    private val _nowMs = MutableStateFlow(System.currentTimeMillis())
    private val _quoteIndex = MutableStateFlow(0)
    private val _permissions = MutableStateFlow(platformBridge.checkPermissions())
    private val _guardBanner = MutableStateFlow<String?>(null)
    private val _snapGptBanner = MutableStateFlow<String?>(null)
    private val _voiceListening = MutableStateFlow(false)
    private val _voicePartial = MutableStateFlow("")
    private val _voiceError = MutableStateFlow<String?>(null)
    private val _aiBusy = MutableStateFlow(false)
    private val _aiError = MutableStateFlow<String?>(null)
    private val _aiNotice = MutableStateFlow<String?>(null)
    private val _summaryGenId = MutableStateFlow<Long?>(null)
    private val _summaryError = MutableStateFlow<String?>(null)
    private val _providerTestStatus = MutableStateFlow<String?>(null)
    private val _cloudSyncBusy = MutableStateFlow(false)
    private val _focusClockDeviceId = MutableStateFlow("")
    private val _focusClockSyncMessage = MutableStateFlow<String?>(null)
    private val _toast = MutableStateFlow<String?>(null)
    private val _tasksSubTab = MutableStateFlow(TasksSubTab.TODAY)
    private val _dailyTodoBusy = MutableStateFlow(false)
    private val _triggerTodayDictate = MutableStateFlow(false)

    private val cloudSummaryFlow = cloudCoordinator.observeCloudSummary(currentUserId)
        .map<CloudSyncSummary, CloudSyncUiState<CloudSyncSummary>> { summary ->
            CloudSyncUiState.Success(summary)
        }
        .catch { e ->
            if (e is CancellationException) {
                val rootCause = e.cause as? FirebaseFirestoreException ?: e
                handleFirestoreError(rootCause, OperationType.LIST, "users/$currentUserId/studyTasks")
            } else {
                val message = handleFirestoreError(e, OperationType.LIST, "users/$currentUserId/studyTasks")
                emit(CloudSyncUiState.Error(message))
            }
        }

    private val baseDataFlow = combine(
        repository.settingsFlow,
        repository.providersFlow,
        repository.subjectsFlow,
        repository.chaptersFlow,
        repository.studyTasksFlow
    ) { settings, providers, subjects, chapters, studyTasks ->
        BaseDataSlice(settings, providers, subjects, chapters, studyTasks)
    }

    private val sessionDataFlow = combine(
        repository.subtasksFlow,
        repository.sessionsFlow,
        repository.sessionChaptersFlow,
        repository.sessionTasksFlow,
        repository.breakConfigFlow
    ) { subtasks, sessions, sessionChapters, sessionTasks, breakConfig ->
        SessionDataSlice(subtasks, sessions, sessionChapters, sessionTasks, breakConfig)
    }

    private val auxDataFlow = combine(
        repository.presetsFlow,
        repository.presetChaptersFlow,
        repository.presetTasksFlow,
        repository.blockedAppsFlow,
        repository.allowedAppsFlow
    ) { presets, presetChapters, presetTasks, blockedApps, allowedApps ->
        AuxDataSlice(presets, presetChapters, presetTasks, blockedApps, allowedApps)
    }

    private val metaDataFlow = combine(
        repository.customCatalogAppsFlow,
        repository.summariesFlow,
        repository.widgetsFlow,
        repository.calendarEventsFlow,
        repository.studyGoalsFlow
    ) { customCatalog, summaries, widgets, calendarEvents, studyGoals ->
        MetaDataSlice(customCatalog, summaries, widgets, calendarEvents, studyGoals)
    }

    private val transientFlow = combine(
        combine(_route, _backStack, _nowMs, _quoteIndex, _permissions) { r, bs, now, q, p ->
            NavTransient(r, bs, now, q, p)
        },
        combine(ShieldStateBridge.activeAlert, _guardBanner, _snapGptBanner, _toast) { a, g, s, t ->
            BannerTransient(a, g, s, t)
        },
        combine(
            combine(_voiceListening, _voicePartial, _voiceError) { vl, vp, ve -> Triple(vl, vp, ve) },
            _aiBusy,
            _aiError,
            _dailyTodoBusy,
            _triggerTodayDictate
        ) { voiceTriple, ab, ae, dtb, ttd ->
            VoiceAiTransient(voiceTriple.first, voiceTriple.second, voiceTriple.third, ab, ae, dtb, ttd)
        },
        combine(_aiNotice, _summaryGenId, _summaryError, _providerTestStatus, _tasksSubTab) { an, sg, se, pt, tst ->
            ExtraAiTransient(an, sg, se, pt, tst)
        },
        combine(cloudSummaryFlow, _cloudSyncBusy, _focusClockDeviceId, _focusClockSyncMessage) { cloudState, busy, deviceId, clockMessage ->
            CloudTransient(cloudState, busy, deviceId, clockMessage)
        }
    ) { nav, banner, voiceAi, extraAi, cloud ->
        AllTransient(nav, banner, voiceAi, extraAi, cloud)
    }

    val uiState: StateFlow<FocusFlowUiState> = combine(
        baseDataFlow,
        sessionDataFlow,
        auxDataFlow,
        metaDataFlow,
        transientFlow
    ) { base, sess, aux, meta, tr ->
        val now = tr.nav.nowMs
        val activeSession = sess.sessions.firstOrNull { it.status == SessionStatus.ACTIVE }
        val activeTime = activeSession?.let { SessionClock.computeSnapshot(it, now) }
        val activeEarnedBreaks = activeSession?.let { active ->
            val doneCount = sess.sessionTasks.count { it.sessionId == active.id && it.completed }
            EarnedBreakCalculator.compute(
                completedTasks = doneCount,
                shortBreaksUsed = active.shortBreaksUsed,
                longBreaksUsed = active.longBreaksUsed,
                config = sess.breakConfig
            )
        }
        val stats = StudyStatsCalculator.compute(
            sessions = sess.sessions,
            sessionChapters = sess.sessionChapters,
            sessionTasks = sess.sessionTasks,
            standaloneTasks = base.studyTasks,
            subjects = base.subjects,
            chapters = base.chapters,
            nowMs = now
        )

        FocusFlowUiState(
            currentRoute = tr.nav.route,
            backStack = tr.nav.backStack,
            nowMs = now,
            settings = base.settings,
            providers = base.providers,
            subjects = base.subjects,
            chapters = base.chapters,
            studyTasks = base.studyTasks,
            subtasks = sess.subtasks,
            sessions = sess.sessions,
            sessionChapters = sess.sessionChapters,
            sessionTasks = sess.sessionTasks,
            presets = aux.presets,
            presetChapters = aux.presetChapters,
            presetTasks = aux.presetTasks,
            blockedApps = aux.blockedApps,
            allowedApps = aux.allowedApps,
            customCatalogApps = meta.customCatalog,
            breakConfig = sess.breakConfig,
            summaries = meta.summaries,
            widgets = meta.widgets,
            calendarEvents = meta.calendarEvents,
            studyGoals = meta.studyGoals,
            activeSession = activeSession,
            activeTime = activeTime,
            activeEarnedBreaks = activeEarnedBreaks,
            stats = stats,
            quoteIndex = tr.nav.quoteIndex,
            permissionHealth = tr.nav.permissions,
            shieldAlert = tr.banner.alert,
            guardStatusBanner = tr.banner.guardBanner,
            snapGptBanner = tr.banner.snapGptBanner,
            voiceListening = tr.voiceAi.listening,
            voicePartial = tr.voiceAi.partial,
            voiceError = tr.voiceAi.error,
            aiBusy = tr.voiceAi.aiBusy,
            aiError = tr.voiceAi.aiError,
            aiNotice = tr.extraAi.aiNotice,
            summaryGeneratingSessionId = tr.extraAi.summaryGenId,
            summaryError = tr.extraAi.summaryError,
            providerTestStatus = tr.extraAi.providerTestStatus,
            toastMessage = tr.banner.toast,
            tasksSubTab = tr.extraAi.tasksSubTab,
            dailyTodoBusy = tr.voiceAi.dailyTodoBusy,
            triggerTodayDictate = tr.voiceAi.triggerTodayDictate,
            userEmail = userEmail,
            userDisplayName = userDisplayName,
            cloudSyncState = tr.cloud.state,
            cloudSyncBusy = tr.cloud.busy,
            pairedFocusClockDeviceId = tr.cloud.focusClockDeviceId,
            focusClockSyncMessage = tr.cloud.focusClockMessage
        )
    }.stateIn(
        scope = viewModelScope,
        started = SharingStarted.WhileSubscribed(5000),
        initialValue = FocusFlowUiState(userEmail = userEmail, userDisplayName = userDisplayName)
    )

    init {
        viewModelScope.launch {
            focusClockRepository.observePairedDevices(currentUserId).collect { devices ->
                val device = devices.firstOrNull()
                _focusClockDeviceId.value = device?.deviceId.orEmpty()
                if (device != null && _focusClockSyncMessage.value.isNullOrBlank()) {
                    _focusClockSyncMessage.value = if (device.online) {
                        "Focus Clock paired and online."
                    } else {
                        "Focus Clock paired; waiting for the ESP8266 to connect."
                    }
                }
            }
        }
        viewModelScope.launch {
            focusClockRepository.observeAndAcknowledgeCompletedSessions(currentUserId)
                .catch { error -> Log.w(TAG, "Focus Clock phone acknowledgement listener stopped", error) }
                .collect { }
        }
        viewModelScope.launch {
            repository.ensureSeeded()
            syncWorkspaceWithCloud(showSuccessToast = false)
        }
        startClockTicker()
    }

    fun syncWorkspaceWithCloud(showSuccessToast: Boolean = true) {
        cloudSyncJob?.cancel()
        cloudSyncJob = viewModelScope.launch {
            _cloudSyncBusy.value = true
            try {
                Firebase.auth.currentUser?.let { user ->
                    if (user.uid == currentUserId) {
                        firestoreRepository.ensureUserProfile(user)
                    }
                }
                val result = cloudCoordinator.performBiDirectionalSync(currentUserId)
                if (result.isSuccess) {
                    if (cloudRealtimeJob?.isActive != true) {
                        cloudRealtimeJob = cloudCoordinator.startRealtimeObservers(
                            userId = currentUserId,
                            scope = viewModelScope,
                            onRemoteApplied = { platformBridge.refreshWidgets() }
                        )
                    }
                    platformBridge.refreshWidgets()
                    if (showSuccessToast) {
                        _toast.value = "Synced workspace across devices."
                    }
                } else if (showSuccessToast) {
                    _toast.value = result.exceptionOrNull()?.localizedMessage ?: "Cloud sync failed."
                }
            } finally {
                _cloudSyncBusy.value = false
            }
        }
    }

    fun pairFocusClockDevice(deviceId: String) {
        viewModelScope.launch {
            runCatching { focusClockRepository.pairDevice(currentUserId, deviceId) }
                .onSuccess {
                    _focusClockDeviceId.value = deviceId.trim()
                    _focusClockSyncMessage.value = "Focus Clock paired. Keep the ESP8266 connected to Wi-Fi."
                    _toast.value = "Focus Clock paired successfully."
                    uiState.value.activeSession?.let { active ->
                        cloudCoordinator.syncSessionById(currentUserId, active.id)
                        sendSessionStartToFocusClock(active.id)
                    }
                }
                .onFailure { error ->
                    _focusClockSyncMessage.value = error.localizedMessage ?: "Could not pair Focus Clock."
                    _toast.value = _focusClockSyncMessage.value
                }
        }
    }

    fun unpairFocusClockDevice() {
        val deviceId = _focusClockDeviceId.value
        if (deviceId.isBlank()) return
        viewModelScope.launch {
            runCatching { focusClockRepository.unpairDevice(currentUserId, deviceId) }
                .onSuccess {
                    _focusClockDeviceId.value = ""
                    _focusClockSyncMessage.value = "Focus Clock unpaired."
                    _toast.value = "Focus Clock disconnected."
                }
                .onFailure { error ->
                    _focusClockSyncMessage.value = error.localizedMessage ?: "Could not unpair Focus Clock."
                }
        }
    }

    private suspend fun sendSessionStartToFocusClock(sessionId: Long) {
        val deviceId = _focusClockDeviceId.value
        if (deviceId.isBlank()) return
        val session = dao.getSessionById(sessionId) ?: return
        runCatching {
            focusClockRepository.publishStartCommand(currentUserId, deviceId, session)
        }.onSuccess {
            _focusClockSyncMessage.value = "Focus session sent to the ESP8266 clock."
        }.onFailure { error ->
            _focusClockSyncMessage.value = "Phone focus is active; clock sync pending: ${error.localizedMessage ?: "cloud error"}"
        }
    }

    private suspend fun sendSessionStopToFocusClock(sessionId: Long, endedAtMs: Long) {
        val deviceId = _focusClockDeviceId.value
        if (deviceId.isBlank()) return
        runCatching {
            focusClockRepository.publishStopCommand(currentUserId, deviceId, sessionId, endedAtMs)
        }.onSuccess {
            _focusClockSyncMessage.value = "Stop command sent to the ESP8266 clock."
        }.onFailure { error ->
            _focusClockSyncMessage.value = "Session saved in FocusFlow; clock will sync when cloud is reachable: ${error.localizedMessage ?: "cloud error"}"
        }
    }

    fun prepareForSignOut() {
        cloudRealtimeJob?.cancel()
        cloudRealtimeJob = null
        cloudSyncJob?.cancel()
        cloudSyncJob = null
    }

    private fun startClockTicker() {
        viewModelScope.launch {
            while (true) {
                delay(1000L)
                val now = System.currentTimeMillis()
                _nowMs.value = now
                val state = uiState.value
                val active = state.activeSession
                val time = active?.let { SessionClock.computeSnapshot(it, now) }

                // Settle naturally finished breaks & timed sessions
                if (active != null && time != null) {
                    if (active.breakEndsAt != null && now >= active.breakEndsAt) {
                        repository.settleExpiredBreakIfNeeded(active.id, now)
                    }
                    if (time.isTimedFinished) {
                        val exactEnd = SessionClock.computeExactEndedAt(active, now)
                        finishSessionAndShowSummary(active.id, exactEnd, abandoned = false)
                    }
                }

                // Sync ShieldStateBridge + Foreground Notification Service
                val remainingStr = when {
                    time == null -> ""
                    time.isOnBreak -> SessionClock.formatClock(time.breakRemainingMs)
                    time.remainingMs != null -> SessionClock.formatClock(time.remainingMs)
                    else -> SessionClock.formatClock(time.focusElapsedMs)
                }
                ShieldStateBridge.updatePolicy(
                    ShieldPolicySnapshot(
                        sessionActive = active != null,
                        sessionLabel = active?.label.orEmpty(),
                        remainingLabel = remainingStr,
                        onBreak = time?.isOnBreak == true,
                        settings = state.settings,
                        blockedApps = state.blockedApps,
                        allowedApps = state.allowedApps
                    )
                )

                if (active != null && time != null) {
                    val notifTitle = if (time.isOnBreak) {
                        "On Break · ${active.label}"
                    } else {
                        "Focusing · ${active.label}"
                    }
                    val notifSubtitle = if (time.isOnBreak) {
                        "${SessionClock.formatClock(time.breakRemainingMs)} break remaining"
                    } else if (time.remainingMs != null) {
                        "${SessionClock.formatClock(time.remainingMs)} remaining"
                    } else {
                        "${SessionClock.formatClock(time.focusElapsedMs)} elapsed"
                    }
                    platformBridge.syncTimerService(true, notifTitle, notifSubtitle)
                } else {
                    platformBridge.syncTimerService(false, "", "")
                }

                // Fallback UsageStats foreground polling when Accessibility service is off
                if (active != null && !state.permissionHealth.accessibilityEnabled && state.permissionHealth.usageStatsGranted) {
                    val fgPkg = platformBridge.queryRecentForegroundPackage()
                    if (fgPkg != null && !BlockPolicy.ESSENTIAL_PACKAGES.contains(fgPkg)) {
                        val label = state.allCatalogApps.find { it.packageName == fgPkg }?.label ?: fgPkg
                        val decision = BlockPolicy.evaluateApp(
                            packageName = fgPkg,
                            appLabel = label,
                            sessionActive = true,
                            onBreak = time?.isOnBreak == true,
                            settings = state.settings,
                            blockedApps = state.blockedApps,
                            allowedApps = state.allowedApps
                        )
                        if (decision.shouldBlock) {
                            val alert = ActiveShieldAlert(
                                packageName = fgPkg,
                                appLabel = label,
                                reason = decision.reason,
                                isYoutubeShorts = false,
                                isYoutubeApp = fgPkg == BlockPolicy.YOUTUBE_PACKAGE
                            )
                            if (ShieldStateBridge.appInForeground.value) {
                                ShieldStateBridge.triggerAlert(alert)
                            } else {
                                platformBridge.showShieldOverlay(alert)
                            }
                        }
                    }
                }
            }
        }
    }

    override fun onCleared() {
        super.onCleared()
        cloudRealtimeJob?.cancel()
        cloudSyncJob?.cancel()
        platformBridge.release()
    }

    // Navigation
    fun selectTopTab(tab: TopTab) {
        _backStack.value = emptyList()
        _route.value = FocusRoute.Tab(tab)
    }

    fun selectTasksSubTab(subTab: TasksSubTab) {
        _tasksSubTab.value = subTab
    }

    fun openTodayTodoScreen(triggerDictation: Boolean = false) {
        _backStack.value = emptyList()
        _tasksSubTab.value = TasksSubTab.TODAY
        _triggerTodayDictate.value = triggerDictation
        _route.value = FocusRoute.Tab(TopTab.TASKS)
    }

    fun consumeTodayDictateTrigger() {
        _triggerTodayDictate.value = false
    }

    fun navigateTo(route: FocusRoute) {
        _backStack.value = _backStack.value + _route.value
        _route.value = route
    }

    fun navigateBack(): Boolean {
        val stack = _backStack.value
        if (stack.isNotEmpty()) {
            _route.value = stack.last()
            _backStack.value = stack.dropLast(1)
            return true
        }
        if (_route.value !is FocusRoute.Tab) {
            _route.value = FocusRoute.Tab(TopTab.HOME)
            return true
        }
        return false
    }

    fun refreshPermissions() {
        _permissions.value = platformBridge.checkPermissions()
    }

    fun nextQuote() {
        val size = SeedData.STUDY_QUOTES.size
        if (size <= 1) return
        val current = _quoteIndex.value % size
        val candidates = (0 until size).filter { it != current }
        _quoteIndex.value = candidates.random()
    }

    fun setChapterConfidence(chapterId: Long, stars: Int) {
        val clamped = stars.coerceIn(1, 5)
        viewModelScope.launch {
            repository.updateSettings { settings ->
                settings.copy(chapterConfidence = settings.chapterConfidence + (chapterId to clamped))
            }
            cloudCoordinator.syncChapterById(currentUserId, chapterId)
        }
    }

    fun clearToast() {
        _toast.value = null
    }

    fun showToast(msg: String) {
        _toast.value = msg
    }

    fun dismissSnapGptBanner() {
        _snapGptBanner.value = null
    }

    fun dismissGuardBanner() {
        _guardBanner.value = null
    }

    fun dismissShieldAlert() {
        ShieldStateBridge.clearAlert()
    }

    fun openWidget(widget: DashboardWidgetEntity) {
        when (widget.action) {
            com.example.model.WidgetAction.OPEN_STATISTICS -> selectTopTab(TopTab.STATISTICS)
            com.example.model.WidgetAction.OPEN_AI_SETUP -> navigateTo(FocusRoute.AiSettings)
            com.example.model.WidgetAction.OPEN_CALENDAR -> selectTopTab(TopTab.CALENDAR)
            com.example.model.WidgetAction.START_SESSION -> {
                when (widget.type) {
                    com.example.model.WidgetType.PROGRESS -> selectTopTab(TopTab.STATISTICS)
                    com.example.model.WidgetType.CALENDAR -> selectTopTab(TopTab.CALENDAR)
                    else -> navigateTo(
                        FocusRoute.SessionPrep(
                            title = widget.title,
                            mode = widget.mode,
                            durationMinutes = widget.durationMinutes ?: 25,
                            strictMode = widget.strictMode,
                            initialSubjectId = widget.subjectId,
                            widgetId = widget.id
                        )
                    )
                }
            }
        }
    }

    fun updateWidgetProgressRange(widget: DashboardWidgetEntity, range: ProgressRange) {
        viewModelScope.launch {
            val savedId = repository.saveWidget(widget.copy(progressRange = range))
            cloudCoordinator.syncWidgetById(currentUserId, savedId)
            platformBridge.refreshWidgets()
        }
    }

    fun saveWidget(widget: DashboardWidgetEntity) {
        viewModelScope.launch {
            val savedId = repository.saveWidget(widget)
            cloudCoordinator.syncWidgetById(currentUserId, savedId)
            platformBridge.refreshWidgets()
        }
    }

    fun saveWidgetWithTasks(widget: DashboardWidgetEntity, tasks: List<WidgetPresetTask>) {
        viewModelScope.launch {
            val savedId = repository.saveWidget(widget)
            val cleaned = tasks
                .map { it.copy(title = it.title.trim(), estimatedMinutes = it.estimatedMinutes.coerceIn(5, 240)) }
                .filter { it.title.isNotEmpty() }
            repository.updateSettings { settings ->
                val next = settings.widgetPresetTasks.toMutableMap()
                if (cleaned.isEmpty()) next.remove(savedId) else next[savedId] = cleaned
                settings.copy(widgetPresetTasks = next)
            }
            cloudCoordinator.syncWidgetById(currentUserId, savedId)
            platformBridge.refreshWidgets()
        }
    }

    fun startWidgetSession(widget: DashboardWidgetEntity, launchMinimized: Boolean = false) {
        viewModelScope.launch {
            val sessionId = repository.startSessionFromWidget(widget.id)
            platformBridge.refreshWidgets()
            if (sessionId > 0L) {
                cloudCoordinator.syncSessionById(currentUserId, sessionId)
                sendSessionStartToFocusClock(sessionId)
                if (uiState.value.settings.autoLaunchSnapGpt) {
                    val pkg = uiState.value.settings.snapGptPackage
                    val launched = platformBridge.launchPackage(pkg)
                    _snapGptBanner.value = if (launched) {
                        "SnapGPT started automatically ($pkg)"
                    } else {
                        "Auto-launch enabled for $pkg (app not installed on this device)."
                    }
                }
                _backStack.value = emptyList()
                _route.value = FocusRoute.Tab(if (launchMinimized) TopTab.HOME else TopTab.FOCUS)
                _toast.value = "Started ${widget.title}."
            }
        }
    }

    fun deleteWidget(id: Long) {
        viewModelScope.launch {
            repository.deleteWidget(id)
            repository.updateSettings { s ->
                s.copy(
                    widgetPresetTasks = s.widgetPresetTasks - id,
                    androidWidgetBindings = s.androidWidgetBindings.filterValues { it != id }
                )
            }
            cloudCoordinator.deleteWidgetCloud(currentUserId, id)
            platformBridge.refreshWidgets()
        }
    }

    fun moveWidget(id: Long, delta: Int) {
        viewModelScope.launch {
            repository.moveWidget(id, delta)
            cloudCoordinator.syncAllWidgets(currentUserId)
            platformBridge.refreshWidgets()
        }
    }

    fun resetWidgets() {
        viewModelScope.launch {
            val existingIds = dao.getWidgetsOnce().map { it.id }
            repository.resetDefaultWidgets()
            existingIds.forEach { oldId -> cloudCoordinator.deleteWidgetCloud(currentUserId, oldId) }
            cloudCoordinator.syncAllWidgets(currentUserId)
            platformBridge.refreshWidgets()
            _toast.value = "Default dashboard widgets restored."
        }
    }

    // Subjects & Chapters
    fun addSubject(name: String) {
        viewModelScope.launch {
            val id = repository.addSubject(name)
            if (id > 0L) cloudCoordinator.syncSubjectById(currentUserId, id)
        }
    }

    fun renameSubject(subject: SubjectEntity, name: String) {
        viewModelScope.launch {
            repository.renameSubject(subject, name)
            cloudCoordinator.syncSubjectById(currentUserId, subject.id)
        }
    }

    fun deleteCustomSubject(subject: SubjectEntity) {
        viewModelScope.launch {
            val chapterIds = dao.getChaptersOnce().filter { it.subjectId == subject.id }.map { it.id }
            repository.deleteCustomSubject(subject)
            chapterIds.forEach { chId -> cloudCoordinator.deleteChapterCloud(currentUserId, chId) }
            cloudCoordinator.deleteSubjectCloud(currentUserId, subject.id)
        }
    }

    fun addChapter(subjectId: Long, name: String) {
        viewModelScope.launch {
            val id = repository.addChapter(subjectId, name)
            if (id > 0L) cloudCoordinator.syncChapterById(currentUserId, id)
        }
    }

    fun renameChapter(chapter: ChapterEntity, name: String) {
        viewModelScope.launch {
            repository.renameChapter(chapter, name)
            cloudCoordinator.syncChapterById(currentUserId, chapter.id)
        }
    }

    fun deleteChapter(chapterId: Long) {
        viewModelScope.launch {
            repository.deleteChapter(chapterId)
            cloudCoordinator.deleteChapterCloud(currentUserId, chapterId)
        }
    }

    // Tasks & Subtasks
    fun saveStudyTask(
        existingId: Long?,
        title: String,
        subjectId: Long?,
        chapterId: Long?,
        estimatedMinutes: Int?,
        subtasks: List<String>,
        scheduledDateKey: String? = null
    ) {
        viewModelScope.launch {
            val savedId = repository.saveStudyTask(
                existingId = existingId,
                title = title,
                subjectId = subjectId,
                chapterId = chapterId,
                estimatedMinutes = estimatedMinutes,
                origin = TaskOrigin.MANUAL,
                subtaskTitles = subtasks,
                scheduledDateKey = scheduledDateKey
            )
            cloudCoordinator.syncSingleTaskById(currentUserId, savedId)
            platformBridge.refreshWidgets()
        }
    }

    fun toggleStudyTask(task: StudyTaskEntity) {
        viewModelScope.launch {
            repository.toggleStudyTaskDone(task)
            cloudCoordinator.syncSingleTaskById(currentUserId, task.id)
            platformBridge.refreshWidgets()
        }
    }

    fun updateStudyTaskDuration(task: StudyTaskEntity, newMinutes: Int?) {
        viewModelScope.launch {
            repository.updateTaskDuration(task, newMinutes)
            cloudCoordinator.syncSingleTaskById(currentUserId, task.id)
            platformBridge.refreshWidgets()
        }
    }

    fun dismissCarryoverTask(task: StudyTaskEntity) {
        viewModelScope.launch {
            repository.dismissCarryoverTask(task)
            cloudCoordinator.syncSingleTaskById(currentUserId, task.id)
            platformBridge.refreshWidgets()
            _toast.value = "Dismissed leftover reminder."
        }
    }

    fun generateAndSaveDailyTodos(
        rawPlan: String,
        origin: TaskOrigin = TaskOrigin.AI_VOICE,
        targetDateKey: String = StudyCalendarEngine.todayDateKey()
    ) {
        val clean = rawPlan.trim()
        if (clean.isEmpty()) return
        viewModelScope.launch {
            _dailyTodoBusy.value = true
            try {
                val state = uiState.value
                val extractResult = runCatching {
                    aiService.extractDailyTodos(
                        dictatedPlan = clean,
                        subjects = state.subjects,
                        chapters = state.chapters,
                        activeProvider = state.activeProvider,
                        origin = origin
                    )
                }.getOrElse { err ->
                    if (err is CancellationException) throw err
                    Log.w(TAG, "Daily to-do AI extraction fallback to offline parser", err)
                    val localDrafts = StudyPlanParser.parseDailyTodos(
                        rawPlan = clean,
                        subjects = state.subjects,
                        chapters = state.chapters,
                        origin = origin
                    )
                    com.example.model.DailyTodoExtractResult(
                        tasks = localDrafts,
                        providerUsed = "Offline parser",
                        warning = err.localizedMessage
                    )
                }

                val drafts = extractResult.tasks.ifEmpty {
                    StudyPlanParser.parseDailyTodos(
                        rawPlan = clean,
                        subjects = state.subjects,
                        chapters = state.chapters,
                        origin = origin
                    )
                }
                if (drafts.isEmpty()) {
                    _toast.value = "Could not detect any to-do items. Try speaking or typing one item."
                    return@launch
                }

                val savedIds = repository.saveDailyTodosForDate(drafts, targetDateKey)
                savedIds.forEach { taskId ->
                    cloudCoordinator.syncSingleTaskById(currentUserId, taskId)
                }
                _tasksSubTab.value = TasksSubTab.TODAY
                platformBridge.refreshWidgets()
                _toast.value = "Added ${savedIds.size} item(s) to Today's To-Do (${extractResult.providerUsed})."
            } finally {
                _dailyTodoBusy.value = false
            }
        }
    }

    fun startFocusForTodoTask(task: StudyTaskEntity) {
        val state = uiState.value
        val subjectPlans = task.subjectId?.let { sId ->
            val subj = state.subjects.find { it.id == sId } ?: return@let emptyList()
            val chIds = listOfNotNull(task.chapterId)
            val chSummary = chIds.mapNotNull { cId -> state.chapters.find { it.id == cId }?.name }.joinToString(", ")
            listOf(SubjectPlan(sId, subj.name, chIds, chSummary))
        }.orEmpty()

        val focusMode = if (task.estimatedMinutes != null) FocusMode.TIMED else FocusMode.OPEN_ENDED
        startStudySession(
            label = task.title,
            mode = focusMode,
            plannedDurationMinutes = task.estimatedMinutes,
            strictMode = state.settings.strictDefault,
            rawStudyPlan = task.title,
            subjectPlans = subjectPlans,
            draftTasks = emptyList(),
            selectedStudyTaskIds = listOf(task.id),
            widgetId = null,
            launchMinimized = false
        )
    }

    fun deleteStudyTask(taskId: Long) {
        viewModelScope.launch {
            repository.deleteStudyTask(taskId)
            firestoreRepository.deleteStudyTask(currentUserId, taskId)
            platformBridge.refreshWidgets()
        }
    }

    fun toggleSubtask(subtask: SubtaskEntity) {
        viewModelScope.launch {
            repository.toggleSubtaskDone(subtask)
            cloudCoordinator.syncSingleTaskById(currentUserId, subtask.taskId)
        }
    }

    // Voice & AI Extraction
    fun startVoiceCapture(onResult: (String) -> Unit) {
        _voiceError.value = null
        _voicePartial.value = ""
        _voiceListening.value = true
        platformBridge.startVoiceListening(
            preferOffline = uiState.value.settings.voiceOfflineOnly,
            onPartial = { text -> _voicePartial.value = text },
            onFinal = { text ->
                _voiceListening.value = false
                _voicePartial.value = text
                onResult(text)
            },
            onFailure = { err ->
                _voiceListening.value = false
                _voiceError.value = err
            }
        )
    }

    fun stopVoiceCapture() {
        platformBridge.stopVoiceListening()
        _voiceListening.value = false
    }

    fun parseLocalTasks(
        rawPlan: String,
        subjectPlans: List<SubjectPlan>,
        origin: TaskOrigin = TaskOrigin.AI_TEXT
    ): List<DraftStudyTask> {
        val state = uiState.value
        return StudyPlanParser.parseLocal(rawPlan, subjectPlans, state.subjects, state.chapters, origin)
    }

    fun generateAiTasks(
        rawPlan: String,
        subjectPlans: List<SubjectPlan>,
        origin: TaskOrigin = TaskOrigin.AI_TEXT,
        onTasksReady: (List<DraftStudyTask>) -> Unit
    ) {
        viewModelScope.launch {
            _aiBusy.value = true
            _aiError.value = null
            _aiNotice.value = null
            try {
                val state = uiState.value
                val result = aiService.extractTasks(
                    studentPlan = rawPlan,
                    subjectPlans = subjectPlans,
                    subjects = state.subjects,
                    chapters = state.chapters,
                    activeProvider = state.activeProvider,
                    origin = origin
                )
                onTasksReady(result.tasks)
                _aiNotice.value = result.warning ?: "Suggested ${result.tasks.size} tasks via ${result.providerUsed}."
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                Log.e(TAG, "AI task extraction error", e)
                _aiError.value = e.localizedMessage ?: "AI extraction failed."
            } finally {
                _aiBusy.value = false
            }
        }
    }

    fun clearAiMessages() {
        _aiError.value = null
        _aiNotice.value = null
    }

    // Session lifecycle
    fun startStudySession(
        label: String,
        mode: FocusMode,
        plannedDurationMinutes: Int?,
        strictMode: Boolean,
        rawStudyPlan: String,
        subjectPlans: List<SubjectPlan>,
        draftTasks: List<DraftStudyTask>,
        selectedStudyTaskIds: List<Long>,
        widgetId: Long? = null,
        launchMinimized: Boolean = false
    ) {
        viewModelScope.launch {
            val sessionId = repository.startSession(
                label = label,
                mode = mode,
                plannedDurationMinutes = plannedDurationMinutes,
                strictMode = strictMode,
                rawStudyPlan = rawStudyPlan,
                subjectPlans = subjectPlans,
                draftTasks = draftTasks,
                selectedStudyTaskIds = selectedStudyTaskIds,
                widgetId = widgetId
            )
            if (uiState.value.settings.autoLaunchSnapGpt && sessionId > 0L) {
                val pkg = uiState.value.settings.snapGptPackage
                val launched = platformBridge.launchPackage(pkg)
                _snapGptBanner.value = if (launched) {
                    "SnapGPT started automatically ($pkg)"
                } else {
                    "Auto-launch enabled for $pkg (app not installed on this device)."
                }
            }
            if (sessionId > 0L) {
                cloudCoordinator.syncSessionById(currentUserId, sessionId)
                sendSessionStartToFocusClock(sessionId)
            }
            _backStack.value = emptyList()
            _route.value = FocusRoute.Tab(if (launchMinimized) TopTab.HOME else TopTab.FOCUS)
            platformBridge.refreshWidgets()
            if (launchMinimized) {
                _toast.value = "Focus session started right from Home."
            }
        }
    }

    fun toggleSessionTask(task: SessionTaskEntity) {
        viewModelScope.launch {
            repository.toggleSessionTask(task)
            task.studyTaskId?.let { cloudCoordinator.syncSingleTaskById(currentUserId, it) }
            cloudCoordinator.syncSessionById(currentUserId, task.sessionId)
            platformBridge.refreshWidgets()
        }
    }

    fun addTaskToActiveSession(title: String, minutes: Int) {
        val activeId = uiState.value.activeSession?.id ?: return
        viewModelScope.launch {
            repository.addTaskToActiveSession(activeId, title, minutes)
            cloudCoordinator.syncSessionById(currentUserId, activeId)
            platformBridge.refreshWidgets()
        }
    }

    fun deleteSessionTask(taskId: Long) {
        viewModelScope.launch {
            val sessionId = dao.getSessionTasksOnce().find { it.id == taskId }?.sessionId
            repository.deleteSessionTask(taskId)
            sessionId?.let { cloudCoordinator.syncSessionById(currentUserId, it) }
            platformBridge.refreshWidgets()
        }
    }

    fun startBreak(isLong: Boolean) {
        val activeId = uiState.value.activeSession?.id ?: return
        viewModelScope.launch {
            val ok = repository.startBreak(activeId, isLong)
            if (!ok) {
                _toast.value = "Complete more tasks to earn this break."
            } else {
                cloudCoordinator.syncSessionById(currentUserId, activeId)
                platformBridge.refreshWidgets()
            }
        }
    }

    fun endBreakEarly() {
        val activeId = uiState.value.activeSession?.id ?: return
        viewModelScope.launch {
            repository.endBreakEarly(activeId)
            cloudCoordinator.syncSessionById(currentUserId, activeId)
            platformBridge.refreshWidgets()
        }
    }

    fun updateActiveSessionDuration(newMinutes: Int?) {
        val activeId = uiState.value.activeSession?.id ?: return
        viewModelScope.launch {
            repository.updateSessionDuration(activeId, newMinutes)
            cloudCoordinator.syncSessionById(currentUserId, activeId)
            platformBridge.refreshWidgets()
        }
    }

    fun stopActiveSession(abandoned: Boolean = false) {
        val active = uiState.value.activeSession ?: return
        finishSessionAndShowSummary(active.id, System.currentTimeMillis(), abandoned)
    }

    private fun finishSessionAndShowSummary(sessionId: Long, endedAtMs: Long, abandoned: Boolean) {
        viewModelScope.launch {
            repository.completeSession(sessionId, endedAtMs, abandoned)
            cloudCoordinator.syncSessionById(currentUserId, sessionId)
            sendSessionStopToFocusClock(sessionId, endedAtMs)
            platformBridge.refreshWidgets()
            _backStack.value = listOf(FocusRoute.Tab(TopTab.HOME))
            _route.value = FocusRoute.SessionSummary(sessionId)
            if (uiState.value.settings.autoSummaryEnabled) {
                generateSessionSummary(sessionId)
            }
        }
    }

    fun updateSessionDetails(sessionId: Long, label: String, minutes: Int?) {
        viewModelScope.launch {
            repository.updateSessionDetails(sessionId, label, minutes)
            cloudCoordinator.syncSessionById(currentUserId, sessionId)
        }
    }

    fun deleteSession(sessionId: Long) {
        viewModelScope.launch {
            repository.deleteSession(sessionId)
            firestoreRepository.deleteFocusSession(currentUserId, sessionId)
            navigateBack()
        }
    }

    fun generateSessionSummary(sessionId: Long) {
        viewModelScope.launch {
            val state = uiState.value
            val session = state.sessions.find { it.id == sessionId } ?: return@launch
            val snap = SessionClock.computeSnapshot(session, state.nowMs)
            val tasks = state.sessionTasks.filter { it.sessionId == sessionId }
            val doneCount = tasks.count { it.completed }
            val subjNames = state.sessionChapters
                .filter { it.sessionId == sessionId }
                .mapNotNull { sc -> state.subjects.find { it.id == sc.subjectId }?.name }
                .distinct()
                .ifEmpty { listOf("General study") }

            val focusMins = (snap.focusElapsedMs / 60_000L).toInt()
            val breakMins = (snap.breakElapsedMs / 60_000L).toInt()
            val facts = """
                Session: ${session.label}
                Mode: ${session.mode.label}
                Subjects: ${subjNames.joinToString(", ")}
                Focus time: $focusMins minutes
                Break time: $breakMins minutes
                Tasks completed: $doneCount of ${tasks.size}
                Task list: ${tasks.joinToString("; ") { "${it.title} (${if (it.completed) "done" else "pending"})" }.ifBlank { "None" }}
            """.trimIndent()

            val prompt = """
                Write a concise, encouraging 3 to 4 sentence study session summary strictly grounded in the facts below.
                Only reference numbers, subjects, and tasks explicitly listed in the facts. Do not invent extra data.

                $facts
            """.trimIndent()

            _summaryGenId.value = sessionId
            _summaryError.value = null
            try {
                val res = aiService.generateSessionSummary(prompt, state.activeProvider)
                repository.saveSessionSummary(sessionId, res.summary, res.providerUsed)
                cloudCoordinator.syncSessionById(currentUserId, sessionId)
                if (res.warning != null) {
                    _summaryError.value = res.warning
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                Log.e(TAG, "Summary generation error", e)
                _summaryError.value = e.localizedMessage ?: "Failed to generate summary."
            } finally {
                _summaryGenId.value = null
            }
        }
    }

    // Presets
    fun savePreset(
        name: String,
        mode: FocusMode,
        durationMinutes: Int?,
        strictMode: Boolean,
        subjectPlans: List<SubjectPlan>,
        draftTasks: List<DraftStudyTask>
    ) {
        viewModelScope.launch {
            val id = repository.savePreset(name, mode, durationMinutes, strictMode, subjectPlans, draftTasks)
            cloudCoordinator.syncPresetById(currentUserId, id)
            _toast.value = "Preset '$name' saved."
        }
    }

    fun deletePreset(id: Long) {
        viewModelScope.launch {
            repository.deletePreset(id)
            cloudCoordinator.deletePresetCloud(currentUserId, id)
        }
    }

    // App Guard & Blocking
    fun testOpenTarget(packageName: String, label: String, isYoutubeShorts: Boolean = false) {
        val state = uiState.value
        val sessionActive = state.activeSession != null
        val onBreak = state.activeTime?.isOnBreak == true

        if (isYoutubeShorts) {
            val shortsBlocked = BlockPolicy.shouldBlockYoutubeShorts(
                mode = state.settings.blockYoutubeShorts,
                sessionActive = sessionActive,
                onBreak = onBreak
            )
            if (shortsBlocked || (state.settings.blockYoutubeApp && sessionActive && (!onBreak || state.settings.blockYoutubeAppDuringBreaks))) {
                ShieldStateBridge.triggerAlert(
                    ActiveShieldAlert(
                        packageName = BlockPolicy.YOUTUBE_PACKAGE,
                        appLabel = "YouTube Shorts",
                        reason = "YouTube Shorts is blocked while focusing. Regular YouTube stays available unless whole-app block is enabled.",
                        isYoutubeShorts = true,
                        isYoutubeApp = true
                    )
                )
            } else {
                val opened = platformBridge.openYoutube(shorts = true)
                _guardBanner.value = if (opened) {
                    "Opened YouTube Shorts (currently allowed)."
                } else {
                    "YouTube Shorts is currently allowed and open (preview mode)."
                }
            }
            return
        }

        val decision = BlockPolicy.evaluateApp(
            packageName = packageName,
            appLabel = label,
            sessionActive = sessionActive,
            onBreak = onBreak,
            settings = state.settings,
            blockedApps = state.blockedApps,
            allowedApps = state.allowedApps
        )
        if (decision.shouldBlock) {
            ShieldStateBridge.triggerAlert(
                ActiveShieldAlert(
                    packageName = packageName,
                    appLabel = label,
                    reason = decision.reason,
                    isYoutubeShorts = false,
                    isYoutubeApp = packageName == BlockPolicy.YOUTUBE_PACKAGE
                )
            )
        } else {
            val opened = if (packageName == BlockPolicy.YOUTUBE_PACKAGE) {
                platformBridge.openYoutube(shorts = false)
            } else {
                platformBridge.launchPackage(packageName)
            }
            _guardBanner.value = if (opened) {
                "Launched $label (currently allowed)."
            } else {
                "$label is currently allowed and open."
            }
        }
    }

    fun unblockAppFromShield(packageName: String) {
        viewModelScope.launch {
            if (packageName == BlockPolicy.YOUTUBE_PACKAGE) {
                repository.updateSettings {
                    it.copy(blockYoutubeApp = false, blockYoutubeAppDuringBreaks = false)
                }
                cloudCoordinator.syncPreferencesAndBreakConfig(currentUserId)
            }
            val app = uiState.value.allCatalogApps.find { it.packageName == packageName }
            val label = app?.label ?: packageName
            val cat = app?.category ?: AppCategory.CUSTOM
            repository.toggleBlockedApp(packageName, label, cat, block = false)
            cloudCoordinator.syncShieldApp(currentUserId, packageName, label, cat, "BLOCKED", false, enabled = false)
            ShieldStateBridge.clearAlert()
            platformBridge.dismissShieldOverlay()
        }
    }

    fun toggleBlockedApp(packageName: String, label: String, category: AppCategory, block: Boolean) {
        viewModelScope.launch {
            repository.toggleBlockedApp(packageName, label, category, block)
            cloudCoordinator.syncShieldApp(currentUserId, packageName, label, category, "BLOCKED", false, enabled = block)
        }
    }

    fun setBlockedDuringBreak(packageName: String, blockedDuringBreak: Boolean) {
        viewModelScope.launch {
            repository.setBlockedDuringBreak(packageName, blockedDuringBreak)
            dao.getBlockedAppsOnce().find { it.packageName == packageName }?.let { app ->
                cloudCoordinator.syncShieldApp(currentUserId, app.packageName, app.label, app.category, "BLOCKED", blockedDuringBreak, enabled = true)
            }
        }
    }

    fun toggleAllowedApp(packageName: String, label: String, category: AppCategory, allow: Boolean) {
        viewModelScope.launch {
            repository.toggleAllowedApp(packageName, label, category, allow)
            cloudCoordinator.syncShieldApp(currentUserId, packageName, label, category, "ALLOWED", false, enabled = allow)
        }
    }

    fun addCustomApp(packageName: String, label: String, category: AppCategory, addToBlocked: Boolean) {
        viewModelScope.launch {
            repository.addCustomApp(packageName, label, category, addToBlocked)
            cloudCoordinator.syncShieldApp(
                currentUserId,
                packageName.trim(),
                label.trim().ifEmpty { packageName.trim() },
                category,
                if (addToBlocked) "BLOCKED" else "ALLOWED",
                false,
                enabled = true
            )
        }
    }

    fun saveBreakConfig(config: BreakConfigEntity) {
        viewModelScope.launch {
            repository.saveBreakConfig(config)
            cloudCoordinator.syncPreferencesAndBreakConfig(currentUserId)
        }
    }

    fun updateSettings(transform: (AppSettings) -> AppSettings) {
        viewModelScope.launch {
            repository.updateSettings(transform)
            cloudCoordinator.syncPreferencesAndBreakConfig(currentUserId)
        }
    }

    // AI Providers
    fun upsertProvider(profile: AiProviderProfile, activate: Boolean) {
        viewModelScope.launch {
            val existing = uiState.value.providers.toMutableList()
            val idx = existing.indexOfFirst { it.id == profile.id }
            if (idx >= 0) existing[idx] = profile else existing.add(profile)
            repository.saveProviders(existing)
            if (activate) {
                repository.updateSettings { it.copy(activeProviderId = profile.id) }
            }
        }
    }

    fun deleteProvider(id: String) {
        viewModelScope.launch {
            val remaining = uiState.value.providers.filterNot { it.id == id }
            repository.saveProviders(remaining)
            if (uiState.value.settings.activeProviderId == id) {
                repository.updateSettings { it.copy(activeProviderId = null) }
            }
        }
    }

    fun selectActiveProvider(id: String?) {
        viewModelScope.launch {
            repository.updateSettings { it.copy(activeProviderId = id) }
        }
    }

    fun testProvider(provider: AiProviderProfile?) {
        viewModelScope.launch {
            _providerTestStatus.value = "Testing connection..."
            try {
                val reply = aiService.testProviderConnection(provider)
                _providerTestStatus.value = "Success: $reply"
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                _providerTestStatus.value = "Error: ${e.localizedMessage ?: "Connection failed."}"
            }
        }
    }

    suspend fun fetchProviderModels(provider: AiProviderProfile): Result<List<String>> {
        return runCatching {
            aiService.fetchAvailableModels(provider)
        }
    }

    // Backup & Cloud Restore
    suspend fun exportDatabaseJson(): String = repository.exportDatabaseJson()

    suspend fun exportSettingsJson(): String = repository.exportSettingsJson()

    fun importDatabaseJson(raw: String) {
        viewModelScope.launch {
            runCatching { repository.importDatabaseJson(raw) }
                .onSuccess {
                    cloudCoordinator.pushFullLocalSnapshot(currentUserId)
                    platformBridge.refreshWidgets()
                    _toast.value = "Database backup restored & synced."
                }
                .onFailure { _toast.value = "Restore failed: ${it.localizedMessage}" }
        }
    }

    fun importSettingsJson(raw: String) {
        viewModelScope.launch {
            runCatching { repository.importSettingsJson(raw) }
                .onSuccess {
                    cloudCoordinator.syncPreferencesAndBreakConfig(currentUserId)
                    _toast.value = "Settings imported & synced."
                }
                .onFailure { _toast.value = "Import failed: ${it.localizedMessage}" }
        }
    }

    fun clearAllStudyData() {
        viewModelScope.launch {
            val taskIds = dao.getStudyTasksOnce().map { it.id }
            val sessionIds = dao.getSessionsOnce().map { it.id }
            val eventIds = dao.getCalendarEventsOnce().map { it.id }
            val presetIds = dao.getPresetsOnce().map { it.id }
            repository.clearAllStudyData()
            taskIds.forEach { firestoreRepository.deleteStudyTask(currentUserId, it) }
            sessionIds.forEach { firestoreRepository.deleteFocusSession(currentUserId, it) }
            eventIds.forEach { firestoreRepository.deleteCalendarEvent(currentUserId, it) }
            presetIds.forEach { firestoreRepository.deletePreset(currentUserId, it) }
            platformBridge.refreshWidgets()
            _toast.value = "Study data cleared. Default workspace restored."
        }
    }

    fun createNewDraftId(): String = UUID.randomUUID().toString()

    fun generateStudyPlan(planText: String) {
        viewModelScope.launch {
            _aiBusy.value = true
            try {
                val clean = planText.trim()
                if (clean.isEmpty()) return@launch
                val lower = clean.lowercase()
                val nowMs = System.currentTimeMillis()

                // Handle voice/text reschedule commands e.g. "move today's chemistry to tomorrow"
                if (listOf("move", "reschedule", "shift", "postpone").any { lower.contains(it) }) {
                    val subjectMatch = uiState.value.subjects.firstOrNull { lower.contains(it.name.lowercase()) }
                    val pendingEvents = uiState.value.calendarEvents.filter {
                        it.eventType == StudyCalendarEngine.EVENT_TYPE_STUDY && it.status != "COMPLETED"
                    }
                    val matching = if (subjectMatch != null) {
                        pendingEvents.filter {
                            it.subjectId == subjectMatch.id || it.title.contains(subjectMatch.name, ignoreCase = true)
                        }
                    } else {
                        pendingEvents.take(1)
                    }
                    if (matching.isNotEmpty()) {
                        val daysOffset = if (lower.contains("next week")) 7 else 1
                        matching.forEach { ev ->
                            val updated = StudyCalendarEngine.rescheduleEvent(ev, daysOffset)
                            repository.updateCalendarEvent(updated)
                            firestoreRepository.upsertCalendarEvent(currentUserId, updated)
                        }
                        platformBridge.refreshCalendarWidgets()
                        _toast.value = "Rescheduled ${matching.size} event(s) forward by $daysOffset day(s)."
                        return@launch
                    }
                }

                val scheduleIntent = StudyCalendarEngine.parseScheduleIntent(clean, nowMs)
                val existingEvents = uiState.value.calendarEvents.toMutableList()

                // Automatically strip School & PW protection on any user-declared off-days / holidays
                if (scheduleIntent.offDateKeys.isNotEmpty()) {
                    val protectedToDelete = existingEvents.filter { ev ->
                        (ev.eventType == StudyCalendarEngine.EVENT_TYPE_PW_CLASS ||
                            ev.eventType == StudyCalendarEngine.EVENT_TYPE_SCHOOL_CLASS) &&
                            StudyCalendarEngine.dateKey(ev.startDateTime) in scheduleIntent.offDateKeys
                    }
                    protectedToDelete.forEach { ev ->
                        repository.deleteCalendarEvent(ev.id)
                        firestoreRepository.deleteCalendarEvent(currentUserId, ev.id)
                        existingEvents.remove(ev)
                    }

                    val existingHolidayKeys = existingEvents
                        .filter { it.eventType == StudyCalendarEngine.EVENT_TYPE_HOLIDAY }
                        .map { StudyCalendarEngine.dateKey(it.startDateTime) }
                        .toSet()

                    val newHolidayMarkers = scheduleIntent.offDateKeys
                        .filter { it !in existingHolidayKeys }
                        .mapNotNull { key ->
                            val cal = java.util.Calendar.getInstance(java.util.TimeZone.getTimeZone("Asia/Kolkata"))
                            val parts = key.split("-")
                            if (parts.size == 3) {
                                cal.set(parts[0].toInt(), parts[1].toInt() - 1, parts[2].toInt(), 0, 0, 0)
                                cal.set(java.util.Calendar.MILLISECOND, 0)
                                val dStart = cal.timeInMillis
                                CalendarEventEntity(
                                    title = "Declared Off Day / Holiday",
                                    description = "School & PW protection removed from your plan",
                                    eventType = StudyCalendarEngine.EVENT_TYPE_HOLIDAY,
                                    startDateTime = dStart,
                                    endDateTime = dStart + 86399000L,
                                    durationMinutes = 24 * 60,
                                    isRecurring = false,
                                    priority = 19
                                )
                            } else null
                        }
                    if (newHolidayMarkers.isNotEmpty()) {
                        newHolidayMarkers.forEach { marker ->
                            val id = dao.insertCalendarEvent(marker)
                            val saved = marker.copy(id = id)
                            existingEvents.add(saved)
                            firestoreRepository.upsertCalendarEvent(currentUserId, saved)
                        }
                    }
                }

                if (scheduleIntent.isOffDayOnlyCommand) {
                    platformBridge.refreshCalendarWidgets()
                    _toast.value = "Removed School & PW protection for ${scheduleIntent.offDateKeys.size} holiday/off day(s)."
                    return@launch
                }

                val subject = uiState.value.subjects.firstOrNull { lower.contains(it.name.lowercase()) }
                val days = when {
                    scheduleIntent.explicitDayCount != null -> scheduleIntent.explicitDayCount
                    scheduleIntent.specificStartDateMs != null -> 1
                    else -> 7
                }

                val countUnitMatch = Regex("""(\d+)\s*(pyqs?|questions?|qs?|problems?|chapters?|pages?|mcqs?)\b""").find(lower)
                val parsedCount = countUnitMatch?.groupValues?.get(1)?.toIntOrNull()
                val unit = countUnitMatch?.groupValues?.get(2) ?: "questions"
                val isPerDay = lower.contains("daily") || lower.contains("per day") || lower.contains("every day")

                val totalTarget = when {
                    parsedCount != null && isPerDay -> parsedCount * days
                    parsedCount != null -> parsedCount
                    else -> 20 * days
                }.coerceAtLeast(1)
                val dailyTarget = (totalTarget / days).coerceAtLeast(1)

                val dailyMinutes = if (StudyPlanParser.hasExplicitDuration(clean)) {
                    StudyPlanParser.estimateMinutes(clean).coerceIn(15, 360)
                } else {
                    60
                }
                val estTotalMinutes = dailyMinutes * days

                val goalTitle = clean
                    .replace(Regex("""\s+"""), " ")
                    .take(36)

                val startMs = scheduleIntent.specificStartDateMs ?: StudyCalendarEngine.startOfDayMillis(nowMs)
                val goal = StudyGoalEntity(
                    title = goalTitle,
                    subjectId = subject?.id,
                    totalTarget = totalTarget,
                    completedTarget = 0,
                    unit = unit,
                    startDate = startMs,
                    endDate = startMs + days * 86400000L,
                    dailyTarget = dailyTarget,
                    estimatedTotalMinutes = estTotalMinutes,
                    status = "ACTIVE"
                )
                val goalId = repository.insertStudyGoal(goal)
                val goalWithId = goal.copy(id = goalId)
                firestoreRepository.upsertStudyGoal(currentUserId, goalWithId)

                val generatedEvents = StudyCalendarEngine.distributeGoal(
                    goal = goalWithId,
                    recurringClasses = emptyList(),
                    existingEvents = existingEvents,
                    declaredOffDateKeys = scheduleIntent.offDateKeys
                )
                generatedEvents.forEach { ev ->
                    val insertedId = dao.insertCalendarEvent(ev)
                    firestoreRepository.upsertCalendarEvent(currentUserId, ev.copy(id = insertedId))
                }
                platformBridge.refreshCalendarWidgets()
                val studyCount = generatedEvents.count { it.eventType == StudyCalendarEngine.EVENT_TYPE_STUDY }
                val offNote = if (scheduleIntent.offDateKeys.isNotEmpty()) {
                    " (${scheduleIntent.offDateKeys.size} holiday protection(s) cleared)"
                } else ""
                _toast.value = "Scheduled $studyCount study block(s) across $days day(s)$offNote."
            } catch (e: Exception) {
                _toast.value = "Failed to generate plan: ${e.localizedMessage}"
            } finally {
                _aiBusy.value = false
            }
        }
    }

    fun toggleCalendarDayOff(dateMs: Long) {
        viewModelScope.launch {
            val dayStart = StudyCalendarEngine.startOfDayMillis(dateMs)
            val dayEnd = dayStart + 86400000L
            val existingHoliday = uiState.value.calendarEvents.firstOrNull {
                it.eventType == StudyCalendarEngine.EVENT_TYPE_HOLIDAY && it.startDateTime in dayStart until dayEnd
            }
            if (existingHoliday != null) {
                repository.deleteCalendarEvent(existingHoliday.id)
                firestoreRepository.deleteCalendarEvent(currentUserId, existingHoliday.id)
                _toast.value = "Restored normal School & PW schedule for this date."
            } else {
                uiState.value.calendarEvents
                    .filter {
                        (it.eventType == StudyCalendarEngine.EVENT_TYPE_PW_CLASS ||
                            it.eventType == StudyCalendarEngine.EVENT_TYPE_SCHOOL_CLASS) &&
                            it.startDateTime in dayStart until dayEnd
                    }
                    .forEach {
                        repository.deleteCalendarEvent(it.id)
                        firestoreRepository.deleteCalendarEvent(currentUserId, it.id)
                    }

                val holiday = CalendarEventEntity(
                    title = "Declared Off Day / Holiday",
                    description = "School & PW protection turned off manually",
                    eventType = StudyCalendarEngine.EVENT_TYPE_HOLIDAY,
                    startDateTime = dayStart,
                    endDateTime = dayEnd - 1L,
                    durationMinutes = 24 * 60,
                    isRecurring = false,
                    priority = 19
                )
                val insertedId = dao.insertCalendarEvent(holiday)
                firestoreRepository.upsertCalendarEvent(currentUserId, holiday.copy(id = insertedId))
                _toast.value = "Marked as Off Day — School & PW protection removed."
            }
            platformBridge.refreshCalendarWidgets()
        }
    }

    fun deleteCalendarEvent(id: Long) {
        viewModelScope.launch {
            if (id > 0L) {
                repository.deleteCalendarEvent(id)
                firestoreRepository.deleteCalendarEvent(currentUserId, id)
                platformBridge.refreshCalendarWidgets()
                _toast.value = "Calendar event deleted."
            }
        }
    }

    fun rescheduleCalendarEvent(event: CalendarEventEntity) {
        viewModelScope.launch {
            val updated = StudyCalendarEngine.rescheduleEvent(event, daysOffset = 1)
            repository.updateCalendarEvent(updated)
            firestoreRepository.upsertCalendarEvent(currentUserId, updated)
            platformBridge.refreshCalendarWidgets()
            _toast.value = "Event rescheduled to tomorrow."
        }
    }

    fun startStudyTaskEvent(event: CalendarEventEntity) {
        if (event.eventType == StudyCalendarEngine.EVENT_TYPE_PW_CLASS) {
            startPwLectureSession(event)
            return
        }
        viewModelScope.launch {
            startStudySession(
                label = event.title,
                mode = FocusMode.TIMED,
                plannedDurationMinutes = event.durationMinutes.coerceAtLeast(10),
                strictMode = uiState.value.settings.strictDefault,
                rawStudyPlan = event.description,
                subjectPlans = emptyList(),
                draftTasks = listOf(
                    DraftStudyTask(
                        id = "cal_${event.id}",
                        title = event.title,
                        estimatedMinutes = event.durationMinutes,
                        subjectId = event.subjectId,
                        origin = TaskOrigin.AI_TEXT
                    )
                ),
                selectedStudyTaskIds = emptyList(),
                launchMinimized = false
            )
        }
    }

    private fun startPwLectureSession(event: CalendarEventEntity) {
        viewModelScope.launch {
            val duration = event.durationMinutes.coerceIn(15, 240)
            val sessionId = repository.startSession(
                label = event.title,
                mode = FocusMode.TIMED,
                plannedDurationMinutes = duration,
                strictMode = true,
                rawStudyPlan = event.description,
                subjectPlans = emptyList(),
                draftTasks = listOf(
                    DraftStudyTask(
                        id = "pw_${event.id}",
                        title = event.title,
                        estimatedMinutes = duration,
                        origin = TaskOrigin.AI_TEXT
                    )
                ),
                selectedStudyTaskIds = emptyList(),
                widgetId = null
            )
            if (sessionId > 0L) {
                cloudCoordinator.syncSessionById(currentUserId, sessionId)
                sendSessionStartToFocusClock(sessionId)
                _backStack.value = emptyList()
                _route.value = FocusRoute.Tab(TopTab.FOCUS)
                platformBridge.refreshWidgets()

                // Use installed-app discovery rather than assuming a package name.
                val pwApp = uiState.value.allCatalogApps.firstOrNull {
                    it.label.contains("Physics Wallah", ignoreCase = true) ||
                        it.label.equals("PW", ignoreCase = true)
                }
                delay(350L)
                if (pwApp == null || !platformBridge.launchPackage(pwApp.packageName)) {
                    _toast.value = "Strict lecture focus started. Open the PW app manually if it did not launch."
                } else {
                    _toast.value = "Strict lecture focus started · " + pwApp.label + " opened."
                }
            }
        }
    }

    companion object {
        fun factory(
            application: Application,
            firestore: FirebaseFirestore,
            currentUserId: String,
            userEmail: String?,
            userDisplayName: String?
        ): ViewModelProvider.Factory = viewModelFactory {
            initializer {
                val db = FocusFlowDatabase.getInstance(application)
                val dao = db.dao()
                val settingsStore = SettingsDataStore(application)
                FocusFlowViewModel(
                    dao = dao,
                    repository = FocusFlowRepository(dao, settingsStore),
                    firestoreRepository = FirestoreSyncRepository(firestore),
                    focusClockRepository = FocusClockSyncRepository(firestore),
                    platformBridge = FocusFlowPlatformBridge(application),
                    currentUserId = currentUserId,
                    userEmail = userEmail,
                    userDisplayName = userDisplayName
                )
            }
        }
    }
}

private data class BaseDataSlice(
    val settings: AppSettings,
    val providers: List<AiProviderProfile>,
    val subjects: List<SubjectEntity>,
    val chapters: List<ChapterEntity>,
    val studyTasks: List<StudyTaskEntity>
)

private data class SessionDataSlice(
    val subtasks: List<SubtaskEntity>,
    val sessions: List<FocusSessionEntity>,
    val sessionChapters: List<SessionChapterEntity>,
    val sessionTasks: List<SessionTaskEntity>,
    val breakConfig: BreakConfigEntity
)

private data class AuxDataSlice(
    val presets: List<PresetEntity>,
    val presetChapters: List<PresetChapterEntity>,
    val presetTasks: List<PresetTaskEntity>,
    val blockedApps: List<BlockedAppEntity>,
    val allowedApps: List<AllowedAppEntity>
)

private data class MetaDataSlice(
    val customCatalog: List<CustomCatalogAppEntity>,
    val summaries: List<SessionSummaryEntity>,
    val widgets: List<DashboardWidgetEntity>,
    val calendarEvents: List<CalendarEventEntity>,
    val studyGoals: List<StudyGoalEntity>
)

private data class NavTransient(
    val route: FocusRoute,
    val backStack: List<FocusRoute>,
    val nowMs: Long,
    val quoteIndex: Int,
    val permissions: PermissionHealth
)

private data class BannerTransient(
    val alert: ActiveShieldAlert?,
    val guardBanner: String?,
    val snapGptBanner: String?,
    val toast: String?
)

private data class VoiceAiTransient(
    val listening: Boolean,
    val partial: String,
    val error: String?,
    val aiBusy: Boolean,
    val aiError: String?,
    val dailyTodoBusy: Boolean,
    val triggerTodayDictate: Boolean
)

private data class ExtraAiTransient(
    val aiNotice: String?,
    val summaryGenId: Long?,
    val summaryError: String?,
    val providerTestStatus: String?,
    val tasksSubTab: TasksSubTab
)

private data class CloudTransient(
    val state: CloudSyncUiState<CloudSyncSummary>,
    val busy: Boolean,
    val focusClockDeviceId: String,
    val focusClockMessage: String?
)

private data class AllTransient(
    val nav: NavTransient,
    val banner: BannerTransient,
    val voiceAi: VoiceAiTransient,
    val extraAi: ExtraAiTransient,
    val cloud: CloudTransient
)
