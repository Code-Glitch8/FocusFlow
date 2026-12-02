package com.example.ui.screens

import android.Manifest
import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.os.Build
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.ArrowDownward
import androidx.compose.material.icons.filled.ArrowUpward
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material.icons.filled.Mic
import androidx.compose.material.icons.filled.PushPin
import androidx.compose.material.icons.filled.RestartAlt
import androidx.compose.material.icons.filled.Stop
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBar
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.example.data.local.DashboardWidgetEntity
import com.example.data.local.SubjectEntity
import com.example.domain.StudyPlanParser
import com.example.model.FocusMode
import com.example.model.WidgetAccent
import com.example.model.WidgetAction
import com.example.model.WidgetIcon
import com.example.model.WidgetPresetTask
import com.example.model.WidgetSize
import com.example.model.WidgetType
import com.example.nativebridge.FocusFlowWidgetProvider
import com.example.nativebridge.MicFocusWidgetProvider
import com.example.nativebridge.StudyCalendarWidgetProvider
import com.example.ui.FocusFlowUiState
import com.example.ui.components.FocusFlowCard
import com.example.ui.components.widgetIconToVector
import com.example.ui.theme.toColor

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun WidgetsScreen(
    state: FocusFlowUiState,
    onBack: () -> Unit,
    onSaveWidgetWithTasks: (DashboardWidgetEntity, List<WidgetPresetTask>) -> Unit,
    onDeleteWidget: (Long) -> Unit,
    onMoveWidget: (Long, Int) -> Unit,
    onResetDefaults: () -> Unit,
    onShowToast: (String) -> Unit,
    onStartVoice: ((String) -> Unit) -> Unit,
    onStopVoice: () -> Unit
) {
    BackHandler(onBack = onBack)
    var editingWidget by remember { mutableStateOf<DashboardWidgetEntity?>(null) }
    val context = LocalContext.current

    Scaffold(
        topBar = {
            TopAppBar(
                title = { Text("Widgets & shortcuts") },
                navigationIcon = {
                    IconButton(onClick = onBack, modifier = Modifier.testTag("widgets_back_button")) {
                        Icon(Icons.AutoMirrored.Filled.ArrowBack, contentDescription = "Back")
                    }
                },
                actions = {
                    IconButton(
                        onClick = onResetDefaults,
                        modifier = Modifier.testTag("widgets_reset_button")
                    ) {
                        Icon(Icons.Filled.RestartAlt, contentDescription = "Reset default widgets")
                    }
                    IconButton(
                        onClick = {
                            editingWidget = DashboardWidgetEntity(
                                title = "Focus 30",
                                type = WidgetType.TIMER,
                                action = WidgetAction.START_SESSION,
                                icon = WidgetIcon.TIMER,
                                accent = WidgetAccent.INDIGO,
                                size = WidgetSize.SMALL,
                                mode = FocusMode.TIMED,
                                durationMinutes = 30,
                                strictMode = state.settings.strictDefault
                            )
                        },
                        modifier = Modifier.testTag("widgets_add_button")
                    ) {
                        Icon(Icons.Filled.Add, contentDescription = "Add widget")
                    }
                }
            )
        }
    ) { padding ->
        LazyColumn(
            modifier = Modifier
                .fillMaxSize()
                .padding(padding),
            contentPadding = PaddingValues(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            item {
                FocusFlowCard(
                    modifier = Modifier.fillMaxWidth(),
                    borderColor = MaterialTheme.colorScheme.primary.copy(alpha = 0.3f)
                ) {
                    Text(
                        text = "Pin standalone Android home screen widgets (Calendar, Mic Voice Start with circular progress, or Quick Timers) directly to your device home screen.",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    Spacer(Modifier.height(10.dp))
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        OutlinedButton(
                            onClick = {
                                pinHomeWidgetProvider(
                                    context = context,
                                    providerClass = StudyCalendarWidgetProvider::class.java,
                                    widgetId = 9001L,
                                    label = "Full Calendar",
                                    onFeedback = onShowToast
                                )
                            },
                            modifier = Modifier.weight(1f).testTag("pin_home_calendar_widget"),
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 6.dp)
                        ) {
                            Icon(Icons.Filled.PushPin, contentDescription = null, modifier = Modifier.size(15.dp))
                            Spacer(Modifier.width(4.dp))
                            Text("Pin Calendar", maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                        }
                        Button(
                            onClick = {
                                pinHomeWidgetProvider(
                                    context = context,
                                    providerClass = MicFocusWidgetProvider::class.java,
                                    widgetId = 9002L,
                                    label = "Mic Voice Start",
                                    onFeedback = onShowToast
                                )
                            },
                            modifier = Modifier.weight(1f).testTag("pin_home_mic_widget"),
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 6.dp)
                        ) {
                            Icon(Icons.Filled.Mic, contentDescription = null, modifier = Modifier.size(15.dp))
                            Spacer(Modifier.width(4.dp))
                            Text("Pin Mic Start", maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                        }
                    }
                }
            }

            itemsIndexed(state.widgets, key = { _, w -> w.id }) { index, widget ->
                val accentColor = widget.accent.toColor()
                val presetTasks = state.settings.widgetPresetTasks[widget.id].orEmpty()
                val canStart = widget.type != WidgetType.PROGRESS && widget.type != WidgetType.QUOTE && widget.type != WidgetType.CALENDAR
                val canPin = widget.type != WidgetType.PROGRESS && widget.type != WidgetType.QUOTE
                val subtitle = buildString {
                    append("${widget.type.label} · ${widget.size.label}")
                    if (canStart) {
                        val dur = if (widget.mode == FocusMode.OPEN_ENDED) "Open" else "${widget.durationMinutes ?: 25}m"
                        append(" · $dur")
                        if (presetTasks.isNotEmpty()) {
                            append(" · ${presetTasks.size} task(s)")
                        }
                    }
                }

                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Box(
                            modifier = Modifier
                                .size(42.dp)
                                .clip(RoundedCornerShape(12.dp))
                                .background(accentColor.copy(alpha = 0.16f)),
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                imageVector = widgetIconToVector(widget.icon),
                                contentDescription = widget.title,
                                tint = accentColor,
                                modifier = Modifier.size(20.dp)
                            )
                        }
                        Spacer(Modifier.width(12.dp))
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = widget.title,
                                style = MaterialTheme.typography.titleMedium,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            Text(
                                text = subtitle,
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                        Row(horizontalArrangement = Arrangement.spacedBy(0.dp), verticalAlignment = Alignment.CenterVertically) {
                            if (canPin) {
                                IconButton(
                                    onClick = {
                                        when (widget.type) {
                                            WidgetType.CALENDAR -> pinHomeWidgetProvider(
                                                context = context,
                                                providerClass = StudyCalendarWidgetProvider::class.java,
                                                widgetId = widget.id,
                                                label = widget.title,
                                                onFeedback = onShowToast
                                            )
                                            WidgetType.SMART_PLAN -> pinHomeWidgetProvider(
                                                context = context,
                                                providerClass = MicFocusWidgetProvider::class.java,
                                                widgetId = widget.id,
                                                label = widget.title,
                                                onFeedback = onShowToast
                                            )
                                            else -> pinWidgetToHomeScreen(context, widget.id, onShowToast)
                                        }
                                    },
                                    modifier = Modifier.testTag("widget_pin_${widget.id}").size(36.dp)
                                ) {
                                    Icon(
                                        imageVector = Icons.Filled.PushPin,
                                        contentDescription = "Pin",
                                        tint = MaterialTheme.colorScheme.primary,
                                        modifier = Modifier.size(18.dp)
                                    )
                                }
                            }
                            IconButton(
                                onClick = { onMoveWidget(widget.id, -1) },
                                enabled = index > 0,
                                modifier = Modifier.size(36.dp)
                            ) {
                                Icon(Icons.Filled.ArrowUpward, contentDescription = "Up", modifier = Modifier.size(18.dp))
                            }
                            IconButton(
                                onClick = { onMoveWidget(widget.id, 1) },
                                enabled = index < state.widgets.lastIndex,
                                modifier = Modifier.size(36.dp)
                            ) {
                                Icon(Icons.Filled.ArrowDownward, contentDescription = "Down", modifier = Modifier.size(18.dp))
                            }
                            IconButton(
                                onClick = { editingWidget = widget },
                                modifier = Modifier.testTag("widget_edit_${widget.id}").size(36.dp)
                            ) {
                                Icon(Icons.Filled.Edit, contentDescription = "Edit", modifier = Modifier.size(18.dp))
                            }
                            IconButton(
                                onClick = { onDeleteWidget(widget.id) },
                                modifier = Modifier.testTag("widget_delete_${widget.id}").size(36.dp)
                            ) {
                                Icon(Icons.Filled.Delete, contentDescription = "Delete", modifier = Modifier.size(18.dp))
                            }
                        }
                    }
                }
            }
        }
    }

    editingWidget?.let { current ->
        val existingTasks = if (current.id > 0L) {
            state.settings.widgetPresetTasks[current.id].orEmpty()
        } else {
            emptyList()
        }
        WidgetEditorDialog(
            initial = current,
            initialTasks = existingTasks,
            subjects = state.subjects,
            state = state,
            onStartVoice = onStartVoice,
            onStopVoice = onStopVoice,
            onDismiss = { editingWidget = null },
            onSave = { updated, tasks ->
                onSaveWidgetWithTasks(updated, tasks)
                editingWidget = null
            }
        )
    }
}

private fun pinWidgetToHomeScreen(
    context: Context,
    widgetId: Long,
    onFeedback: (String) -> Unit
) {
    pinHomeWidgetProvider(
        context = context,
        providerClass = FocusFlowWidgetProvider::class.java,
        widgetId = widgetId,
        label = "FocusFlow Timer",
        onFeedback = onFeedback
    )
}

private fun pinHomeWidgetProvider(
    context: Context,
    providerClass: Class<*>,
    widgetId: Long,
    label: String,
    onFeedback: (String) -> Unit
) {
    if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) {
        onFeedback("Long-press your device home screen and add the $label widget.")
        return
    }
    val mgr = AppWidgetManager.getInstance(context)
    if (!mgr.isRequestPinAppWidgetSupported) {
        onFeedback("Your launcher doesn't support quick pinning. Long-press your home screen to add $label.")
        return
    }
    val provider = ComponentName(context, providerClass)
    val callbackIntent = Intent(context, providerClass).apply {
        if (providerClass == FocusFlowWidgetProvider::class.java) {
            action = FocusFlowWidgetProvider.ACTION_WIDGET_PINNED
            putExtra(FocusFlowWidgetProvider.EXTRA_WIDGET_ID, widgetId)
        }
    }
    val flags = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
        PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_MUTABLE
    } else {
        PendingIntent.FLAG_UPDATE_CURRENT
    }
    val successCallback = PendingIntent.getBroadcast(
        context,
        widgetId.toInt(),
        callbackIntent,
        flags
    )
    val requested = runCatching {
        mgr.requestPinAppWidget(provider, null, successCallback)
    }.getOrDefault(false)
    if (requested) {
        onFeedback("$label pin prompt sent to your launcher.")
    } else {
        onFeedback("Long-press your home screen to place the $label widget.")
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun WidgetEditorDialog(
    initial: DashboardWidgetEntity,
    initialTasks: List<WidgetPresetTask>,
    subjects: List<SubjectEntity>,
    state: FocusFlowUiState,
    onStartVoice: ((String) -> Unit) -> Unit,
    onStopVoice: () -> Unit,
    onDismiss: () -> Unit,
    onSave: (DashboardWidgetEntity, List<WidgetPresetTask>) -> Unit
) {
    var title by remember { mutableStateOf(initial.title) }
    var type by remember { mutableStateOf(initial.type) }
    var icon by remember { mutableStateOf(initial.icon) }
    var accent by remember { mutableStateOf(initial.accent) }
    var size by remember { mutableStateOf(initial.size) }
    var mode by remember { mutableStateOf(initial.mode) }
    var durationText by remember { mutableStateOf((initial.durationMinutes ?: 30).toString()) }
    var strictMode by remember { mutableStateOf(initial.strictMode) }
    var subjectId by remember { mutableStateOf(initial.subjectId) }

    val presetTasks = remember {
        mutableStateListOf<WidgetPresetTask>().apply { addAll(initialTasks) }
    }
    var newTaskTitle by remember { mutableStateOf("") }
    var newTaskMins by remember { mutableStateOf("15") }
    var dictationPreview by remember { mutableStateOf<String?>(null) }

    val micLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestPermission()
    ) { granted ->
        if (granted) {
            onStartVoice { transcript ->
                dictationPreview = transcript
                val parsed = StudyPlanParser.parseLocal(transcript, emptyList(), subjects, emptyList())
                if (parsed.isNotEmpty()) {
                    title = parsed.first().title
                    durationText = parsed.first().estimatedMinutes.toString()
                    presetTasks.clear()
                    presetTasks.addAll(parsed.map { WidgetPresetTask(it.title, it.estimatedMinutes) })
                } else {
                    title = transcript.take(30)
                    val est = StudyPlanParser.estimateMinutes(transcript)
                    durationText = est.toString()
                }
            }
        }
    }

    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(if (initial.id > 0L) "Edit widget" else "New widget") },
        text = {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                // Voice Dictation Wedge Option for New/Edit Widget
                OutlinedButton(
                    onClick = {
                        if (state.voiceListening) {
                            onStopVoice()
                        } else {
                            micLauncher.launch(Manifest.permission.RECORD_AUDIO)
                        }
                    },
                    modifier = Modifier.fillMaxWidth().testTag("widget_mic_dictate")
                ) {
                    Icon(
                        imageVector = if (state.voiceListening) Icons.Filled.Stop else Icons.Filled.Mic,
                        contentDescription = null,
                        tint = if (state.voiceListening) MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.primary
                    )
                    Spacer(Modifier.width(8.dp))
                    Text(if (state.voiceListening) "Listening... tap to stop" else "Dictate widget with voice (mic)")
                }

                if (state.voiceListening && state.voicePartial.isNotBlank()) {
                    Surface(
                        shape = RoundedCornerShape(10.dp),
                        color = MaterialTheme.colorScheme.primaryContainer.copy(alpha = 0.4f)
                    ) {
                        Text(
                            text = state.voicePartial,
                            style = MaterialTheme.typography.bodySmall,
                            modifier = Modifier.fillMaxWidth().padding(10.dp)
                        )
                    }
                }

                if (!dictationPreview.isNullOrBlank() || state.voicePartial.isNotBlank()) {
                    val previewText = dictationPreview ?: state.voicePartial
                    Surface(
                        shape = RoundedCornerShape(12.dp),
                        color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.7f),
                        border = BorderStroke(1.dp, MaterialTheme.colorScheme.primary.copy(alpha = 0.5f))
                    ) {
                        Column(
                            modifier = Modifier.fillMaxWidth().padding(12.dp),
                            verticalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            Text(
                                text = "AI Dictation Wedge Preview",
                                style = MaterialTheme.typography.labelSmall,
                                color = MaterialTheme.colorScheme.primary
                            )
                            Text(
                                text = "\"$previewText\"",
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                            Text(
                                text = "Configured: $title · ${durationText} min",
                                style = MaterialTheme.typography.bodyMedium,
                                fontWeight = FontWeight.Bold
                            )
                            Button(
                                onClick = {
                                    val action = WidgetAction.START_SESSION
                                    val mins = durationText.toIntOrNull()?.coerceIn(5, 360) ?: 30
                                    onSave(
                                        initial.copy(
                                            title = title.trim().ifEmpty { "Focus" },
                                            type = type,
                                            action = action,
                                            icon = icon,
                                            accent = accent,
                                            size = size,
                                            mode = mode,
                                            durationMinutes = mins,
                                            strictMode = strictMode
                                        ),
                                        presetTasks
                                    )
                                },
                                modifier = Modifier.fillMaxWidth().height(42.dp)
                            ) {
                                Text("Confirm & Create Widget")
                            }
                        }
                    }
                }

                OutlinedTextField(
                    value = title,
                    onValueChange = { title = it },
                    label = { Text("Title") },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth()
                )

                Text("Type", style = MaterialTheme.typography.labelMedium)
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    WidgetType.entries.forEach { t ->
                        FilterChip(
                            selected = type == t,
                            onClick = {
                                type = t
                                if (t == WidgetType.OPEN_ENDED) mode = FocusMode.OPEN_ENDED
                                else if (t == WidgetType.TIMER) mode = FocusMode.TIMED
                                if (t == WidgetType.PROGRESS || t == WidgetType.CALENDAR) size = WidgetSize.LARGE
                                if (t == WidgetType.CALENDAR) icon = WidgetIcon.CALENDAR
                            },
                            label = { Text(t.label) }
                        )
                    }
                }

                if (type == WidgetType.SUBJECT) {
                    Text("Subject", style = MaterialTheme.typography.labelMedium)
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        subjects.forEach { subj ->
                            FilterChip(
                                selected = subjectId == subj.id,
                                onClick = { subjectId = subj.id },
                                label = { Text(subj.name) }
                            )
                        }
                    }
                }

                if (type != WidgetType.PROGRESS && type != WidgetType.QUOTE && type != WidgetType.CALENDAR) {
                    Text("Session mode", style = MaterialTheme.typography.labelMedium)
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        FocusMode.entries.forEach { m ->
                            FilterChip(
                                selected = mode == m,
                                onClick = { mode = m },
                                label = { Text(m.label) }
                            )
                        }
                    }
                    if (mode == FocusMode.TIMED) {
                        OutlinedTextField(
                            value = durationText,
                            onValueChange = { durationText = it.filter(Char::isDigit) },
                            label = { Text("Duration (minutes)") },
                            singleLine = true,
                            modifier = Modifier.fillMaxWidth()
                        )
                    }
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Text("Strict shield mode")
                        Switch(checked = strictMode, onCheckedChange = { strictMode = it })
                    }

                    // Preset tasks attached to this widget
                    Text("Preset session tasks", style = MaterialTheme.typography.labelMedium)
                    if (presetTasks.isNotEmpty()) {
                        Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                            presetTasks.forEachIndexed { idx, task ->
                                Surface(
                                    shape = RoundedCornerShape(10.dp),
                                    color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.5f)
                                ) {
                                    Row(
                                        modifier = Modifier
                                            .fillMaxWidth()
                                            .padding(horizontal = 10.dp, vertical = 4.dp),
                                        verticalAlignment = Alignment.CenterVertically
                                    ) {
                                        Text(
                                            text = "${task.title} (~${task.estimatedMinutes}m)",
                                            style = MaterialTheme.typography.bodySmall,
                                            modifier = Modifier.weight(1f)
                                        )
                                        IconButton(
                                            onClick = { presetTasks.removeAt(idx) },
                                            modifier = Modifier.size(36.dp)
                                        ) {
                                            Icon(
                                                imageVector = Icons.Filled.Close,
                                                contentDescription = "Remove preset task",
                                                modifier = Modifier.size(16.dp)
                                            )
                                        }
                                    }
                                }
                            }
                        }
                    }

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        OutlinedTextField(
                            value = newTaskTitle,
                            onValueChange = { newTaskTitle = it },
                            label = { Text("Add task") },
                            singleLine = true,
                            modifier = Modifier
                                .weight(1f)
                                .testTag("widget_preset_task_input")
                        )
                        OutlinedTextField(
                            value = newTaskMins,
                            onValueChange = { newTaskMins = it.filter(Char::isDigit) },
                            label = { Text("Min") },
                            singleLine = true,
                            modifier = Modifier.width(68.dp)
                        )
                        IconButton(
                            onClick = {
                                val clean = newTaskTitle.trim()
                                if (clean.isNotEmpty()) {
                                    presetTasks.add(
                                        WidgetPresetTask(
                                            title = clean,
                                            estimatedMinutes = newTaskMins.toIntOrNull()?.coerceIn(5, 240) ?: 15
                                        )
                                    )
                                    newTaskTitle = ""
                                }
                            },
                            modifier = Modifier.testTag("widget_preset_task_add")
                        ) {
                            Icon(Icons.Filled.Add, contentDescription = "Add preset task")
                        }
                    }
                }

                Text("Size", style = MaterialTheme.typography.labelMedium)
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    WidgetSize.entries.forEach { s ->
                        FilterChip(
                            selected = size == s,
                            onClick = { size = s },
                            label = { Text(s.label) }
                        )
                    }
                }

                Text("Accent color", style = MaterialTheme.typography.labelMedium)
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    WidgetAccent.entries.forEach { a ->
                        val c = a.toColor()
                        Box(
                            modifier = Modifier
                                .size(32.dp)
                                .clip(CircleShape)
                                .background(c)
                                .border(
                                    width = if (accent == a) 3.dp else 0.dp,
                                    color = if (accent == a) MaterialTheme.colorScheme.onSurface else c,
                                    shape = CircleShape
                                )
                                .clickable { accent = a }
                        )
                    }
                }

                Text("Icon", style = MaterialTheme.typography.labelMedium)
                FlowRow(
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    WidgetIcon.entries.forEach { ic ->
                        val selected = icon == ic
                        Box(
                            modifier = Modifier
                                .size(40.dp)
                                .clip(RoundedCornerShape(10.dp))
                                .background(
                                    if (selected) MaterialTheme.colorScheme.primaryContainer
                                    else MaterialTheme.colorScheme.surfaceVariant
                                )
                                .border(
                                    BorderStroke(
                                        1.dp,
                                        if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.outlineVariant
                                    ),
                                    RoundedCornerShape(10.dp)
                                )
                                .clickable { icon = ic },
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                imageVector = widgetIconToVector(ic),
                                contentDescription = ic.label,
                                tint = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant,
                                modifier = Modifier.size(20.dp)
                            )
                        }
                    }
                }
            }
        },
        confirmButton = {
            Button(
                onClick = {
                    val action = when (type) {
                        WidgetType.PROGRESS -> WidgetAction.OPEN_STATISTICS
                        WidgetType.CALENDAR -> WidgetAction.OPEN_CALENDAR
                        else -> WidgetAction.START_SESSION
                    }
                    val mins = if (mode == FocusMode.TIMED) durationText.toIntOrNull()?.coerceIn(5, 360) ?: 30 else null
                    val finalTasks = presetTasks.toMutableList()
                    val pendingTitle = newTaskTitle.trim()
                    if (pendingTitle.isNotEmpty()) {
                        finalTasks.add(
                            WidgetPresetTask(
                                title = pendingTitle,
                                estimatedMinutes = newTaskMins.toIntOrNull()?.coerceIn(5, 240) ?: 15
                            )
                        )
                    }
                    onSave(
                        initial.copy(
                            title = title.trim().ifEmpty { "Focus" },
                            type = type,
                            action = action,
                            icon = icon,
                            accent = accent,
                            size = size,
                            mode = mode,
                            durationMinutes = mins,
                            strictMode = strictMode,
                            subjectId = if (type == WidgetType.SUBJECT) subjectId else null
                        ),
                        finalTasks
                    )
                },
                modifier = Modifier.testTag("widget_editor_save")
            ) {
                Text("Save")
            }
        },
        dismissButton = {
            OutlinedButton(onClick = onDismiss) { Text("Cancel") }
        }
    )
}
