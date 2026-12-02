package com.example.nativebridge

import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.os.Bundle
import android.view.View
import android.widget.RemoteViews
import com.example.MainActivity
import com.example.R
import com.example.data.FocusFlowRepository
import com.example.data.local.FocusFlowDatabase
import com.example.data.local.SettingsDataStore
import com.example.domain.StudyCalendarEngine
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.launch
import java.text.DateFormat
import java.util.Calendar
import java.util.Date
import java.util.Locale
import java.util.TimeZone

class StudyCalendarWidgetProvider : AppWidgetProvider() {

    override fun onUpdate(context: Context, appWidgetManager: AppWidgetManager, appWidgetIds: IntArray) {
        val pendingResult = goAsync()
        scope.launch {
            try {
                updateWidgetsInternal(context.applicationContext, appWidgetManager, appWidgetIds)
            } finally {
                pendingResult.finish()
            }
        }
    }

    override fun onAppWidgetOptionsChanged(
        context: Context,
        appWidgetManager: AppWidgetManager,
        appWidgetId: Int,
        newOptions: Bundle
    ) {
        super.onAppWidgetOptionsChanged(context, appWidgetManager, appWidgetId, newOptions)
        val pendingResult = goAsync()
        scope.launch {
            try {
                updateWidgetsInternal(context.applicationContext, appWidgetManager, intArrayOf(appWidgetId))
            } finally {
                pendingResult.finish()
            }
        }
    }

    override fun onDeleted(context: Context, appWidgetIds: IntArray) {
        val prefs = context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
        val ed = prefs.edit()
        appWidgetIds.forEach { id ->
            ed.remove(keySelectedMs(id))
            ed.remove(keyMonthYear(id))
            ed.remove(keyMonthZero(id))
        }
        ed.apply()
    }

    override fun onReceive(context: Context, intent: Intent) {
        super.onReceive(context, intent)
        val appContext = context.applicationContext
        val prefs = appContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
        val tz = TimeZone.getTimeZone("Asia/Kolkata")
        val mgr = AppWidgetManager.getInstance(appContext)
        val appWidgetId = intent.getIntExtra(
            AppWidgetManager.EXTRA_APPWIDGET_ID,
            AppWidgetManager.INVALID_APPWIDGET_ID
        )

        when (intent.action) {
            ACTION_CAL_PREV_MONTH, ACTION_CAL_NEXT_MONTH -> {
                if (appWidgetId == AppWidgetManager.INVALID_APPWIDGET_ID) return
                val delta = if (intent.action == ACTION_CAL_NEXT_MONTH) 1 else -1
                val curCal = getDisplayedMonthCalendar(prefs, appWidgetId, tz)
                curCal.add(Calendar.MONTH, delta)
                prefs.edit()
                    .putInt(keyMonthYear(appWidgetId), curCal.get(Calendar.YEAR))
                    .putInt(keyMonthZero(appWidgetId), curCal.get(Calendar.MONTH))
                    .putLong(keySelectedMs(appWidgetId), NO_SELECTED_DATE)
                    .apply()
                refreshSingle(appContext, mgr, appWidgetId)
            }
            ACTION_CAL_TODAY -> {
                if (appWidgetId == AppWidgetManager.INVALID_APPWIDGET_ID) return
                val todayCal = Calendar.getInstance(tz)
                val todayStart = StudyCalendarEngine.startOfDayMillis(todayCal.timeInMillis)
                val prevSelected = prefs.getLong(keySelectedMs(appWidgetId), NO_SELECTED_DATE)
                val nextSelected = if (prevSelected > 0L && StudyCalendarEngine.dateKey(prevSelected) == StudyCalendarEngine.dateKey(todayStart)) {
                    NO_SELECTED_DATE
                } else {
                    todayStart
                }
                prefs.edit()
                    .putInt(keyMonthYear(appWidgetId), todayCal.get(Calendar.YEAR))
                    .putInt(keyMonthZero(appWidgetId), todayCal.get(Calendar.MONTH))
                    .putLong(keySelectedMs(appWidgetId), nextSelected)
                    .apply()
                refreshSingle(appContext, mgr, appWidgetId)
            }
            ACTION_CAL_SELECT_DAY -> {
                if (appWidgetId == AppWidgetManager.INVALID_APPWIDGET_ID) return
                val dayMs = intent.getLongExtra(EXTRA_DAY_MS, -1L)
                if (dayMs > 0L) {
                    val cal = Calendar.getInstance(tz).apply { timeInMillis = dayMs }
                    val clickedStart = StudyCalendarEngine.startOfDayMillis(dayMs)
                    val prevSelected = prefs.getLong(keySelectedMs(appWidgetId), NO_SELECTED_DATE)
                    val isSameDate = prevSelected > 0L &&
                        StudyCalendarEngine.dateKey(prevSelected) == StudyCalendarEngine.dateKey(clickedStart)
                    val nextSelected = if (isSameDate) NO_SELECTED_DATE else clickedStart

                    prefs.edit()
                        .putInt(keyMonthYear(appWidgetId), cal.get(Calendar.YEAR))
                        .putInt(keyMonthZero(appWidgetId), cal.get(Calendar.MONTH))
                        .putLong(keySelectedMs(appWidgetId), nextSelected)
                        .apply()
                    refreshSingle(appContext, mgr, appWidgetId)
                }
            }
            ACTION_CAL_REFRESH -> {
                val pendingResult = goAsync()
                scope.launch {
                    try {
                        val ids = mgr.getAppWidgetIds(ComponentName(appContext, StudyCalendarWidgetProvider::class.java))
                        updateWidgetsInternal(appContext, mgr, ids)
                    } finally {
                        pendingResult.finish()
                    }
                }
            }
        }
    }

    private fun refreshSingle(context: Context, mgr: AppWidgetManager, appWidgetId: Int) {
        val pendingResult = goAsync()
        scope.launch {
            try {
                updateWidgetsInternal(context, mgr, intArrayOf(appWidgetId))
            } finally {
                pendingResult.finish()
            }
        }
    }

    companion object {
        private const val PREFS_NAME = "focusflow_cal_widget_prefs"
        private const val NO_SELECTED_DATE = -1L
        const val ACTION_CAL_PREV_MONTH = "com.example.action.CAL_WIDGET_PREV_MONTH"
        const val ACTION_CAL_NEXT_MONTH = "com.example.action.CAL_WIDGET_NEXT_MONTH"
        const val ACTION_CAL_TODAY = "com.example.action.CAL_WIDGET_TODAY"
        const val ACTION_CAL_SELECT_DAY = "com.example.action.CAL_WIDGET_SELECT_DAY"
        const val ACTION_CAL_REFRESH = "com.example.action.CAL_WIDGET_REFRESH"
        const val EXTRA_DAY_MS = "extra_day_ms"

        private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

        private fun keySelectedMs(id: Int) = "cal_sel_ms_$id"
        private fun keyMonthYear(id: Int) = "cal_year_$id"
        private fun keyMonthZero(id: Int) = "cal_month_$id"

        private val CELL_IDS = intArrayOf(
            R.id.cal_cell_0, R.id.cal_cell_1, R.id.cal_cell_2, R.id.cal_cell_3, R.id.cal_cell_4, R.id.cal_cell_5, R.id.cal_cell_6,
            R.id.cal_cell_7, R.id.cal_cell_8, R.id.cal_cell_9, R.id.cal_cell_10, R.id.cal_cell_11, R.id.cal_cell_12, R.id.cal_cell_13,
            R.id.cal_cell_14, R.id.cal_cell_15, R.id.cal_cell_16, R.id.cal_cell_17, R.id.cal_cell_18, R.id.cal_cell_19, R.id.cal_cell_20,
            R.id.cal_cell_21, R.id.cal_cell_22, R.id.cal_cell_23, R.id.cal_cell_24, R.id.cal_cell_25, R.id.cal_cell_26, R.id.cal_cell_27,
            R.id.cal_cell_28, R.id.cal_cell_29, R.id.cal_cell_30, R.id.cal_cell_31, R.id.cal_cell_32, R.id.cal_cell_33, R.id.cal_cell_34,
            R.id.cal_cell_35, R.id.cal_cell_36, R.id.cal_cell_37, R.id.cal_cell_38, R.id.cal_cell_39, R.id.cal_cell_40, R.id.cal_cell_41
        )

        private val ROW_IDS = intArrayOf(
            R.id.cal_row_0, R.id.cal_row_1, R.id.cal_row_2, R.id.cal_row_3, R.id.cal_row_4, R.id.cal_row_5
        )

        private fun getDisplayedMonthCalendar(
            prefs: android.content.SharedPreferences,
            appWidgetId: Int,
            tz: TimeZone
        ): Calendar {
            val nowCal = Calendar.getInstance(tz)
            val yr = prefs.getInt(keyMonthYear(appWidgetId), nowCal.get(Calendar.YEAR))
            val mo = prefs.getInt(keyMonthZero(appWidgetId), nowCal.get(Calendar.MONTH))
            return Calendar.getInstance(tz).apply {
                set(Calendar.YEAR, yr)
                set(Calendar.MONTH, mo)
                set(Calendar.DAY_OF_MONTH, 1)
                set(Calendar.HOUR_OF_DAY, 0)
                set(Calendar.MINUTE, 0)
                set(Calendar.SECOND, 0)
                set(Calendar.MILLISECOND, 0)
            }
        }

        fun refreshAllWidgets(context: Context) {
            val appContext = context.applicationContext
            scope.launch {
                val mgr = AppWidgetManager.getInstance(appContext)
                val ids = mgr.getAppWidgetIds(ComponentName(appContext, StudyCalendarWidgetProvider::class.java))
                if (ids.isNotEmpty()) {
                    updateWidgetsInternal(appContext, mgr, ids)
                }
            }
        }

        suspend fun updateWidgetsInternal(
            context: Context,
            appWidgetManager: AppWidgetManager,
            appWidgetIds: IntArray
        ) {
            if (appWidgetIds.isEmpty()) return
            val dao = FocusFlowDatabase.getInstance(context).dao()
            val store = SettingsDataStore(context)
            val repo = FocusFlowRepository(dao, store)
            repo.ensureSeeded()

            val persistedEvents = dao.getCalendarEventsOnce()
            val prefs = context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
            val tz = TimeZone.getTimeZone("Asia/Kolkata")
            val todayCal = Calendar.getInstance(tz)
            val todayYear = todayCal.get(Calendar.YEAR)
            val todayMonth = todayCal.get(Calendar.MONTH)
            val todayDay = todayCal.get(Calendar.DAY_OF_MONTH)

            for (appWidgetId in appWidgetIds) {
                val views = RemoteViews(context.packageName, R.layout.widget_study_calendar)

                val monthCal = getDisplayedMonthCalendar(prefs, appWidgetId, tz)
                val displayYear = monthCal.get(Calendar.YEAR)
                val displayMonth = monthCal.get(Calendar.MONTH)

                val selectedMs = prefs.getLong(keySelectedMs(appWidgetId), NO_SELECTED_DATE)
                val hasExpandedSelection = selectedMs > 0L
                val selectedCal = if (hasExpandedSelection) {
                    Calendar.getInstance(tz).apply { timeInMillis = selectedMs }
                } else null
                val selectedKey = if (hasExpandedSelection) {
                    StudyCalendarEngine.dateKey(selectedMs)
                } else null

                val monthTitle = android.text.format.DateFormat.format("MMMM yyyy", monthCal).toString()
                views.setTextViewText(R.id.cal_widget_month_title, monthTitle)

                // Month navigation PendingIntents
                views.setOnClickPendingIntent(
                    R.id.cal_widget_prev_btn,
                    broadcastPending(context, appWidgetId, 20_000 + appWidgetId, ACTION_CAL_PREV_MONTH)
                )
                views.setOnClickPendingIntent(
                    R.id.cal_widget_next_btn,
                    broadcastPending(context, appWidgetId, 21_000 + appWidgetId, ACTION_CAL_NEXT_MONTH)
                )
                views.setOnClickPendingIntent(
                    R.id.cal_widget_today_btn,
                    broadcastPending(context, appWidgetId, 22_000 + appWidgetId, ACTION_CAL_TODAY)
                )

                // Open full Planner inside MainActivity
                val openPlannerIntent = Intent(context, MainActivity::class.java).apply {
                    addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP)
                    putExtra(MainActivity.EXTRA_OPEN_CALENDAR, true)
                }
                val openPlannerPending = PendingIntent.getActivity(
                    context,
                    23_000 + appWidgetId,
                    openPlannerIntent,
                    PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
                )
                views.setOnClickPendingIntent(R.id.cal_open_planner_btn, openPlannerPending)

                // Render 6x7 day cells; Full 4x4 uses roomy 11.5sp font, Split half view uses compact 9.5sp
                val cellTextSp = if (hasExpandedSelection) 9.5f else 11.5f
                val markers = StudyCalendarEngine.getMonthDayMarkers(displayYear, displayMonth, persistedEvents)
                val firstDayOffset = monthCal.get(Calendar.DAY_OF_WEEK) - 1 // Sunday=0
                val maxDays = monthCal.getActualMaximum(Calendar.DAY_OF_MONTH)
                val showSixthRow = (firstDayOffset + maxDays) > 35
                views.setViewVisibility(ROW_IDS[5], if (showSixthRow) View.VISIBLE else View.GONE)

                for (cellIdx in 0 until 42) {
                    val cellViewId = CELL_IDS[cellIdx]
                    val dayNum = cellIdx - firstDayOffset + 1
                    if (dayNum !in 1..maxDays) {
                        views.setTextViewText(cellViewId, "")
                        views.setInt(cellViewId, "setBackgroundResource", 0)
                        views.setOnClickPendingIntent(cellViewId, null)
                        continue
                    }

                    val cellCal = (monthCal.clone() as Calendar).apply { set(Calendar.DAY_OF_MONTH, dayNum) }
                    val cellMs = StudyCalendarEngine.startOfDayMillis(cellCal.timeInMillis)
                    val cellKey = StudyCalendarEngine.dateKey(cellMs)
                    val marker = markers[dayNum]

                    val isSelected = selectedKey != null && cellKey == selectedKey
                    val isToday = displayYear == todayYear && displayMonth == todayMonth && dayNum == todayDay
                    val isHoliday = marker?.isHolidayOrOff == true
                    val hasStudy = marker?.hasStudyTasks == true

                    val dotLine = when {
                        hasStudy && isHoliday -> "•★"
                        hasStudy -> "•"
                        isHoliday -> "★"
                        else -> ""
                    }
                    val cellLabel = if (dotLine.isNotEmpty()) "$dayNum\n$dotLine" else "$dayNum"
                    views.setTextViewText(cellViewId, cellLabel)
                    views.setTextViewTextSize(cellViewId, android.util.TypedValue.COMPLEX_UNIT_SP, cellTextSp)

                    val bgRes = when {
                        isSelected -> R.drawable.widget_cal_cell_selected
                        isToday -> R.drawable.widget_cal_cell_today
                        isHoliday -> R.drawable.widget_cal_cell_holiday
                        hasStudy -> R.drawable.widget_cal_cell_study
                        else -> 0
                    }
                    views.setInt(cellViewId, "setBackgroundResource", bgRes)

                    val textColor = when {
                        isSelected -> 0xFF0E1116.toInt()
                        isHoliday -> 0xFFFFB4C8.toInt()
                        hasStudy -> 0xFF8EC5FF.toInt()
                        isToday -> 0xFF6EA8FF.toInt()
                        else -> 0xFFE6ECF5.toInt()
                    }
                    views.setTextColor(cellViewId, textColor)

                    val selectIntent = Intent(context, StudyCalendarWidgetProvider::class.java).apply {
                        action = ACTION_CAL_SELECT_DAY
                        putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, appWidgetId)
                        putExtra(EXTRA_DAY_MS, cellMs)
                    }
                    val reqCode = 30_000 + appWidgetId * 100 + cellIdx
                    val selectPending = PendingIntent.getBroadcast(
                        context,
                        reqCode,
                        selectIntent,
                        PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
                    )
                    views.setOnClickPendingIntent(cellViewId, selectPending)
                }

                // Toggle between Full 4x4 calendar (details GONE) and Split half-calendar + half-plans (details VISIBLE)
                if (!hasExpandedSelection || selectedCal == null) {
                    views.setViewVisibility(R.id.cal_details_container, View.GONE)
                } else {
                    views.setViewVisibility(R.id.cal_details_container, View.VISIBLE)
                    val dayStatus = StudyCalendarEngine.inspectDay(selectedMs, persistedEvents)
                    val dayEvents = StudyCalendarEngine.buildDayDisplayEvents(selectedMs, persistedEvents)

                    val selectedDateStr = android.text.format.DateFormat.format("EEE, MMM d", selectedCal).toString()
                    views.setTextViewText(R.id.cal_selected_date_label, selectedDateStr)

                    val statusText = when {
                        dayStatus.indianHolidayName != null -> "${dayStatus.indianHolidayName} · Free"
                        dayStatus.isUserOffDay -> "Declared Off · Free"
                        dayStatus.isSunday -> "Sunday · Free Day"
                        dayStatus.hasSchoolProtection && dayStatus.hasPwProtection -> "School + PW + Buffers"
                        dayStatus.hasPwProtection -> "PW 4–8:30p + Buffers"
                        else -> "Free Day"
                    }
                    views.setTextViewText(R.id.cal_selected_status_badge, statusText)
                    views.setTextColor(
                        R.id.cal_selected_status_badge,
                        if (dayStatus.isFreeHoliday || dayStatus.isSunday) 0xFFFFB4C8.toInt() else 0xFF9AA4B2.toInt()
                    )

                    val timeFmt = DateFormat.getTimeInstance(DateFormat.SHORT, Locale.getDefault())
                    // Prioritize Holidays and User Study/PYQ tasks first so they're always visible in the half panel
                    val prioritized = dayEvents.sortedWith(
                        compareBy<com.example.data.local.CalendarEventEntity> { ev ->
                            when (ev.eventType) {
                                StudyCalendarEngine.EVENT_TYPE_NATIONAL_HOLIDAY,
                                StudyCalendarEngine.EVENT_TYPE_HOLIDAY -> 0
                                StudyCalendarEngine.EVENT_TYPE_STUDY, "REVISION", "OTHER" -> 1
                                StudyCalendarEngine.EVENT_TYPE_SCHOOL_CLASS,
                                StudyCalendarEngine.EVENT_TYPE_PW_CLASS -> 2
                                else -> 3 // Rest buffers
                            }
                        }.thenBy { it.startDateTime }
                    )

                    val eventsBody = if (prioritized.isEmpty()) {
                        "Free day — no classes or scheduled study tasks."
                    } else {
                        prioritized.take(7).joinToString("\n") { ev ->
                            val isHoliday = ev.eventType == StudyCalendarEngine.EVENT_TYPE_NATIONAL_HOLIDAY ||
                                ev.eventType == StudyCalendarEngine.EVENT_TYPE_HOLIDAY
                            val isProtected = ev.eventType == StudyCalendarEngine.EVENT_TYPE_PW_CLASS ||
                                ev.eventType == StudyCalendarEngine.EVENT_TYPE_SCHOOL_CLASS ||
                                ev.eventType == StudyCalendarEngine.EVENT_TYPE_BUFFER
                            when {
                                isHoliday -> "★ ${ev.title} — All day free"
                                isProtected -> {
                                    val s = timeFmt.format(Date(ev.startDateTime))
                                    val e = timeFmt.format(Date(ev.endDateTime))
                                    "▪ ${ev.title.replace(" (Protected)", "")} · $s–$e"
                                }
                                else -> {
                                    val s = timeFmt.format(Date(ev.startDateTime))
                                    "• ${ev.title} ($s · ${ev.durationMinutes}m)"
                                }
                            }
                        }
                    }
                    views.setTextViewText(R.id.cal_selected_events_list, eventsBody)
                }

                appWidgetManager.updateAppWidget(appWidgetId, views)
            }
        }

        private fun broadcastPending(
            context: Context,
            appWidgetId: Int,
            requestCode: Int,
            actionName: String
        ): PendingIntent {
            val intent = Intent(context, StudyCalendarWidgetProvider::class.java).apply {
                action = actionName
                putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, appWidgetId)
            }
            return PendingIntent.getBroadcast(
                context,
                requestCode,
                intent,
                PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
            )
        }
    }
}
