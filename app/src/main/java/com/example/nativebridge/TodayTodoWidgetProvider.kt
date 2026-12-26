package com.example.nativebridge

import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.view.View
import android.widget.RemoteViews
import com.example.MainActivity
import com.example.R
import com.example.data.FocusFlowRepository
import com.example.data.local.FocusFlowDatabase
import com.example.data.local.SettingsDataStore
import com.example.data.remote.FirestoreSyncRepository
import com.example.domain.StudyCalendarEngine
import com.example.model.TaskStatus
import com.google.firebase.Firebase
import com.google.firebase.auth.auth
import com.google.firebase.firestore.FirebaseFirestore
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.launch

class TodayTodoWidgetProvider : AppWidgetProvider() {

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

    override fun onReceive(context: Context, intent: Intent) {
        super.onReceive(context, intent)
        val appContext = context.applicationContext
        val mgr = AppWidgetManager.getInstance(appContext)
        when (intent.action) {
            ACTION_TOGGLE_TODO_WIDGET_ITEM -> {
                val taskId = intent.getLongExtra(EXTRA_TASK_ID, -1L)
                val subtaskId = intent.getLongExtra(EXTRA_SUBTASK_ID, -1L)
                if (taskId <= 0L) return
                val pendingResult = goAsync()
                scope.launch {
                    try {
                        val db = FocusFlowDatabase.getInstance(appContext)
                        val dao = db.dao()
                        val repo = FocusFlowRepository(dao, SettingsDataStore(appContext))
                        val tasksBefore = dao.getStudyTasksOnce()
                        val subtasksBefore = dao.getSubtasksOnce()
                        val parentTask = tasksBefore.find { it.id == taskId }

                        if (subtaskId > 0L) {
                            val targetSubtask = subtasksBefore.find {
                                it.id == subtaskId && it.taskId == taskId
                            }
                            if (targetSubtask != null) {
                                repo.toggleSubtaskDone(targetSubtask)
                            }
                        } else if (parentTask != null) {
                            repo.toggleStudyTaskDone(parentTask)
                        }

                        val updatedTask = dao.getStudyTasksOnce().find { it.id == taskId }
                        if (updatedTask != null) {
                            val updatedSubtasks = dao.getSubtasksOnce().filter { it.taskId == taskId }
                            val user = Firebase.auth.currentUser
                            if (user != null) {
                                val subjectName = updatedTask.subjectId?.let { subjectId ->
                                    dao.getSubjectsOnce().find { it.id == subjectId }?.name
                                }.orEmpty()
                                val firestore = FirebaseFirestore.getInstance(
                                    appContext.getString(R.string.firestore_database_id)
                                )
                                FirestoreSyncRepository(firestore).upsertStudyTask(
                                    user.uid,
                                    updatedTask,
                                    subjectName,
                                    updatedSubtasks
                                )
                            }
                        }

                        val ids = mgr.getAppWidgetIds(ComponentName(appContext, TodayTodoWidgetProvider::class.java))
                        updateWidgetsInternal(appContext, mgr, ids)
                    } finally {
                        pendingResult.finish()
                    }
                }
            }
            ACTION_REFRESH_TODO_WIDGET -> {
                val pendingResult = goAsync()
                scope.launch {
                    try {
                        val ids = mgr.getAppWidgetIds(ComponentName(appContext, TodayTodoWidgetProvider::class.java))
                        updateWidgetsInternal(appContext, mgr, ids)
                    } finally {
                        pendingResult.finish()
                    }
                }
            }
        }
    }

    companion object {
        const val ACTION_TOGGLE_TODO_WIDGET_ITEM = "com.example.action.TOGGLE_TODO_WIDGET_ITEM"
        const val ACTION_REFRESH_TODO_WIDGET = "com.example.action.REFRESH_TODO_WIDGET"
        const val EXTRA_TASK_ID = "extra_todo_task_id"
        const val EXTRA_SUBTASK_ID = "extra_todo_subtask_id"

        private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

        fun refreshAllWidgets(context: Context) {
            val appContext = context.applicationContext
            scope.launch {
                val mgr = AppWidgetManager.getInstance(appContext)
                val ids = mgr.getAppWidgetIds(ComponentName(appContext, TodayTodoWidgetProvider::class.java))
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
            val tasks = dao.getStudyTasksOnce()
            val todayKey = StudyCalendarEngine.todayDateKey()
            val todayLabel = StudyCalendarEngine.formatShortDateFromKey(todayKey)

            val overduePendingCount = tasks.count {
                it.status == TaskStatus.PENDING && !it.carryoverDismissed && it.effectiveDateKey() < todayKey
            }
            val todayPendingCount = tasks.count {
                it.status == TaskStatus.PENDING && it.effectiveDateKey() == todayKey
            }
            val todayDoneCount = tasks.count {
                it.status == TaskStatus.DONE && it.effectiveDateKey() == todayKey
            }

            val openIntent = Intent(context, MainActivity::class.java).apply {
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP)
                putExtra(MainActivity.EXTRA_OPEN_TODAY_TODO, true)
            }

            for (appWidgetId in appWidgetIds) {
                val views = RemoteViews(context.packageName, R.layout.widget_today_todo)

                val subtitleText = buildString {
                    append("$todayLabel · $todayPendingCount open")
                    if (todayDoneCount > 0) append(" · $todayDoneCount done")
                }
                views.setTextViewText(R.id.todo_widget_subtitle, subtitleText)

                if (overduePendingCount > 0) {
                    views.setViewVisibility(R.id.todo_widget_overdue_badge, View.VISIBLE)
                    views.setTextViewText(R.id.todo_widget_overdue_badge, "$overduePendingCount left out")
                } else {
                    views.setViewVisibility(R.id.todo_widget_overdue_badge, View.GONE)
                }

                val serviceIntent = Intent(context, TodayTodoWidgetService::class.java).apply {
                    putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, appWidgetId)
                    data = Uri.parse(toUri(Intent.URI_INTENT_SCHEME))
                }
                @Suppress("DEPRECATION")
                views.setRemoteAdapter(R.id.todo_widget_list, serviceIntent)
                views.setEmptyView(R.id.todo_widget_list, R.id.todo_widget_empty)

                val toggleTemplateIntent = Intent(context, TodayTodoWidgetProvider::class.java).apply {
                    action = ACTION_TOGGLE_TODO_WIDGET_ITEM
                    putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, appWidgetId)
                }
                val toggleTemplatePending = PendingIntent.getBroadcast(
                    context,
                    40_000 + appWidgetId,
                    toggleTemplateIntent,
                    PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_MUTABLE
                )
                views.setPendingIntentTemplate(R.id.todo_widget_list, toggleTemplatePending)

                val openPending = PendingIntent.getActivity(
                    context,
                    41_000 + appWidgetId,
                    openIntent,
                    PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
                )
                views.setOnClickPendingIntent(R.id.todo_widget_header, openPending)
                views.setOnClickPendingIntent(R.id.todo_open_btn, openPending)
                views.setOnClickPendingIntent(R.id.todo_widget_empty, openPending)

                appWidgetManager.updateAppWidget(appWidgetId, views)
                @Suppress("DEPRECATION")
                appWidgetManager.notifyAppWidgetViewDataChanged(appWidgetId, R.id.todo_widget_list)
            }
        }
    }
}
