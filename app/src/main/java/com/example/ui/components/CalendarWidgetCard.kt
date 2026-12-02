package com.example.ui.components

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
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.AutoAwesome
import androidx.compose.material.icons.filled.CalendarMonth
import androidx.compose.material.icons.filled.Celebration
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.School
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.example.data.local.CalendarEventEntity
import com.example.domain.StudyCalendarEngine
import java.text.DateFormat
import java.util.Calendar
import java.util.Date
import java.util.TimeZone

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun InteractiveCalendarCard(
    title: String,
    selectedDateMs: Long?,
    onSelectDateMs: (Long) -> Unit,
    calendarEvents: List<CalendarEventEntity>,
    modifier: Modifier = Modifier,
    accentColor: Color = MaterialTheme.colorScheme.primary,
    showInlineDayEvents: Boolean = true,
    allowToggleDeselect: Boolean = false,
    onDeselectDate: (() -> Unit)? = null,
    onStartStudyTaskEvent: ((CalendarEventEntity) -> Unit)? = null,
    onOpenFullCalendar: (() -> Unit)? = null
) {
    val tz = remember { TimeZone.getTimeZone("Asia/Kolkata") }
    var visibleMonthMs by remember {
        androidx.compose.runtime.mutableLongStateOf(selectedDateMs ?: System.currentTimeMillis())
    }
    androidx.compose.runtime.LaunchedEffect(selectedDateMs) {
        if (selectedDateMs != null) {
            visibleMonthMs = selectedDateMs
        }
    }
    val cal = remember(visibleMonthMs) {
        Calendar.getInstance(tz).apply { timeInMillis = visibleMonthMs }
    }
    val year = cal.get(Calendar.YEAR)
    val month = cal.get(Calendar.MONTH)
    val selectedCal = remember(selectedDateMs) {
        selectedDateMs?.let { Calendar.getInstance(tz).apply { timeInMillis = it } }
    }
    val selectedKey = remember(selectedDateMs) {
        selectedDateMs?.let { StudyCalendarEngine.dateKey(it) }
    }

    val todayCal = remember { Calendar.getInstance(tz) }
    val todayYear = todayCal.get(Calendar.YEAR)
    val todayMonth = todayCal.get(Calendar.MONTH)
    val todayDay = todayCal.get(Calendar.DAY_OF_MONTH)

    val monthFormat = android.text.format.DateFormat.format("MMMM yyyy", cal).toString()
    val dateFormatStr = selectedCal?.let {
        android.text.format.DateFormat.format("EEE, MMM d, yyyy", it).toString()
    }.orEmpty()

    val monthMarkers = remember(year, month, calendarEvents) {
        StudyCalendarEngine.getMonthDayMarkers(year, month, calendarEvents)
    }

    val selectedDayEvents = remember(selectedDateMs, calendarEvents, showInlineDayEvents) {
        if (showInlineDayEvents && selectedDateMs != null) {
            StudyCalendarEngine.buildDayDisplayEvents(selectedDateMs, calendarEvents)
        } else {
            emptyList()
        }
    }

    FocusFlowCard(
        modifier = modifier.fillMaxWidth(),
        borderColor = accentColor.copy(alpha = 0.35f)
    ) {
        // Card top title + optional open button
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
                    tint = accentColor,
                    modifier = Modifier.size(18.dp)
                )
                Spacer(Modifier.width(6.dp))
                Text(
                    text = title.uppercase(),
                    style = MaterialTheme.typography.labelSmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }
            if (onOpenFullCalendar != null) {
                TextButton(
                    onClick = onOpenFullCalendar,
                    modifier = Modifier.testTag("home_calendar_widget_open")
                ) {
                    Text("Full planner", maxLines = 1, softWrap = false)
                }
            }
        }

        // Month switcher
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween
        ) {
            IconButton(
                onClick = {
                    val c = Calendar.getInstance(tz).apply {
                        timeInMillis = visibleMonthMs
                        add(Calendar.MONTH, -1)
                    }
                    visibleMonthMs = c.timeInMillis
                    if (!allowToggleDeselect) {
                        onSelectDateMs(c.timeInMillis)
                    }
                },
                modifier = Modifier.size(48.dp)
            ) {
                Icon(Icons.AutoMirrored.Filled.KeyboardArrowLeft, contentDescription = "Previous month")
            }
            Text(
                text = monthFormat,
                style = MaterialTheme.typography.titleMedium,
                fontWeight = FontWeight.Bold,
                maxLines = 1,
                softWrap = false
            )
            IconButton(
                onClick = {
                    val c = Calendar.getInstance(tz).apply {
                        timeInMillis = visibleMonthMs
                        add(Calendar.MONTH, 1)
                    }
                    visibleMonthMs = c.timeInMillis
                    if (!allowToggleDeselect) {
                        onSelectDateMs(c.timeInMillis)
                    }
                },
                modifier = Modifier.size(48.dp)
            ) {
                Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, contentDescription = "Next month")
            }
        }

        // Legend pills
        FlowRow(
            modifier = Modifier.fillMaxWidth().padding(bottom = 8.dp),
            horizontalArrangement = Arrangement.spacedBy(12.dp),
            verticalArrangement = Arrangement.spacedBy(4.dp)
        ) {
            LegendDot(color = MaterialTheme.colorScheme.primary, label = "Study / PYQs")
            LegendDot(color = MaterialTheme.colorScheme.tertiary, label = "Holiday / Off")
            LegendDot(color = MaterialTheme.colorScheme.secondary, label = "School / PW")
        }

        // Weekday headers
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceAround) {
            listOf("Su", "Mo", "Tu", "We", "Th", "Fr", "Sa").forEach { d ->
                Text(
                    text = d,
                    style = MaterialTheme.typography.labelSmall,
                    fontWeight = FontWeight.Bold,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    maxLines = 1,
                    softWrap = false
                )
            }
        }

        Spacer(Modifier.height(6.dp))

        // Month day cells
        val gridCal = Calendar.getInstance(tz).apply {
            timeInMillis = visibleMonthMs
            set(Calendar.DAY_OF_MONTH, 1)
        }
        val firstDayOfWeek = gridCal.get(Calendar.DAY_OF_WEEK) - 1
        val maxDays = gridCal.getActualMaximum(Calendar.DAY_OF_MONTH)
        val totalCells = ((firstDayOfWeek + maxDays + 6) / 7) * 7
        val dayCellList = (0 until totalCells).map { cellIdx ->
            val dayNum = cellIdx - firstDayOfWeek + 1
            if (dayNum in 1..maxDays) dayNum else null
        }

        dayCellList.chunked(7).forEach { weekDays ->
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceAround) {
                weekDays.forEach { dNum ->
                    if (dNum != null) {
                        val cellCal = Calendar.getInstance(tz).apply {
                            timeInMillis = visibleMonthMs
                            set(Calendar.DAY_OF_MONTH, dNum)
                        }
                        val cellMs = cellCal.timeInMillis
                        val cellKey = StudyCalendarEngine.dateKey(cellMs)
                        val isSelected = selectedKey != null && cellKey == selectedKey
                        val isToday = dNum == todayDay && month == todayMonth && year == todayYear
                        val marker = monthMarkers[dNum]
                        val hasStudy = marker?.hasStudyTasks == true
                        val isHoliday = marker?.isHolidayOrOff == true

                        Column(
                            modifier = Modifier
                                .size(width = 42.dp, height = 46.dp)
                                .clip(RoundedCornerShape(10.dp))
                                .background(
                                    when {
                                        isSelected -> MaterialTheme.colorScheme.primary
                                        isHoliday -> MaterialTheme.colorScheme.tertiaryContainer.copy(alpha = 0.28f)
                                        else -> Color.Transparent
                                    }
                                )
                                .then(
                                    if (isToday && !isSelected) {
                                        Modifier.border(1.5.dp, MaterialTheme.colorScheme.primary, RoundedCornerShape(10.dp))
                                    } else {
                                        Modifier
                                    }
                                )
                                .clickable {
                                    if (allowToggleDeselect && isSelected && onDeselectDate != null) {
                                        onDeselectDate()
                                    } else {
                                        onSelectDateMs(cellMs)
                                    }
                                },
                            horizontalAlignment = Alignment.CenterHorizontally,
                            verticalArrangement = Arrangement.Center
                        ) {
                            Text(
                                text = dNum.toString(),
                                style = MaterialTheme.typography.bodyMedium,
                                fontSize = 13.sp,
                                color = when {
                                    isSelected -> MaterialTheme.colorScheme.onPrimary
                                    isHoliday -> MaterialTheme.colorScheme.tertiary
                                    else -> MaterialTheme.colorScheme.onSurface
                                },
                                fontWeight = if (isSelected || isToday || isHoliday) FontWeight.Bold else FontWeight.Normal,
                                maxLines = 1,
                                softWrap = false
                            )
                            Spacer(Modifier.height(2.dp))
                            Row(
                                horizontalArrangement = Arrangement.spacedBy(3.dp),
                                verticalAlignment = Alignment.CenterVertically,
                                modifier = Modifier.height(6.dp)
                            ) {
                                if (hasStudy) {
                                    Box(
                                        modifier = Modifier
                                            .size(5.dp)
                                            .clip(CircleShape)
                                            .background(
                                                if (isSelected) MaterialTheme.colorScheme.onPrimary
                                                else MaterialTheme.colorScheme.primary
                                            )
                                    )
                                }
                                if (isHoliday) {
                                    Box(
                                        modifier = Modifier
                                            .size(5.dp)
                                            .clip(CircleShape)
                                            .background(
                                                if (isSelected) MaterialTheme.colorScheme.onPrimary
                                                else MaterialTheme.colorScheme.tertiary
                                            )
                                    )
                                }
                            }
                        }
                    } else {
                        Box(modifier = Modifier.size(width = 42.dp, height = 46.dp))
                    }
                }
            }
            Spacer(Modifier.height(2.dp))
        }

        // Inline selected day summary + all tasks/PYQs/holidays/buffers on that day
        if (showInlineDayEvents && selectedDateMs != null) {
            Spacer(Modifier.height(10.dp))
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.4f),
                border = BorderStroke(1.dp, MaterialTheme.colorScheme.outlineVariant)
            ) {
                Column(
                    modifier = Modifier.fillMaxWidth().padding(12.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Text(
                        text = dateFormatStr,
                        style = MaterialTheme.typography.titleSmall,
                        fontWeight = FontWeight.Bold
                    )
                    if (selectedDayEvents.isEmpty()) {
                        Text(
                            text = "Free day — no classes or scheduled study blocks.",
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                    } else {
                        selectedDayEvents.forEach { ev ->
                            val isHoliday = ev.eventType == StudyCalendarEngine.EVENT_TYPE_NATIONAL_HOLIDAY ||
                                ev.eventType == StudyCalendarEngine.EVENT_TYPE_WEEKLY_HOLIDAY ||
                                ev.eventType == StudyCalendarEngine.EVENT_TYPE_HOLIDAY
                            val isProtected = ev.eventType == StudyCalendarEngine.EVENT_TYPE_PW_CLASS ||
                                ev.eventType == StudyCalendarEngine.EVENT_TYPE_SCHOOL_CLASS ||
                                ev.eventType == StudyCalendarEngine.EVENT_TYPE_BUFFER

                            val subLabel = when {
                                isHoliday -> ev.description
                                else -> {
                                    val tStart = DateFormat.getTimeInstance(DateFormat.SHORT).format(Date(ev.startDateTime))
                                    val tEnd = DateFormat.getTimeInstance(DateFormat.SHORT).format(Date(ev.endDateTime))
                                    "$tStart – $tEnd · ${ev.durationMinutes}m"
                                }
                            }

                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                verticalAlignment = Alignment.CenterVertically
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
                                    modifier = Modifier.size(18.dp)
                                )
                                Spacer(Modifier.width(8.dp))
                                Column(modifier = Modifier.weight(1f)) {
                                    Text(
                                        text = ev.title,
                                        style = MaterialTheme.typography.bodyMedium,
                                        fontWeight = FontWeight.SemiBold,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                    Text(
                                        text = subLabel,
                                        style = MaterialTheme.typography.bodySmall,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                }
                                if (!isHoliday && !isProtected && onStartStudyTaskEvent != null) {
                                    Spacer(Modifier.width(6.dp))
                                    Button(
                                        onClick = { onStartStudyTaskEvent(ev) },
                                        contentPadding = PaddingValues(horizontal = 10.dp, vertical = 0.dp),
                                        modifier = Modifier.height(34.dp),
                                        shape = RoundedCornerShape(8.dp)
                                    ) {
                                        Icon(Icons.Filled.PlayArrow, contentDescription = null, modifier = Modifier.size(14.dp))
                                        Spacer(Modifier.width(4.dp))
                                        Text("Start", style = MaterialTheme.typography.labelSmall, maxLines = 1, softWrap = false)
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun LegendDot(color: Color, label: String) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Box(
            modifier = Modifier
                .size(7.dp)
                .clip(CircleShape)
                .background(color)
        )
        Spacer(Modifier.width(4.dp))
        Text(
            text = label,
            style = MaterialTheme.typography.labelSmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            maxLines = 1,
            softWrap = false
        )
    }
}
