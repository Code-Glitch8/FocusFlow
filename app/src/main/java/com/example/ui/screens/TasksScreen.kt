package com.example.ui.screens

import android.Manifest
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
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
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.AutoAwesome
import androidx.compose.material.icons.filled.CheckBox
import androidx.compose.material.icons.filled.CheckBoxOutlineBlank
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material.icons.filled.FolderOpen
import androidx.compose.material.icons.filled.Mic
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.Schedule
import androidx.compose.material.icons.filled.Stop
import androidx.compose.material.icons.filled.WarningAmber
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.example.data.local.ChapterEntity
import com.example.data.local.StudyTaskEntity
import com.example.data.local.SubjectEntity
import com.example.data.local.SubtaskEntity
import com.example.domain.SessionClock
import com.example.domain.StudyCalendarEngine
import com.example.model.TaskOrigin
import com.example.model.TaskStatus
import com.example.model.TasksSubTab
import com.example.ui.FocusFlowUiState
import com.example.ui.components.FocusFlowCard
import com.example.ui.components.SectionHeader

private enum class TaskFilter(val label: String) {
    ALL("All"),
    PENDING("Pending"),
    DONE("Done")
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun TasksScreen(
    state: FocusFlowUiState,
    onSelectSubTab: (TasksSubTab) -> Unit,
    onConsumeTodayDictateTrigger: () -> Unit,
    onStartVoice: ((String) -> Unit) -> Unit,
    onStopVoice: () -> Unit,
    onGenerateDailyTodos: (rawPlan: String, origin: TaskOrigin) -> Unit,
    onToggleTask: (StudyTaskEntity) -> Unit,
    onUpdateTaskDuration: (StudyTaskEntity, Int?) -> Unit,
    onDismissCarryover: (StudyTaskEntity) -> Unit,
    onStartFocusForTask: (StudyTaskEntity) -> Unit,
    onToggleSubtask: (SubtaskEntity) -> Unit,
    onSaveTask: (
        existingId: Long?,
        title: String,
        subjectId: Long?,
        chapterId: Long?,
        minutes: Int?,
        subtasks: List<String>,
        scheduledDateKey: String?
    ) -> Unit,
    onDeleteTask: (Long) -> Unit,
    onManageSubjects: () -> Unit
) {
    val todayKey = remember(state.nowMs) { StudyCalendarEngine.todayDateKey(state.nowMs) }
    val todayDisplayLabel = remember(todayKey) { StudyCalendarEngine.formatShortDateFromKey(todayKey) }

    var filter by remember { mutableStateOf(TaskFilter.ALL) }
    var editingTask by remember { mutableStateOf<StudyTaskEntity?>(null) }
    var durationTargetTask by remember { mutableStateOf<StudyTaskEntity?>(null) }
    var showCreateDialog by remember { mutableStateOf(false) }
    var todayPlanInput by remember { mutableStateOf("") }

    val startDictation = {
        onStartVoice { transcript ->
            val combined = if (todayPlanInput.isBlank()) transcript else "$todayPlanInput\n$transcript"
            todayPlanInput = ""
            onGenerateDailyTodos(combined, TaskOrigin.AI_VOICE)
        }
    }

    val micLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestPermission()
    ) { granted ->
        if (granted) startDictation()
    }

    LaunchedEffect(state.triggerTodayDictate) {
        if (state.triggerTodayDictate) {
            onConsumeTodayDictateTrigger()
            if (state.permissionHealth.microphoneGranted) {
                startDictation()
            } else {
                micLauncher.launch(Manifest.permission.RECORD_AUDIO)
            }
        }
    }

    val carryoverTasks = remember(state.studyTasks, todayKey) {
        state.studyTasks
            .filter {
                it.status == TaskStatus.PENDING &&
                    !it.carryoverDismissed &&
                    it.effectiveDateKey() < todayKey
            }
            .sortedWith(compareBy<StudyTaskEntity> { it.effectiveDateKey() }.thenBy { it.createdAt })
    }

    val todayTasks = remember(state.studyTasks, todayKey) {
        state.studyTasks
            .filter { it.effectiveDateKey() == todayKey }
            .sortedWith(
                compareBy<StudyTaskEntity> { it.status == TaskStatus.DONE }
                    .thenByDescending { it.createdAt }
            )
    }

    val filteredAllTasks = remember(state.studyTasks, filter, todayKey) {
        val base = when (filter) {
            TaskFilter.ALL -> state.studyTasks
            TaskFilter.PENDING -> state.studyTasks.filter { it.status == TaskStatus.PENDING }
            TaskFilter.DONE -> state.studyTasks.filter { it.status == TaskStatus.DONE }
        }
        base.sortedWith(
            compareBy<StudyTaskEntity> { it.status == TaskStatus.DONE }
                .thenByDescending { it.effectiveDateKey() }
                .thenByDescending { it.createdAt }
        )
    }

    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 20.dp, vertical = 16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        // Header row
        item {
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Text(
                    text = "Tasks",
                    style = MaterialTheme.typography.headlineLarge,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f)
                )
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedButton(
                        onClick = onManageSubjects,
                        modifier = Modifier.testTag("tasks_subjects_button"),
                        shape = RoundedCornerShape(12.dp),
                        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp)
                    ) {
                        Icon(Icons.Filled.FolderOpen, contentDescription = null, modifier = Modifier.size(16.dp))
                        Spacer(Modifier.width(6.dp))
                        Text("Subjects", maxLines = 1, softWrap = false)
                    }
                    Button(
                        onClick = { showCreateDialog = true },
                        modifier = Modifier.testTag("tasks_add_button"),
                        shape = RoundedCornerShape(12.dp),
                        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp)
                    ) {
                        Icon(Icons.Filled.Add, contentDescription = null, modifier = Modifier.size(18.dp))
                        Spacer(Modifier.width(4.dp))
                        Text("New task", maxLines = 1, softWrap = false)
                    }
                }
            }
        }

        // Sub-tab segmented switcher: Today vs All Tasks
        item {
            SingleChoiceSegmentedButtonRow(modifier = Modifier.fillMaxWidth()) {
                SegmentedButton(
                    selected = state.tasksSubTab == TasksSubTab.TODAY,
                    onClick = { onSelectSubTab(TasksSubTab.TODAY) },
                    shape = SegmentedButtonDefaults.itemShape(index = 0, count = 2),
                    modifier = Modifier.testTag("tasks_subtab_today")
                ) {
                    val badgeCount = todayTasks.count { it.status == TaskStatus.PENDING } + carryoverTasks.size
                    Text(
                        text = if (badgeCount > 0) "Today ($badgeCount)" else "Today",
                        maxLines = 1,
                        softWrap = false
                    )
                }
                SegmentedButton(
                    selected = state.tasksSubTab == TasksSubTab.ALL,
                    onClick = { onSelectSubTab(TasksSubTab.ALL) },
                    shape = SegmentedButtonDefaults.itemShape(index = 1, count = 2),
                    modifier = Modifier.testTag("tasks_subtab_all")
                ) {
                    Text(
                        text = "All Tasks (${state.studyTasks.size})",
                        maxLines = 1,
                        softWrap = false
                    )
                }
            }
        }

        if (state.tasksSubTab == TasksSubTab.TODAY) {
            // Today's Dictation & Quick To-Do Builder Card
            item {
                val pendingToday = todayTasks.count { it.status == TaskStatus.PENDING }
                val doneToday = todayTasks.count { it.status == TaskStatus.DONE }
                val totalEstimatedMins = (todayTasks.filter { it.status == TaskStatus.PENDING } + carryoverTasks)
                    .mapNotNull { it.estimatedMinutes }
                    .sum()

                FocusFlowCard(
                    modifier = Modifier.fillMaxWidth(),
                    borderColor = MaterialTheme.colorScheme.primary.copy(alpha = 0.35f)
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = "TODAY · $todayDisplayLabel",
                                style = MaterialTheme.typography.labelSmall,
                                color = MaterialTheme.colorScheme.primary
                            )
                            Spacer(Modifier.height(2.dp))
                            val summaryLine = buildString {
                                append("$pendingToday open · $doneToday done")
                                if (totalEstimatedMins > 0) {
                                    append(" · ${SessionClock.formatMinutesCompact(totalEstimatedMins)} timed")
                                }
                            }
                            Text(
                                text = summaryLine,
                                style = MaterialTheme.typography.titleMedium,
                                fontWeight = FontWeight.SemiBold
                            )
                        }

                        if (state.voiceListening) {
                            Button(
                                onClick = onStopVoice,
                                shape = RoundedCornerShape(12.dp),
                                contentPadding = PaddingValues(horizontal = 14.dp, vertical = 10.dp),
                                modifier = Modifier.testTag("today_stop_dictate_button")
                            ) {
                                Icon(Icons.Filled.Stop, contentDescription = "Stop listening", modifier = Modifier.size(18.dp))
                                Spacer(Modifier.width(6.dp))
                                Text("Stop mic", maxLines = 1, softWrap = false)
                            }
                        } else {
                            Button(
                                onClick = {
                                    if (state.permissionHealth.microphoneGranted) {
                                        startDictation()
                                    } else {
                                        micLauncher.launch(Manifest.permission.RECORD_AUDIO)
                                    }
                                },
                                enabled = !state.dailyTodoBusy,
                                shape = RoundedCornerShape(12.dp),
                                contentPadding = PaddingValues(horizontal = 14.dp, vertical = 10.dp),
                                modifier = Modifier.testTag("today_dictate_button")
                            ) {
                                Icon(Icons.Filled.Mic, contentDescription = "Dictate today's to-do list", modifier = Modifier.size(18.dp))
                                Spacer(Modifier.width(6.dp))
                                Text("Dictate", maxLines = 1, softWrap = false)
                            }
                        }
                    }

                    Spacer(Modifier.height(10.dp))
                    Text(
                        text = "Speak or type what you want to finish today. Times are optional — add a duration or leave it untimed.",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )

                    if (state.voiceListening) {
                        Spacer(Modifier.height(10.dp))
                        Surface(
                            shape = RoundedCornerShape(12.dp),
                            color = MaterialTheme.colorScheme.primaryContainer.copy(alpha = 0.55f),
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            Text(
                                text = state.voicePartial.ifBlank { "Listening... tell FocusFlow what you want to do today." },
                                style = MaterialTheme.typography.bodyMedium,
                                color = MaterialTheme.colorScheme.onPrimaryContainer,
                                modifier = Modifier.padding(12.dp)
                            )
                        }
                    }

                    state.voiceError?.let { vErr ->
                        Spacer(Modifier.height(8.dp))
                        Text(
                            text = vErr,
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.error
                        )
                    }

                    Spacer(Modifier.height(10.dp))
                    OutlinedTextField(
                        value = todayPlanInput,
                        onValueChange = { todayPlanInput = it },
                        placeholder = { Text("e.g. Solve 30 physics PYQs, call mentor, revise organic notes 45 min") },
                        minLines = 2,
                        maxLines = 4,
                        modifier = Modifier
                            .fillMaxWidth()
                            .testTag("today_dictate_input")
                    )

                    if (todayPlanInput.isNotBlank() || state.dailyTodoBusy) {
                        Spacer(Modifier.height(10.dp))
                        Button(
                            onClick = {
                                val text = todayPlanInput.trim()
                                if (text.isNotEmpty()) {
                                    todayPlanInput = ""
                                    onGenerateDailyTodos(text, TaskOrigin.AI_TEXT)
                                }
                            },
                            enabled = todayPlanInput.isNotBlank() && !state.dailyTodoBusy,
                            shape = RoundedCornerShape(12.dp),
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(48.dp)
                                .testTag("today_create_todos_button")
                        ) {
                            if (state.dailyTodoBusy) {
                                CircularProgressIndicator(
                                    modifier = Modifier.size(16.dp),
                                    strokeWidth = 2.dp,
                                    color = MaterialTheme.colorScheme.onPrimary
                                )
                                Spacer(Modifier.width(8.dp))
                                Text("Creating Today's To-Do list...")
                            } else {
                                Icon(Icons.Filled.AutoAwesome, contentDescription = null, modifier = Modifier.size(18.dp))
                                Spacer(Modifier.width(6.dp))
                                Text("Add to Today's To-Do")
                            }
                        }
                    }
                }
            }

            // Leftover Red Carryover Section ("You left this out")
            if (carryoverTasks.isNotEmpty()) {
                item {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(top = 4.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Filled.WarningAmber,
                            contentDescription = "Overdue tasks",
                            tint = MaterialTheme.colorScheme.error,
                            modifier = Modifier.size(18.dp)
                        )
                        Text(
                            text = "Left over from earlier (${carryoverTasks.size})",
                            style = MaterialTheme.typography.titleMedium,
                            fontWeight = FontWeight.SemiBold,
                            color = MaterialTheme.colorScheme.error
                        )
                    }
                }

                items(carryoverTasks, key = { "carry_${it.id}" }) { task ->
                    DailyTodoTaskCard(
                        task = task,
                        todayKey = todayKey,
                        isCarryover = true,
                        subject = state.subjects.find { it.id == task.subjectId },
                        chapter = state.chapters.find { it.id == task.chapterId },
                        subtasks = state.subtasks.filter { it.taskId == task.id },
                        onToggle = { onToggleTask(task) },
                        onPickDuration = { durationTargetTask = task },
                        onStartFocus = { onStartFocusForTask(task) },
                        onDismissCarryover = { onDismissCarryover(task) },
                        onEdit = { editingTask = task },
                        onDelete = { onDeleteTask(task.id) },
                        onToggleSubtask = onToggleSubtask
                    )
                }
            }

            // Today's Tasks Section
            item {
                SectionHeader(
                    text = "Today's to-do list (${todayTasks.size})",
                    modifier = Modifier.padding(top = 4.dp)
                )
            }

            if (todayTasks.isEmpty()) {
                item {
                    FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                        Text(
                            text = "No items added for today yet. Tap Dictate above or New task to build today's list.",
                            style = MaterialTheme.typography.bodyMedium,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                    }
                }
            } else {
                items(todayTasks, key = { "today_${it.id}" }) { task ->
                    DailyTodoTaskCard(
                        task = task,
                        todayKey = todayKey,
                        isCarryover = false,
                        subject = state.subjects.find { it.id == task.subjectId },
                        chapter = state.chapters.find { it.id == task.chapterId },
                        subtasks = state.subtasks.filter { it.taskId == task.id },
                        onToggle = { onToggleTask(task) },
                        onPickDuration = { durationTargetTask = task },
                        onStartFocus = { onStartFocusForTask(task) },
                        onDismissCarryover = null,
                        onEdit = { editingTask = task },
                        onDelete = { onDeleteTask(task.id) },
                        onToggleSubtask = onToggleSubtask
                    )
                }
            }
        } else {
            // All Tasks View
            item {
                FlowRow(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    TaskFilter.entries.forEach { f ->
                        FilterChip(
                            selected = filter == f,
                            onClick = { filter = f },
                            label = {
                                val count = when (f) {
                                    TaskFilter.ALL -> state.studyTasks.size
                                    TaskFilter.PENDING -> state.studyTasks.count { it.status == TaskStatus.PENDING }
                                    TaskFilter.DONE -> state.studyTasks.count { it.status == TaskStatus.DONE }
                                }
                                Text("${f.label} ($count)", maxLines = 1, softWrap = false)
                            },
                            modifier = Modifier.testTag("tasks_filter_${f.name.lowercase()}")
                        )
                    }
                }
            }

            if (filteredAllTasks.isEmpty()) {
                item {
                    FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                        Text(
                            text = if (state.studyTasks.isEmpty()) {
                                "No tasks yet. Dictate today's plans or add a manual task."
                            } else {
                                "No tasks match the selected filter."
                            },
                            style = MaterialTheme.typography.bodyMedium,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                    }
                }
            } else {
                items(filteredAllTasks, key = { "all_${it.id}" }) { task ->
                    val isCarryover = task.status == TaskStatus.PENDING &&
                        !task.carryoverDismissed &&
                        task.effectiveDateKey() < todayKey
                    DailyTodoTaskCard(
                        task = task,
                        todayKey = todayKey,
                        isCarryover = isCarryover,
                        subject = state.subjects.find { it.id == task.subjectId },
                        chapter = state.chapters.find { it.id == task.chapterId },
                        subtasks = state.subtasks.filter { it.taskId == task.id },
                        onToggle = { onToggleTask(task) },
                        onPickDuration = { durationTargetTask = task },
                        onStartFocus = { onStartFocusForTask(task) },
                        onDismissCarryover = if (isCarryover) ({ onDismissCarryover(task) }) else null,
                        onEdit = { editingTask = task },
                        onDelete = { onDeleteTask(task.id) },
                        onToggleSubtask = onToggleSubtask
                    )
                }
            }
        }

        item { Spacer(Modifier.height(24.dp)) }
    }

    if (showCreateDialog) {
        TaskEditorDialog(
            initialTask = null,
            initialSubtasks = emptyList(),
            defaultDateKey = todayKey,
            subjects = state.subjects,
            chapters = state.chapters,
            onDismiss = { showCreateDialog = false },
            onSave = { title, subjId, chId, mins, subs, dateKey ->
                onSaveTask(null, title, subjId, chId, mins, subs, dateKey)
                showCreateDialog = false
            }
        )
    }

    editingTask?.let { target ->
        val subs = state.subtasks.filter { it.taskId == target.id }.map { it.title }
        TaskEditorDialog(
            initialTask = target,
            initialSubtasks = subs,
            defaultDateKey = target.effectiveDateKey(),
            subjects = state.subjects,
            chapters = state.chapters,
            onDismiss = { editingTask = null },
            onSave = { title, subjId, chId, mins, newSubs, dateKey ->
                onSaveTask(target.id, title, subjId, chId, mins, newSubs, dateKey)
                editingTask = null
            }
        )
    }

    durationTargetTask?.let { target ->
        QuickDurationDialog(
            task = target,
            onDismiss = { durationTargetTask = null },
            onApply = { newMins ->
                onUpdateTaskDuration(target, newMins)
                durationTargetTask = null
            }
        )
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun DailyTodoTaskCard(
    task: StudyTaskEntity,
    todayKey: String,
    isCarryover: Boolean,
    subject: SubjectEntity?,
    chapter: ChapterEntity?,
    subtasks: List<SubtaskEntity>,
    onToggle: () -> Unit,
    onPickDuration: () -> Unit,
    onStartFocus: () -> Unit,
    onDismissCarryover: (() -> Unit)?,
    onEdit: () -> Unit,
    onDelete: () -> Unit,
    onToggleSubtask: (SubtaskEntity) -> Unit
) {
    val isDone = task.status == TaskStatus.DONE
    val borderColor = if (isCarryover) {
        MaterialTheme.colorScheme.error.copy(alpha = 0.7f)
    } else {
        MaterialTheme.colorScheme.outlineVariant
    }

    Surface(
        shape = RoundedCornerShape(16.dp),
        color = if (isCarryover) {
            MaterialTheme.colorScheme.errorContainer.copy(alpha = 0.22f)
        } else {
            MaterialTheme.colorScheme.surface
        },
        border = BorderStroke(1.dp, borderColor),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(modifier = Modifier.padding(horizontal = 8.dp, vertical = 10.dp)) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.Top
            ) {
                IconButton(
                    onClick = onToggle,
                    modifier = Modifier.testTag("task_toggle_${task.id}")
                ) {
                    Icon(
                        imageVector = if (isDone) Icons.Filled.CheckBox else Icons.Filled.CheckBoxOutlineBlank,
                        contentDescription = if (isDone) "Mark pending" else "Mark completed",
                        tint = when {
                            isDone -> MaterialTheme.colorScheme.primary
                            isCarryover -> MaterialTheme.colorScheme.error
                            else -> MaterialTheme.colorScheme.onSurfaceVariant
                        }
                    )
                }

                Column(
                    modifier = Modifier
                        .weight(1f)
                        .padding(top = 6.dp)
                ) {
                    Text(
                        text = task.title,
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = if (isCarryover) FontWeight.SemiBold else FontWeight.Medium,
                        textDecoration = if (isDone) TextDecoration.LineThrough else TextDecoration.None,
                        color = when {
                            isDone -> MaterialTheme.colorScheme.onSurfaceVariant
                            isCarryover -> MaterialTheme.colorScheme.error
                            else -> MaterialTheme.colorScheme.onSurface
                        }
                    )

                    if (isCarryover) {
                        Spacer(Modifier.height(2.dp))
                        Text(
                            text = StudyCalendarEngine.formatCarryoverSubtitle(task.effectiveDateKey(), todayKey),
                            style = MaterialTheme.typography.labelMedium,
                            fontWeight = FontWeight.Medium,
                            color = MaterialTheme.colorScheme.error,
                            modifier = Modifier.testTag("task_carryover_label_${task.id}")
                        )
                    }

                    Spacer(Modifier.height(6.dp))
                    FlowRow(
                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                        verticalArrangement = Arrangement.spacedBy(4.dp)
                    ) {
                        Surface(
                            shape = RoundedCornerShape(8.dp),
                            color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.7f),
                            modifier = Modifier
                                .clickable(onClick = onPickDuration)
                                .testTag("task_duration_chip_${task.id}")
                        ) {
                            Row(
                                modifier = Modifier.padding(horizontal = 8.dp, vertical = 4.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Icon(
                                    imageVector = Icons.Filled.Schedule,
                                    contentDescription = "Change time",
                                    modifier = Modifier.size(13.dp),
                                    tint = if (task.estimatedMinutes != null) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant
                                )
                                Spacer(Modifier.width(4.dp))
                                Text(
                                    text = task.estimatedMinutes?.let { "~${SessionClock.formatMinutesCompact(it)}" } ?: "+ Time",
                                    style = MaterialTheme.typography.labelSmall,
                                    color = if (task.estimatedMinutes != null) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant
                                )
                            }
                        }

                        val contextLabel = listOfNotNull(subject?.name, chapter?.name).joinToString(" · ")
                        if (contextLabel.isNotBlank()) {
                            Text(
                                text = contextLabel,
                                style = MaterialTheme.typography.labelSmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                                modifier = Modifier.align(Alignment.CenterVertically)
                            )
                        }
                    }

                    if (subtasks.isNotEmpty()) {
                        Spacer(Modifier.height(8.dp))
                        subtasks.forEach { sub ->
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clickable { onToggleSubtask(sub) }
                                    .padding(vertical = 4.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Icon(
                                    imageVector = if (sub.done) Icons.Filled.CheckBox else Icons.Filled.CheckBoxOutlineBlank,
                                    contentDescription = if (sub.done) "Subtask done" else "Subtask pending",
                                    tint = if (sub.done) MaterialTheme.colorScheme.secondary else MaterialTheme.colorScheme.onSurfaceVariant,
                                    modifier = Modifier.size(18.dp)
                                )
                                Spacer(Modifier.width(8.dp))
                                Text(
                                    text = sub.title,
                                    style = MaterialTheme.typography.bodySmall,
                                    textDecoration = if (sub.done) TextDecoration.LineThrough else TextDecoration.None,
                                    color = if (sub.done) MaterialTheme.colorScheme.onSurfaceVariant else MaterialTheme.colorScheme.onSurface
                                )
                            }
                        }
                    }
                }

                // Action buttons column/row with >= 48dp touch targets
                Row(verticalAlignment = Alignment.CenterVertically) {
                    if (!isDone) {
                        IconButton(
                            onClick = onStartFocus,
                            modifier = Modifier.testTag("task_focus_${task.id}")
                        ) {
                            Icon(
                                imageVector = Icons.Filled.PlayArrow,
                                contentDescription = "Start focus on ${task.title}",
                                tint = MaterialTheme.colorScheme.primary
                            )
                        }
                    }
                    if (onDismissCarryover != null) {
                        IconButton(
                            onClick = onDismissCarryover,
                            modifier = Modifier.testTag("task_dismiss_carryover_${task.id}")
                        ) {
                            Icon(
                                imageVector = Icons.Filled.Close,
                                contentDescription = "Dismiss leftover reminder",
                                tint = MaterialTheme.colorScheme.error
                            )
                        }
                    }
                    IconButton(
                        onClick = onEdit,
                        modifier = Modifier.testTag("task_edit_${task.id}")
                    ) {
                        Icon(Icons.Filled.Edit, contentDescription = "Edit task")
                    }
                    IconButton(
                        onClick = onDelete,
                        modifier = Modifier.testTag("task_delete_${task.id}")
                    ) {
                        Icon(Icons.Filled.Delete, contentDescription = "Delete task")
                    }
                }
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun QuickDurationDialog(
    task: StudyTaskEntity,
    onDismiss: () -> Unit,
    onApply: (Int?) -> Unit
) {
    var minsText by remember(task.id) { mutableStateOf(task.estimatedMinutes?.toString().orEmpty()) }
    var isUntimed by remember(task.id) { mutableStateOf(task.estimatedMinutes == null) }

    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text("Set time (optional)") },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Text(
                    text = task.title,
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    maxLines = 2,
                    overflow = TextOverflow.Ellipsis
                )
                FlowRow(
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    FilterChip(
                        selected = isUntimed,
                        onClick = {
                            isUntimed = true
                            minsText = ""
                        },
                        label = { Text("No timer") }
                    )
                    listOf(15, 25, 30, 45, 60, 90).forEach { preset ->
                        FilterChip(
                            selected = !isUntimed && minsText.toIntOrNull() == preset,
                            onClick = {
                                isUntimed = false
                                minsText = preset.toString()
                            },
                            label = { Text("${preset}m") }
                        )
                    }
                }
                OutlinedTextField(
                    value = minsText,
                    onValueChange = { raw ->
                        val digits = raw.filter(Char::isDigit)
                        minsText = digits
                        isUntimed = digits.isBlank()
                    },
                    label = { Text("Custom minutes (optional)") },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth()
                )
            }
        },
        confirmButton = {
            Button(
                onClick = {
                    val result = if (isUntimed || minsText.isBlank()) null else {
                        minsText.toIntOrNull()?.coerceIn(5, 360)
                    }
                    onApply(result)
                },
                modifier = Modifier.testTag("duration_dialog_apply")
            ) {
                Text("Save")
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) { Text("Cancel") }
        }
    )
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun TaskEditorDialog(
    initialTask: StudyTaskEntity?,
    initialSubtasks: List<String>,
    defaultDateKey: String,
    subjects: List<SubjectEntity>,
    chapters: List<ChapterEntity>,
    onDismiss: () -> Unit,
    onSave: (
        title: String,
        subjectId: Long?,
        chapterId: Long?,
        minutes: Int?,
        subtasks: List<String>,
        scheduledDateKey: String
    ) -> Unit
) {
    var title by remember { mutableStateOf(initialTask?.title.orEmpty()) }
    var minutesText by remember { mutableStateOf(initialTask?.estimatedMinutes?.toString().orEmpty()) }
    var subjectId by remember { mutableStateOf(initialTask?.subjectId) }
    var chapterId by remember { mutableStateOf(initialTask?.chapterId) }
    var subtasksText by remember { mutableStateOf(initialSubtasks.joinToString("\n")) }

    val subjectChapters = remember(subjectId, chapters) {
        if (subjectId == null) emptyList() else chapters.filter { it.subjectId == subjectId }
    }

    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(if (initialTask == null) "New task" else "Edit task") },
        text = {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                OutlinedTextField(
                    value = title,
                    onValueChange = { title = it },
                    label = { Text("Task title") },
                    singleLine = false,
                    modifier = Modifier.fillMaxWidth().testTag("task_dialog_title_input")
                )
                Text("Estimated time (optional)", style = MaterialTheme.typography.labelMedium)
                FlowRow(
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    FilterChip(
                        selected = minutesText.isBlank(),
                        onClick = { minutesText = "" },
                        label = { Text("No timer") }
                    )
                    listOf(15, 25, 45, 60).forEach { m ->
                        FilterChip(
                            selected = minutesText.toIntOrNull() == m,
                            onClick = { minutesText = m.toString() },
                            label = { Text("${m}m") }
                        )
                    }
                }
                OutlinedTextField(
                    value = minutesText,
                    onValueChange = { minutesText = it.filter(Char::isDigit) },
                    label = { Text("Minutes (leave empty for untimed)") },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth()
                )
                Text("Subject", style = MaterialTheme.typography.labelMedium)
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    FilterChip(
                        selected = subjectId == null,
                        onClick = { subjectId = null; chapterId = null },
                        label = { Text("None") }
                    )
                    subjects.forEach { s ->
                        FilterChip(
                            selected = subjectId == s.id,
                            onClick = {
                                subjectId = s.id
                                if (chapterId != null && chapters.none { it.id == chapterId && it.subjectId == s.id }) {
                                    chapterId = null
                                }
                            },
                            label = { Text(s.name) }
                        )
                    }
                }
                if (subjectChapters.isNotEmpty()) {
                    Text("Chapter", style = MaterialTheme.typography.labelMedium)
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        FilterChip(
                            selected = chapterId == null,
                            onClick = { chapterId = null },
                            label = { Text("Any") }
                        )
                        subjectChapters.forEach { ch ->
                            FilterChip(
                                selected = chapterId == ch.id,
                                onClick = { chapterId = ch.id },
                                label = { Text(ch.name) }
                            )
                        }
                    }
                }
                OutlinedTextField(
                    value = subtasksText,
                    onValueChange = { subtasksText = it },
                    label = { Text("Subtasks (one per line, optional)") },
                    minLines = 2,
                    maxLines = 5,
                    modifier = Modifier.fillMaxWidth()
                )
            }
        },
        confirmButton = {
            Button(
                onClick = {
                    val mins = minutesText.toIntOrNull()?.coerceIn(5, 360)
                    val subs = subtasksText.lines().map { it.trim() }.filter { it.isNotEmpty() }
                    onSave(title, subjectId, chapterId, mins, subs, defaultDateKey)
                },
                enabled = title.isNotBlank(),
                modifier = Modifier.testTag("task_dialog_save_button")
            ) {
                Text("Save")
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) { Text("Cancel") }
        }
    )
}
