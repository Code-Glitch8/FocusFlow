package com.example.nativebridge

import android.Manifest
import android.content.pm.PackageManager
import android.os.Bundle
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.AutoAwesome
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Mic
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.Stop
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import com.example.ai.StudyAiService
import com.example.data.FocusFlowRepository
import com.example.data.local.FocusFlowDatabase
import com.example.data.local.SettingsDataStore
import com.example.domain.SessionClock
import com.example.domain.StudyPlanParser
import com.example.model.DraftStudyTask
import com.example.model.FocusMode
import com.example.model.SubjectPlan
import com.example.model.TaskOrigin
import com.example.ui.theme.FocusFlowTheme
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

/**
 * Compact floating voice-capture popup launched directly from the home screen Mic Focus widget.
 * Captures spoken tasks & minutes, starts FocusTimerService + updates the circular progress widget,
 * and returns straight back to the launcher home screen without opening MainActivity.
 */
class QuickVoiceFocusActivity : ComponentActivity() {

    private lateinit var voiceManager: VoiceInputManager

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        voiceManager = VoiceInputManager(applicationContext)

        val initialPlan = if (intent?.data?.scheme == "focusflow" && intent.data?.host == "start") {
            intent.data?.getQueryParameter("plan").orEmpty().take(2_000)
        } else ""
        val forceStrict = intent?.data?.scheme == "focusflow" && intent.data?.host == "start"
        val autoListen = initialPlan.isBlank() && (intent?.getBooleanExtra(EXTRA_AUTO_LISTEN, true) ?: true)

        setContent {
            FocusFlowTheme {
                QuickVoiceFocusPopup(
                    voiceManager = voiceManager,
                    autoListenOnLaunch = autoListen,
                    initialPlan = initialPlan,
                    forceStrict = forceStrict,
                    onSessionStartedAndClose = {
                        finish()
                    },
                    onDismiss = {
                        voiceManager.stopListening()
                        finish()
                    }
                )
            }
        }
    }

    override fun onDestroy() {
        if (::voiceManager.isInitialized) {
            voiceManager.destroy()
        }
        super.onDestroy()
    }

    companion object {
        const val EXTRA_AUTO_LISTEN = "extra_auto_listen"
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun QuickVoiceFocusPopup(
    voiceManager: VoiceInputManager,
    autoListenOnLaunch: Boolean,
    initialPlan: String,
    forceStrict: Boolean = false,
    onSessionStartedAndClose: () -> Unit,
    onDismiss: () -> Unit
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()

    var listening by remember { mutableStateOf(false) }
    var transcript by remember { mutableStateOf(initialPlan) }
    var partialText by remember { mutableStateOf("") }
    var errorMsg by remember { mutableStateOf<String?>(null) }

    var parsedTasks by remember { mutableStateOf<List<DraftStudyTask>>(emptyList()) }
    var selectedMinutes by remember { mutableIntStateOf(25) }
    var explicitDurationDetected by remember { mutableStateOf(false) }
    var needsDurationConfirm by remember { mutableStateOf(false) }
    var autoStarting by remember { mutableStateOf(false) }
    var aiRefining by remember { mutableStateOf(false) }
    var isSaving by remember { mutableStateOf(false) }

    suspend fun launchFocusFromVoice(
        rawPlan: String,
        tasks: List<DraftStudyTask>,
        durationMinutes: Int
    ) {
        if (isSaving) return
        isSaving = true
        val dao = FocusFlowDatabase.getInstance(context).dao()
        val store = SettingsDataStore(context)
        val repo = FocusFlowRepository(dao, store)
        repo.ensureSeeded()

        val settings = store.getSettingsOnce()
        val subjects = dao.getSubjectsOnce()

        val effectiveTasks = if (tasks.isNotEmpty()) {
            tasks
        } else {
            val cleanLabel = rawPlan.trim().ifEmpty { "Voice Focus" }.take(60)
            listOf(
                DraftStudyTask(
                    id = "voice_${System.currentTimeMillis()}",
                    title = cleanLabel,
                    estimatedMinutes = durationMinutes,
                    origin = TaskOrigin.AI_VOICE
                )
            )
        }

        val label = when {
            effectiveTasks.size == 1 -> effectiveTasks.first().title
            effectiveTasks.isNotEmpty() -> "${effectiveTasks.first().title} (+${effectiveTasks.size - 1})"
            else -> "Voice Focus"
        }

        val subjectPlans = effectiveTasks.mapNotNull { it.subjectId }.distinct().mapNotNull { sid ->
            val name = subjects.find { it.id == sid }?.name ?: return@mapNotNull null
            val cIds = effectiveTasks.filter { it.subjectId == sid }.mapNotNull { it.chapterId }.distinct()
            SubjectPlan(sid, name, cIds, rawPlan)
        }

        val sessionId = repo.startSession(
            label = label,
            mode = FocusMode.TIMED,
            plannedDurationMinutes = durationMinutes,
            strictMode = settings.strictDefault || forceStrict,
            rawStudyPlan = rawPlan,
            subjectPlans = subjectPlans,
            draftTasks = effectiveTasks,
            selectedStudyTaskIds = emptyList(),
            widgetId = null
        )
        val session = dao.getSessionById(sessionId)
        if (session != null) {
            val snap = SessionClock.computeSnapshot(session, System.currentTimeMillis())
            val sub = snap.remainingMs?.let { "${SessionClock.formatClock(it)} remaining" } ?: "$durationMinutes min"
            FocusTimerService.sync(context, true, "Focusing · ${session.label}", sub)
            FloatingOverlayManager.sync(context)
            MicFocusWidgetProvider.refreshAllWidgets(context)
            FocusFlowWidgetProvider.refreshAllWidgets(context)
            Toast.makeText(context, "Started ${session.label} (${durationMinutes}m)", Toast.LENGTH_SHORT).show()
        }
        onSessionStartedAndClose()
    }

    fun analyzeTranscript(text: String, triggerAutoStart: Boolean) {
        val clean = text.trim()
        if (clean.isEmpty()) return
        scope.launch {
            val dao = FocusFlowDatabase.getInstance(context).dao()
            val subjects = dao.getSubjectsOnce()
            val chapters = dao.getChaptersOnce()
            val tasks = StudyPlanParser.parseLocal(
                rawPlan = clean,
                subjectPlans = emptyList(),
                subjects = subjects,
                chapters = chapters,
                origin = TaskOrigin.AI_VOICE
            )
            parsedTasks = tasks
            val hasExplicit = StudyPlanParser.hasExplicitDuration(clean)
            explicitDurationDetected = hasExplicit

            val explicitSum = tasks.sumOf { it.estimatedMinutes }.coerceIn(5, 360)
            val fullEstimate = StudyPlanParser.estimateMinutes(clean).coerceIn(5, 360)
            selectedMinutes = if (hasExplicit) {
                if (tasks.size > 1) explicitSum else fullEstimate
            } else {
                explicitSum.coerceAtLeast(15)
            }

            if (hasExplicit && triggerAutoStart) {
                needsDurationConfirm = false
                autoStarting = true
            } else {
                autoStarting = false
                needsDurationConfirm = true
            }
        }
    }

    LaunchedEffect(initialPlan) {
        if (initialPlan.isNotBlank()) analyzeTranscript(initialPlan, triggerAutoStart = false)
    }

    fun beginListening() {
        scope.launch {
            val store = SettingsDataStore(context)
            val offline = store.getSettingsOnce().voiceOfflineOnly
            errorMsg = null
            partialText = ""
            autoStarting = false
            needsDurationConfirm = false
            listening = true
            voiceManager.startListening(
                preferOffline = offline,
                onPartial = { p -> partialText = p },
                onFinal = { finalText ->
                    listening = false
                    partialText = ""
                    transcript = finalText
                    analyzeTranscript(finalText, triggerAutoStart = true)
                },
                onFailure = { err ->
                    listening = false
                    errorMsg = err
                }
            )
        }
    }

    val permLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestPermission()
    ) { granted ->
        if (granted) {
            beginListening()
        } else {
            errorMsg = "Microphone permission needed for voice focus."
        }
    }

    LaunchedEffect(autoListenOnLaunch) {
        if (autoListenOnLaunch) {
            val granted = ContextCompat.checkSelfPermission(
                context,
                Manifest.permission.RECORD_AUDIO
            ) == PackageManager.PERMISSION_GRANTED
            if (granted) {
                beginListening()
            } else {
                permLauncher.launch(Manifest.permission.RECORD_AUDIO)
            }
        }
    }

    // Brief 1.1s auto-start grace window when user spoke explicit minutes so they see what was detected or tap Change
    LaunchedEffect(autoStarting, selectedMinutes, transcript) {
        if (autoStarting && transcript.isNotBlank()) {
            delay(1100L)
            if (autoStarting) {
                launchFocusFromVoice(transcript, parsedTasks, selectedMinutes)
            }
        }
    }

    DisposableEffect(Unit) {
        onDispose { voiceManager.stopListening() }
    }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .clickable(
                interactionSource = remember { MutableInteractionSource() },
                indication = null,
                onClick = onDismiss
            ),
        contentAlignment = Alignment.Center
    ) {
        Surface(
            modifier = Modifier
                .fillMaxWidth()
                .widthIn(max = 440.dp)
                .padding(horizontal = 20.dp)
                .clickable(
                    interactionSource = remember { MutableInteractionSource() },
                    indication = null,
                    onClick = {}
                ),
            shape = RoundedCornerShape(24.dp),
            color = MaterialTheme.colorScheme.surface,
            border = BorderStroke(1.dp, MaterialTheme.colorScheme.primary.copy(alpha = 0.45f)),
            tonalElevation = 8.dp
        ) {
            Column(
                modifier = Modifier.padding(20.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Box(
                        modifier = Modifier
                            .size(40.dp)
                            .clip(CircleShape)
                            .background(
                                if (listening) MaterialTheme.colorScheme.errorContainer
                                else MaterialTheme.colorScheme.primaryContainer
                            )
                            .clickable {
                                if (listening) {
                                    voiceManager.stopListening()
                                    listening = false
                                } else {
                                    val granted = ContextCompat.checkSelfPermission(
                                        context,
                                        Manifest.permission.RECORD_AUDIO
                                    ) == PackageManager.PERMISSION_GRANTED
                                    if (granted) beginListening() else permLauncher.launch(Manifest.permission.RECORD_AUDIO)
                                }
                            },
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = if (listening) Icons.Filled.Stop else Icons.Filled.Mic,
                            contentDescription = if (listening) "Stop listening" else "Start listening",
                            tint = if (listening) MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.primary
                        )
                    }
                    Spacer(Modifier.width(12.dp))
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = if (listening) "Listening..." else "Voice Focus Start",
                            style = MaterialTheme.typography.titleMedium,
                            fontWeight = FontWeight.Bold
                        )
                        Text(
                            text = "Say your tasks & duration (e.g. \"Solve Physics PYQs for 30 mins\")",
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                            maxLines = 2,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                    IconButton(onClick = onDismiss) {
                        Icon(Icons.Filled.Close, contentDescription = "Close")
                    }
                }

                if (listening && partialText.isNotBlank()) {
                    Surface(
                        shape = RoundedCornerShape(12.dp),
                        color = MaterialTheme.colorScheme.primaryContainer.copy(alpha = 0.35f)
                    ) {
                        Text(
                            text = "\"$partialText\"",
                            style = MaterialTheme.typography.bodyMedium,
                            modifier = Modifier.fillMaxWidth().padding(12.dp)
                        )
                    }
                }

                if (errorMsg != null) {
                    Text(
                        text = errorMsg ?: "",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.error
                    )
                }

                OutlinedTextField(
                    value = transcript,
                    onValueChange = {
                        transcript = it
                        autoStarting = false
                        if (it.isNotBlank()) {
                            analyzeTranscript(it, triggerAutoStart = false)
                        }
                    },
                    label = { Text("Spoken or typed study plan") },
                    placeholder = { Text("e.g. Revise kinematics and solve 20 PYQs 30m") },
                    minLines = 2,
                    maxLines = 3,
                    modifier = Modifier.fillMaxWidth().testTag("quick_voice_input")
                )

                if (parsedTasks.isNotEmpty()) {
                    Surface(
                        shape = RoundedCornerShape(12.dp),
                        color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.55f)
                    ) {
                        Column(
                            modifier = Modifier.fillMaxWidth().padding(12.dp),
                            verticalArrangement = Arrangement.spacedBy(4.dp)
                        ) {
                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.SpaceBetween
                            ) {
                                Text(
                                    text = "Tasks (${parsedTasks.size}) · Timer: ${selectedMinutes}m",
                                    style = MaterialTheme.typography.labelMedium,
                                    fontWeight = FontWeight.Bold,
                                    color = MaterialTheme.colorScheme.primary
                                )
                                TextButton(
                                    onClick = {
                                        if (aiRefining || transcript.isBlank()) return@TextButton
                                        autoStarting = false
                                        aiRefining = true
                                        errorMsg = null
                                        scope.launch {
                                            try {
                                                val dao = FocusFlowDatabase.getInstance(context).dao()
                                                val store = SettingsDataStore(context)
                                                val settings = store.getSettingsOnce()
                                                val providers = store.getProvidersOnce()
                                                val activeProvider = providers.find { it.id == settings.activeProviderId }
                                                val res = StudyAiService().extractTasks(
                                                    studentPlan = transcript,
                                                    subjectPlans = emptyList(),
                                                    subjects = dao.getSubjectsOnce(),
                                                    chapters = dao.getChaptersOnce(),
                                                    activeProvider = activeProvider,
                                                    origin = TaskOrigin.AI_VOICE
                                                )
                                                if (res.tasks.isNotEmpty()) {
                                                    parsedTasks = res.tasks
                                                    if (!explicitDurationDetected) {
                                                        selectedMinutes = res.tasks.sumOf { it.estimatedMinutes }.coerceIn(10, 360)
                                                    }
                                                }
                                            } catch (e: Exception) {
                                                errorMsg = e.localizedMessage ?: "AI extraction failed."
                                            } finally {
                                                aiRefining = false
                                            }
                                        }
                                    },
                                    enabled = !aiRefining && transcript.isNotBlank(),
                                    contentPadding = PaddingValues(horizontal = 8.dp, vertical = 0.dp),
                                    modifier = Modifier.height(30.dp)
                                ) {
                                    if (aiRefining) {
                                        CircularProgressIndicator(modifier = Modifier.size(12.dp), strokeWidth = 2.dp)
                                    } else {
                                        Icon(Icons.Filled.AutoAwesome, contentDescription = null, modifier = Modifier.size(14.dp))
                                    }
                                    Spacer(Modifier.width(4.dp))
                                    Text(
                                        text = if (aiRefining) "AI..." else "AI split",
                                        style = MaterialTheme.typography.labelSmall,
                                        maxLines = 1,
                                        softWrap = false
                                    )
                                }
                            }
                            parsedTasks.take(4).forEach { t ->
                                Text(
                                    text = "• ${t.title} (~${t.estimatedMinutes}m)",
                                    style = MaterialTheme.typography.bodySmall,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                        }
                    }
                }

                if (autoStarting) {
                    Surface(
                        shape = RoundedCornerShape(12.dp),
                        color = MaterialTheme.colorScheme.secondaryContainer.copy(alpha = 0.6f)
                    ) {
                        Row(
                            modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 10.dp),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.SpaceBetween
                        ) {
                            Text(
                                text = "Auto-starting ${selectedMinutes}m timer...",
                                style = MaterialTheme.typography.labelMedium,
                                fontWeight = FontWeight.Bold,
                                color = MaterialTheme.colorScheme.onSecondaryContainer
                            )
                            OutlinedButton(
                                onClick = {
                                    autoStarting = false
                                    needsDurationConfirm = true
                                },
                                contentPadding = PaddingValues(horizontal = 10.dp, vertical = 0.dp),
                                modifier = Modifier.height(34.dp)
                            ) {
                                Text("Adjust", style = MaterialTheme.typography.labelSmall)
                            }
                        }
                    }
                }

                // Duration picker chips so user can tweak or confirm if omitted
                if (needsDurationConfirm || !explicitDurationDetected || transcript.isNotBlank()) {
                    Text(
                        text = if (explicitDurationDetected) "Timer (detected)" else "How many minutes do you want to focus?",
                        style = MaterialTheme.typography.labelSmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    FlowRow(
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        listOf(15, 25, 30, 45, 60).forEach { mins ->
                            FilterChip(
                                selected = selectedMinutes == mins,
                                onClick = {
                                    autoStarting = false
                                    selectedMinutes = mins
                                },
                                label = { Text("${mins}m", maxLines = 1, softWrap = false) }
                            )
                        }
                    }
                }

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    OutlinedButton(
                        onClick = {
                            if (listening) {
                                voiceManager.stopListening()
                                listening = false
                            } else {
                                val granted = ContextCompat.checkSelfPermission(
                                    context,
                                    Manifest.permission.RECORD_AUDIO
                                ) == PackageManager.PERMISSION_GRANTED
                                if (granted) beginListening() else permLauncher.launch(Manifest.permission.RECORD_AUDIO)
                            }
                        },
                        modifier = Modifier.weight(1f).height(48.dp)
                    ) {
                        Icon(
                            imageVector = if (listening) Icons.Filled.Stop else Icons.Filled.Mic,
                            contentDescription = null,
                            modifier = Modifier.size(18.dp)
                        )
                        Spacer(Modifier.width(6.dp))
                        Text(if (listening) "Stop" else "Mic", maxLines = 1, softWrap = false)
                    }
                    Button(
                        onClick = {
                            autoStarting = false
                            scope.launch {
                                launchFocusFromVoice(transcript, parsedTasks, selectedMinutes)
                            }
                        },
                        enabled = transcript.isNotBlank() && !isSaving,
                        modifier = Modifier.weight(1.4f).height(48.dp).testTag("quick_voice_start_btn")
                    ) {
                        Icon(Icons.Filled.PlayArrow, contentDescription = null, modifier = Modifier.size(18.dp))
                        Spacer(Modifier.width(6.dp))
                        Text("Start ${selectedMinutes}m", maxLines = 1, softWrap = false)
                    }
                }
            }
        }
    }
}
