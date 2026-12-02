package com.example.nativebridge

import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.RectF
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.view.View
import android.widget.RemoteViews
import android.widget.Toast
import com.example.MainActivity
import com.example.R
import com.example.data.FocusFlowRepository
import com.example.data.local.FocusFlowDatabase
import com.example.data.local.SettingsDataStore
import com.example.domain.SessionClock
import com.example.model.SessionStatus
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.launch

class MicFocusWidgetProvider : AppWidgetProvider() {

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

    override fun onReceive(context: Context, intent: Intent) {
        super.onReceive(context, intent)
        val appContext = context.applicationContext
        when (intent.action) {
            ACTION_STOP_MIC_SESSION -> {
                val pendingResult = goAsync()
                scope.launch {
                    try {
                        val dao = FocusFlowDatabase.getInstance(appContext).dao()
                        val store = SettingsDataStore(appContext)
                        val repo = FocusFlowRepository(dao, store)
                        val active = dao.getSessionsOnce().firstOrNull { it.status == SessionStatus.ACTIVE }
                        if (active != null) {
                            repo.completeSession(active.id, System.currentTimeMillis(), abandoned = false)
                            FocusTimerService.sync(appContext, false, "", "")
                            FloatingOverlayManager.hide(appContext)
                            ShieldStateBridge.updatePolicy(
                                ShieldStateBridge.policy.value.copy(
                                    sessionActive = false,
                                    sessionLabel = "",
                                    remainingLabel = "",
                                    onBreak = false
                                )
                            )
                            Handler(Looper.getMainLooper()).post {
                                Toast.makeText(appContext, "Finished ${active.label}", Toast.LENGTH_SHORT).show()
                            }
                        }
                        FocusFlowWidgetProvider.refreshAllWidgets(appContext)
                        val mgr = AppWidgetManager.getInstance(appContext)
                        val ids = mgr.getAppWidgetIds(ComponentName(appContext, MicFocusWidgetProvider::class.java))
                        updateWidgetsInternal(appContext, mgr, ids)
                    } finally {
                        pendingResult.finish()
                    }
                }
            }
            ACTION_REFRESH_MIC_WIDGET -> {
                val pendingResult = goAsync()
                scope.launch {
                    try {
                        val mgr = AppWidgetManager.getInstance(appContext)
                        val ids = mgr.getAppWidgetIds(ComponentName(appContext, MicFocusWidgetProvider::class.java))
                        updateWidgetsInternal(appContext, mgr, ids)
                    } finally {
                        pendingResult.finish()
                    }
                }
            }
        }
    }

    companion object {
        const val ACTION_STOP_MIC_SESSION = "com.example.action.STOP_MIC_WIDGET_SESSION"
        const val ACTION_REFRESH_MIC_WIDGET = "com.example.action.REFRESH_MIC_WIDGET"

        private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

        fun refreshAllWidgets(context: Context) {
            val appContext = context.applicationContext
            scope.launch {
                val mgr = AppWidgetManager.getInstance(appContext)
                val ids = mgr.getAppWidgetIds(ComponentName(appContext, MicFocusWidgetProvider::class.java))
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

            val active = dao.getSessionsOnce().firstOrNull { it.status == SessionStatus.ACTIVE }
            val activeTasks = active?.let { sess ->
                dao.getSessionTasksOnce().filter { it.sessionId == sess.id }
            }.orEmpty()
            val nowMs = System.currentTimeMillis()
            val snap = active?.let { SessionClock.computeSnapshot(it, nowMs) }

            for (appWidgetId in appWidgetIds) {
                val views = RemoteViews(context.packageName, R.layout.widget_mic_focus)

                // Clicking Mic Start launches compact floating QuickVoiceFocusActivity over home screen
                val voicePopupIntent = Intent(context, QuickVoiceFocusActivity::class.java).apply {
                    addFlags(
                        Intent.FLAG_ACTIVITY_NEW_TASK or
                            Intent.FLAG_ACTIVITY_CLEAR_TOP
                    )
                    putExtra(QuickVoiceFocusActivity.EXTRA_AUTO_LISTEN, true)
                }
                val voicePending = PendingIntent.getActivity(
                    context,
                    40_000 + appWidgetId,
                    voicePopupIntent,
                    PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
                )
                views.setOnClickPendingIntent(R.id.mic_widget_start_btn, voicePending)

                if (active != null && snap != null) {
                    val plannedMs = active.plannedDurationMinutes?.let { it * 60_000L }
                    val progress = when {
                        snap.isOnBreak -> {
                            val totalBreak = (snap.breakElapsedMs + snap.breakRemainingMs).coerceAtLeast(1L)
                            (snap.breakElapsedMs.toFloat() / totalBreak.toFloat()).coerceIn(0.03f, 1f)
                        }
                        plannedMs != null && plannedMs > 0L -> {
                            (snap.focusElapsedMs.toFloat() / plannedMs.toFloat()).coerceIn(0.03f, 1f)
                        }
                        else -> {
                            ((snap.focusElapsedMs % 3_600_000L).toFloat() / 3_600_000f).coerceIn(0.05f, 1f)
                        }
                    }

                    val activeColor = if (snap.isOnBreak) 0xFF7FD6C2.toInt() else 0xFF6EA8FF.toInt()
                    val pctText = if (plannedMs != null || snap.isOnBreak) {
                        "${(progress * 100).toInt().coerceIn(0, 100)}%"
                    } else {
                        "${(snap.focusElapsedMs / 60_000L)}m"
                    }

                    views.setImageViewBitmap(
                        R.id.mic_widget_ring,
                        renderCircularProgressBitmap(progress = progress, activeColor = activeColor)
                    )
                    views.setTextViewText(R.id.mic_widget_ring_text, pctText)
                    views.setTextColor(R.id.mic_widget_ring_text, activeColor)

                    views.setTextViewText(
                        R.id.mic_widget_badge,
                        if (snap.isOnBreak) "ON BREAK" else "FOCUSING"
                    )
                    views.setTextColor(R.id.mic_widget_badge, activeColor)

                    val doneCount = activeTasks.count { it.completed }
                    views.setTextViewText(
                        R.id.mic_widget_tasks_count,
                        if (activeTasks.isNotEmpty()) "$doneCount/${activeTasks.size} tasks" else active.mode.label
                    )

                    views.setTextViewText(R.id.mic_widget_title, active.label)
                    views.setViewVisibility(R.id.mic_widget_chronometer, View.VISIBLE)

                    val elapsedBase = SystemClock.elapsedRealtime()
                    if (snap.isOnBreak) {
                        val base = elapsedBase + snap.breakRemainingMs
                        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.N) {
                            views.setChronometerCountDown(R.id.mic_widget_chronometer, true)
                        }
                        views.setChronometer(R.id.mic_widget_chronometer, base, "%s", true)
                        views.setTextColor(R.id.mic_widget_chronometer, 0xFF7FD6C2.toInt())
                    } else if (snap.remainingMs != null) {
                        val base = elapsedBase + snap.remainingMs
                        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.N) {
                            views.setChronometerCountDown(R.id.mic_widget_chronometer, true)
                        }
                        views.setChronometer(R.id.mic_widget_chronometer, base, "%s", true)
                        views.setTextColor(R.id.mic_widget_chronometer, 0xFF6EA8FF.toInt())
                    } else {
                        val base = elapsedBase - snap.focusElapsedMs
                        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.N) {
                            views.setChronometerCountDown(R.id.mic_widget_chronometer, false)
                        }
                        views.setChronometer(R.id.mic_widget_chronometer, base, "%s", true)
                        views.setTextColor(R.id.mic_widget_chronometer, 0xFF6EA8FF.toInt())
                    }

                    val taskSummary = if (activeTasks.isNotEmpty()) {
                        activeTasks.take(2).joinToString("  •  ") {
                            val mark = if (it.completed) "✓" else "•"
                            "$mark ${it.title}"
                        }
                    } else {
                        "Voice session running on home screen"
                    }
                    views.setTextViewText(R.id.mic_widget_subtitle, taskSummary)
                    views.setTextViewText(R.id.mic_widget_start_btn, "New Mic")
                    views.setViewVisibility(R.id.mic_widget_stop_btn, View.VISIBLE)

                    val stopIntent = Intent(context, MicFocusWidgetProvider::class.java).apply {
                        action = ACTION_STOP_MIC_SESSION
                    }
                    val stopPending = PendingIntent.getBroadcast(
                        context,
                        41_000 + appWidgetId,
                        stopIntent,
                        PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
                    )
                    views.setOnClickPendingIntent(R.id.mic_widget_stop_btn, stopPending)

                    // Tapping ring opens Focus tab if user wants deeper controls
                    val openFocusIntent = Intent(context, MainActivity::class.java).apply {
                        addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP)
                        putExtra(MainActivity.EXTRA_OPEN_FOCUS, true)
                    }
                    val openPending = PendingIntent.getActivity(
                        context,
                        42_000 + appWidgetId,
                        openFocusIntent,
                        PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
                    )
                    views.setOnClickPendingIntent(R.id.mic_widget_ring_container, openPending)
                    views.setOnClickPendingIntent(R.id.mic_widget_root, voicePending)
                } else {
                    views.setImageViewBitmap(
                        R.id.mic_widget_ring,
                        renderCircularProgressBitmap(progress = 0f, activeColor = 0xFF7FD6C2.toInt())
                    )
                    views.setTextViewText(R.id.mic_widget_ring_text, "MIC")
                    views.setTextColor(R.id.mic_widget_ring_text, 0xFF7FD6C2.toInt())
                    views.setTextViewText(R.id.mic_widget_badge, "VOICE FOCUS")
                    views.setTextColor(R.id.mic_widget_badge, 0xFF7FD6C2.toInt())
                    views.setTextViewText(R.id.mic_widget_tasks_count, "Hands-free")
                    views.setTextViewText(R.id.mic_widget_title, "Speak Tasks & Start")
                    views.setViewVisibility(R.id.mic_widget_chronometer, View.GONE)
                    views.setTextViewText(R.id.mic_widget_subtitle, "Tap Mic Start, speak tasks & minutes")
                    views.setTextViewText(R.id.mic_widget_start_btn, "Mic Start")
                    views.setViewVisibility(R.id.mic_widget_stop_btn, View.GONE)

                    views.setOnClickPendingIntent(R.id.mic_widget_ring_container, voicePending)
                    views.setOnClickPendingIntent(R.id.mic_widget_root, voicePending)
                }

                appWidgetManager.updateAppWidget(appWidgetId, views)
            }
        }

        private fun renderCircularProgressBitmap(progress: Float, activeColor: Int): Bitmap {
            val sizePx = 168
            val strokePx = 15f
            val bmp = Bitmap.createBitmap(sizePx, sizePx, Bitmap.Config.ARGB_8888)
            val canvas = Canvas(bmp)
            val pad = strokePx / 2f + 4f
            val rect = RectF(pad, pad, sizePx - pad, sizePx - pad)

            val trackPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
                style = Paint.Style.STROKE
                strokeWidth = strokePx
                color = 0xFF253041.toInt()
                strokeCap = Paint.Cap.ROUND
            }
            canvas.drawArc(rect, 0f, 360f, false, trackPaint)

            if (progress > 0f) {
                val sweep = (progress.coerceIn(0f, 1f) * 360f).coerceAtLeast(8f)
                val arcPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
                    style = Paint.Style.STROKE
                    strokeWidth = strokePx
                    color = activeColor
                    strokeCap = Paint.Cap.ROUND
                }
                canvas.drawArc(rect, -90f, sweep, false, arcPaint)
            }
            return bmp
        }
    }
}
