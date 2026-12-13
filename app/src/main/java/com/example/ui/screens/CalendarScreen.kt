package com.example.ui.screens

import android.Manifest
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.ui.text.input.KeyboardType
import com.example.model.AppSettings
import androidx.compose.foundation.background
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
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.AutoAwesome
import androidx.compose.material.icons.filled.CalendarMonth
import androidx.compose.material.icons.filled.Celebration
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.EventBusy
import androidx.compose.material.icons.filled.Mic
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.School
import androidx.compose.material.icons.filled.Stop
import androidx.compose.material3.Button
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
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.example.data.local.CalendarEventEntity
import com.example.data.local.StudyGoalEntity
import com.example.domain.StudyCalendarEngine
import com.example.ui.FocusFlowUiState
import com.example.ui.components.FocusFlowCard
import com.example.ui.components.InteractiveCalendarCard
import com.example.ui.components.SectionHeader
import java.text.DateFormat
import java.util.Calendar
import java.util.Date
import java.util.TimeZone

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun CalendarScreen(
    state: FocusFlowUiState,
    calendarEvents: List<CalendarEventEntity>,
    studyGoals: List<StudyGoalEntity>,
    onGeneratePlan: (String) -> Unit,
    onToggleDayOff: (Long) -> Unit,
    onStartStudyTaskEvent: (CalendarEventEntity) -> Unit,
    onDeleteEvent: (Long) -> Unit,
    onRescheduleEvent: (CalendarEventEntity) -> Unit,
    onStartVoice: ((String) -> Unit) -> Unit,
    onStopVoice: () -> Unit,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit
) {
    var selectedTab by remember { mutableStateOf("Month") }
    var lectureOneDurationText by remember(state.settings.pwLectureOneDurationMinutes) {
        mutableStateOf(state.settings.pwLectureOneDurationMinutes.toString())
    }
    var lectureTwoDurationText by remember(state.settings.pwLectureTwoDurationMinutes) {
        mutableStateOf(state.settings.pwLectureTwoDurationMinutes.toString())
    }
    var planInput by remember { mutableStateOf("") }
    var selectedDateMs by remember { mutableLongStateOf(System.currentTimeMillis()) }

    val tz = remember { TimeZone.getTimeZone("Asia/Kolkata") }
    val cal = remember(selectedDateMs) {
        Calendar.getInstance(tz).apply { timeInMillis = selectedDateMs }
    }
    val dateFormatStr = android.text.format.DateFormat.format("EEE, MMM d, yyyy", cal).toString()

    val selectedDayStatus = remember(selectedDateMs, calendarEvents) {
        StudyCalendarEngine.inspectDay(selectedDateMs, calendarEvents)
    }

    val displayedEvents = remember(
        calendarEvents,
        selectedDateMs,
        selectedTab,
        state.nowMs,
        state.settings.pwLectureOneDurationMinutes,
        state.settings.pwLectureTwoDurationMinutes
    ) {
        if (selectedTab == "Agenda") {
            StudyCalendarEngine.buildUpcomingAgenda(
                state.nowMs,
                calendarEvents,
                pwLectureOneDurationMinutes = state.settings.pwLectureOneDurationMinutes,
                pwLectureTwoDurationMinutes = state.settings.pwLectureTwoDurationMinutes
            )
        } else {
            StudyCalendarEngine.buildDayDisplayEvents(
                selectedDateMs,
                calendarEvents,
                state.settings.pwLectureOneDurationMinutes,
                state.settings.pwLectureTwoDurationMinutes
            )
        }
    }

    val micLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestPermission()
    ) { granted ->
        if (granted) {
            onStartVoice { transcript ->
                planInput = if (planInput.isBlank()) transcript else "$planInput\n$transcript"
            }
        }
    }

    LazyColumn(
        modifier = Modifier
            .fillMaxSize()
            .testTag("calendar_screen"),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        // Header & Tabs
        item {
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Row(
                    modifier = Modifier.weight(1f),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(
                        imageVector = Icons.Filled.CalendarMonth,
                        contentDescription = null,
                        tint = MaterialTheme.colorScheme.primary,
                        modifier = Modifier.size(24.dp)
                    )
                    Spacer(Modifier.width(8.dp))
                    Text(
                        text = "Calendar",
                        style = MaterialTheme.typography.headlineMedium,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    listOf("Month", "Agenda").forEach { tab ->
                        FilterChip(
                            selected = selectedTab == tab,
                            onClick = { selectedTab = tab },
                            label = {
                                Text(
                                    text = tab,
                                    maxLines = 1,
                                    softWrap = false,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                        )
                    }
                }
            }
        }

        // PW lecture schedule and per-lecture duration preferences.
        item {
            FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                Text("PW Lecture Schedule", style = MaterialTheme.typography.titleMedium)
                Spacer(Modifier.height(4.dp))
                Text(
                    "Repeats Monday–Saturday at 4:00 PM and 6:15 PM. Complete Lecture starts a timed strict session, opens the installed Physics Wallah app when available, and applies the apps you selected in Focus Shield.",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
                Spacer(Modifier.height(10.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedTextField(
                        value = lectureOneDurationText,
                        onValueChange = { lectureOneDurationText = it.filter(Char::isDigit).take(3) },
                        label = { Text("4:00 PM · minutes") },
                        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                        singleLine = true,
                        modifier = Modifier.weight(1f).testTag("pw_lecture_one_duration")
                    )
                    OutlinedTextField(
                        value = lectureTwoDurationText,
                        onValueChange = { lectureTwoDurationText = it.filter(Char::isDigit).take(3) },
                        label = { Text("6:15 PM · minutes") },
                        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                        singleLine = true,
                        modifier = Modifier.weight(1f).testTag("pw_lecture_two_duration")
                    )
                }
                val firstMinutes = lectureOneDurationText.toIntOrNull()
                val secondMinutes = lectureTwoDurationText.toIntOrNull()
                Spacer(Modifier.height(8.dp))
                Button(
                    onClick = {
                        onUpdateSettings {
                            it.copy(
                                pwLectureOneDurationMinutes = firstMinutes!!.coerceIn(30, 135),
                                pwLectureTwoDurationMinutes = secondMinutes!!.coerceIn(30, 135)
                            )
                        }
                    },
                    enabled = firstMinutes != null && firstMinutes in 30..135 &&
                        secondMinutes != null && secondMinutes in 30..135,
                    modifier = Modifier.fillMaxWidth().height(44.dp)
                ) { Text("Save lecture durations") }
                Text(
                    "Each lecture can be 30–135 minutes. Daily Focus Shield uses your configured blocked/allowed app list.",
                    style = MaterialTheme.typography.labelSmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
            }
        }

        // AI Voice / Text Planner Prompt Box
        item {
            FocusFlowCard(
                modifier = Modifier.fillMaxWidth(),
                borderColor = MaterialTheme.colorScheme.primary.copy(alpha = 0.5f)
            ) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Icon(
                        imageVector = Icons.Filled.AutoAwesome,
                        contentDescription = null,
                        tint = MaterialTheme.colorScheme.primary,
                        modifier = Modifier.size(18.dp)
                    )
                    Spacer(Modifier.width(8.dp))
                    Text(
                        text = "AI Study Planner & Holiday Override",
                        style = MaterialTheme.typography.titleMedium,
                        color = MaterialTheme.colorScheme.primary
                    )
                }
                Spacer(Modifier.height(6.dp))
                Text(
                    text = "Speak or type goals & off-days (e.g. 'On the 3rd do 30 Physics PYQs', 'Friday is a holiday for me, plan 7 days'). School (7 AM–3 PM Mon–Fri) & PW (4–8:30 PM Mon–Sat) include a 1h buffer before/between classes plus a 45m rest buffer until 9:15 PM, skipping Sundays, Indian holidays & your off-days.",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
                Spacer(Modifier.height(10.dp))
                OutlinedTextField(
                    value = planInput,
                    onValueChange = { planInput = it },
                    placeholder = { Text("e.g. Friday is off, complete 140 Physics PYQs in 7 days") },
                    minLines = 2,
                    maxLines = 3,
                    modifier = Modifier.fillMaxWidth().testTag("calendar_plan_input")
                )
                Spacer(Modifier.height(8.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    OutlinedButton(
                        onClick = {
                            if (state.voiceListening) {
                                onStopVoice()
                            } else {
                                micLauncher.launch(Manifest.permission.RECORD_AUDIO)
                            }
                        },
                        modifier = Modifier.weight(1f).height(48.dp),
                        contentPadding = PaddingValues(horizontal = 10.dp, vertical = 6.dp)
                    ) {
                        Icon(
                            imageVector = if (state.voiceListening) Icons.Filled.Stop else Icons.Filled.Mic,
                            contentDescription = null,
                            tint = if (state.voiceListening) MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.primary,
                            modifier = Modifier.size(18.dp)
                        )
                        Spacer(Modifier.width(6.dp))
                        Text(
                            text = if (state.voiceListening) "Stop mic" else "Voice dictate",
                            maxLines = 1,
                            softWrap = false,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                    Button(
                        onClick = {
                            if (planInput.isNotBlank()) {
                                onGeneratePlan(planInput)
                                planInput = ""
                            }
                        },
                        modifier = Modifier.weight(1f).height(48.dp).testTag("calendar_generate_button"),
                        contentPadding = PaddingValues(horizontal = 10.dp, vertical = 6.dp)
                    ) {
                        Text(
                            text = "Generate plan",
                            maxLines = 1,
                            softWrap = false,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                }

                if (state.voiceListening && state.voicePartial.isNotBlank()) {
                    Spacer(Modifier.height(8.dp))
                    Text(
                        text = "Listening: ${state.voicePartial}",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.primary
                    )
                }
            }
        }

        if (selectedTab == "Month") {
            item {
                InteractiveCalendarCard(
                    title = "Monthly Overview",
                    selectedDateMs = selectedDateMs,
                    onSelectDateMs = { selectedDateMs = it },
                    calendarEvents = calendarEvents,
                    showInlineDayEvents = false
                )
            }
        }

        // Selected Date Schedule Header & Quick Off-Day Toggle
        item {
            Column(
                modifier = Modifier.fillMaxWidth(),
                verticalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                SectionHeader(
                    text = if (selectedTab == "Agenda") "Upcoming Agenda & India Holidays" else "Schedule for $dateFormatStr"
                )
                FlowRow(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    val statusChipText = when {
                        selectedDayStatus.indianHolidayName != null -> "${selectedDayStatus.indianHolidayName} · Free Day"
                        selectedDayStatus.isUserOffDay -> "Declared Off Day · Protection Off"
                        selectedDayStatus.isSunday -> "Sunday Weekend · Free Day"
                        selectedDayStatus.hasSchoolProtection && selectedDayStatus.hasPwProtection -> "School 7a–3p & PW 4–8:30p Protected"
                        selectedDayStatus.hasPwProtection -> "PW 4–8:30 PM Protected (No School)"
                        else -> "Open Study Day"
                    }
                    Surface(
                        shape = RoundedCornerShape(999.dp),
                        color = if (selectedDayStatus.isFreeHoliday) {
                            MaterialTheme.colorScheme.tertiaryContainer
                        } else {
                            MaterialTheme.colorScheme.secondaryContainer
                        }
                    ) {
                        Text(
                            text = statusChipText,
                            style = MaterialTheme.typography.labelSmall,
                            color = if (selectedDayStatus.isFreeHoliday) {
                                MaterialTheme.colorScheme.onTertiaryContainer
                            } else {
                                MaterialTheme.colorScheme.onSecondaryContainer
                            },
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                            modifier = Modifier.padding(horizontal = 10.dp, vertical = 6.dp)
                        )
                    }

                    if (selectedTab == "Month" &&
                        selectedDayStatus.indianHolidayName == null && !selectedDayStatus.isSunday
                    ) {
                        FilterChip(
                            selected = selectedDayStatus.isUserOffDay,
                            onClick = { onToggleDayOff(selectedDateMs) },
                            leadingIcon = {
                                Icon(Icons.Filled.EventBusy, contentDescription = null, modifier = Modifier.size(16.dp))
                            },
                            label = {
                                Text(
                                    text = if (selectedDayStatus.isUserOffDay) "Restore school/PW" else "Mark day off",
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                        )
                    }
                }
            }
        }

        if (displayedEvents.isEmpty()) {
            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    Text(
                        text = "Free day with no classes or study blocks. Use the AI Planner above to schedule tasks!",
                        style = MaterialTheme.typography.bodyMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                }
            }
        } else {
            items(displayedEvents, key = { "ev_${it.id}_${it.eventType}_${it.startDateTime}" }) { event ->
                val isHoliday = event.eventType == StudyCalendarEngine.EVENT_TYPE_NATIONAL_HOLIDAY ||
                    event.eventType == StudyCalendarEngine.EVENT_TYPE_WEEKLY_HOLIDAY ||
                    event.eventType == StudyCalendarEngine.EVENT_TYPE_HOLIDAY
                val isBuffer = event.eventType == StudyCalendarEngine.EVENT_TYPE_BUFFER
                val isProtected = event.eventType == StudyCalendarEngine.EVENT_TYPE_PW_CLASS ||
                    event.eventType == StudyCalendarEngine.EVENT_TYPE_SCHOOL_CLASS ||
                    isBuffer

                val timeStr = when {
                    isHoliday && selectedTab == "Agenda" -> {
                        "${DateFormat.getDateInstance(DateFormat.MEDIUM).format(Date(event.startDateTime))} · All day free"
                    }
                    isHoliday -> "All day free · No School / PW protection"
                    selectedTab == "Agenda" -> {
                        "${DateFormat.getDateInstance(DateFormat.SHORT).format(Date(event.startDateTime))} · " +
                            "${DateFormat.getTimeInstance(DateFormat.SHORT).format(Date(event.startDateTime))} – " +
                            "${DateFormat.getTimeInstance(DateFormat.SHORT).format(Date(event.endDateTime))} · ${event.durationMinutes}m"
                    }
                    else -> {
                        "${DateFormat.getTimeInstance(DateFormat.SHORT).format(Date(event.startDateTime))} – " +
                            "${DateFormat.getTimeInstance(DateFormat.SHORT).format(Date(event.endDateTime))} · ${event.durationMinutes}m"
                    }
                }

                FocusFlowCard(
                    modifier = Modifier.fillMaxWidth(),
                    borderColor = when {
                        isHoliday -> MaterialTheme.colorScheme.tertiary.copy(alpha = 0.5f)
                        isProtected -> MaterialTheme.colorScheme.secondary.copy(alpha = 0.45f)
                        else -> MaterialTheme.colorScheme.outlineVariant
                    }
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Box(
                            modifier = Modifier
                                .size(42.dp)
                                .clip(RoundedCornerShape(12.dp))
                                .background(
                                    when {
                                        isHoliday -> MaterialTheme.colorScheme.tertiaryContainer
                                        isProtected -> MaterialTheme.colorScheme.secondaryContainer
                                        else -> MaterialTheme.colorScheme.primaryContainer
                                    }
                                ),
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                imageVector = when {
                                    isHoliday -> Icons.Filled.Celebration
                                    isProtected -> Icons.Filled.School
                                    else -> Icons.Filled.AutoAwesome
                                },
                                contentDescription = null,
                                tint = when {
                                    isHoliday -> MaterialTheme.colorScheme.tertiary
                                    isProtected -> MaterialTheme.colorScheme.secondary
                                    else -> MaterialTheme.colorScheme.primary
                                },
                                modifier = Modifier.size(20.dp)
                            )
                        }
                        Spacer(Modifier.width(12.dp))
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = event.title,
                                style = MaterialTheme.typography.titleMedium,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            Spacer(Modifier.height(2.dp))
                            Text(
                                text = timeStr,
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                        Spacer(Modifier.width(8.dp))
                        when {
                            isHoliday -> {
                                Surface(
                                    shape = RoundedCornerShape(8.dp),
                                    color = MaterialTheme.colorScheme.tertiaryContainer
                                ) {
                                    Text(
                                        text = "Holiday",
                                        style = MaterialTheme.typography.labelSmall,
                                        color = MaterialTheme.colorScheme.onTertiaryContainer,
                                        maxLines = 1,
                                        softWrap = false,
                                        modifier = Modifier.padding(horizontal = 8.dp, vertical = 4.dp)
                                    )
                                }
                            }
                            isProtected && event.eventType == StudyCalendarEngine.EVENT_TYPE_PW_CLASS -> {
                                Button(
                                    onClick = { onStartStudyTaskEvent(event) },
                                    modifier = Modifier.height(40.dp),
                                    contentPadding = PaddingValues(horizontal = 9.dp, vertical = 0.dp),
                                    shape = RoundedCornerShape(8.dp)
                                ) {
                                    Icon(Icons.Filled.PlayArrow, contentDescription = null, modifier = Modifier.size(16.dp))
                                    Spacer(Modifier.width(4.dp))
                                    Text("Complete Lecture", style = MaterialTheme.typography.labelSmall, maxLines = 1, softWrap = false)
                                }
                            }
                            isProtected -> {
                                Surface(
                                    shape = RoundedCornerShape(8.dp),
                                    color = MaterialTheme.colorScheme.secondaryContainer
                                ) {
                                    Text(
                                        text = if (isBuffer) "Rest Buffer" else "Protected",
                                        style = MaterialTheme.typography.labelSmall,
                                        color = MaterialTheme.colorScheme.onSecondaryContainer,
                                        maxLines = 1,
                                        softWrap = false,
                                        modifier = Modifier.padding(horizontal = 8.dp, vertical = 4.dp)
                                    )
                                }
                            }
                            else -> {
                                Button(
                                    onClick = { onStartStudyTaskEvent(event) },
                                    modifier = Modifier.height(40.dp),
                                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 0.dp),
                                    shape = RoundedCornerShape(8.dp)
                                ) {
                                    Icon(Icons.Filled.PlayArrow, contentDescription = null, modifier = Modifier.size(16.dp))
                                    Spacer(Modifier.width(4.dp))
                                    Text(
                                        text = "Start",
                                        style = MaterialTheme.typography.labelMedium,
                                        maxLines = 1,
                                        softWrap = false
                                    )
                                }
                            }
                        }
                    }

                    if (!isProtected && event.id > 0L) {
                        Spacer(Modifier.height(6.dp))
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.End,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            if (!isHoliday) {
                                TextButton(onClick = { onRescheduleEvent(event) }) {
                                    Text(
                                        text = "Reschedule tomorrow",
                                        style = MaterialTheme.typography.labelSmall,
                                        maxLines = 1,
                                        softWrap = false
                                    )
                                }
                            }
                            IconButton(
                                onClick = { onDeleteEvent(event.id) },
                                modifier = Modifier.size(48.dp)
                            ) {
                                Icon(Icons.Filled.Delete, contentDescription = "Delete event", modifier = Modifier.size(18.dp))
                            }
                        }
                    }
                }
            }
        }

        // Active Study Goals Summary
        if (studyGoals.isNotEmpty()) {
            item {
                SectionHeader(text = "Active Study Goals & Targets")
            }
            items(studyGoals, key = { "goal_${it.id}" }) { goal ->
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text(text = goal.title, style = MaterialTheme.typography.titleMedium)
                            Spacer(Modifier.height(2.dp))
                            Text(
                                text = "Target: ${goal.completedTarget}/${goal.totalTarget} ${goal.unit} · Daily: ${goal.dailyTarget}",
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                        Surface(
                            shape = RoundedCornerShape(999.dp),
                            color = MaterialTheme.colorScheme.primaryContainer
                        ) {
                            Text(
                                text = "${((goal.completedTarget.toFloat() / goal.totalTarget.coerceAtLeast(1).toFloat()) * 100f).toInt().coerceIn(0, 100)}%",
                                style = MaterialTheme.typography.labelMedium,
                                color = MaterialTheme.colorScheme.onPrimaryContainer,
                                maxLines = 1,
                                softWrap = false,
                                modifier = Modifier.padding(horizontal = 10.dp, vertical = 4.dp)
                            )
                        }
                    }
                }
            }
        }

        item { Spacer(Modifier.height(24.dp)) }
    }
}
