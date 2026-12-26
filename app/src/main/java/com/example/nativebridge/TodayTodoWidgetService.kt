package com.example.nativebridge

import android.content.Context
import android.content.Intent
import android.view.View
import android.widget.RemoteViews
import android.widget.RemoteViewsService
import com.example.R
import com.example.data.local.FocusFlowDatabase
import com.example.data.local.StudyTaskEntity
import com.example.data.local.SubtaskEntity
import com.example.domain.SessionClock
import com.example.domain.StudyCalendarEngine
import com.example.model.TaskStatus
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.runBlocking

class TodayTodoWidgetService : RemoteViewsService() {
    override fun onGetViewFactory(intent: Intent): RemoteViewsFactory {
        return TodayTodoRemoteViewsFactory(applicationContext)
    }
}

private data class WidgetTodoRow(
    val task: StudyTaskEntity,
    val subtask: SubtaskEntity? = null,
    val isCarryover: Boolean,
    val todayKey: String
)

private class TodayTodoRemoteViewsFactory(
    private val context: Context
) : RemoteViewsService.RemoteViewsFactory {

    private var rows: List<WidgetTodoRow> = emptyList()

    override fun onCreate() {
        loadRows()
    }

    override fun onDataSetChanged() {
        loadRows()
    }

    override fun onDestroy() {
        rows = emptyList()
    }

    private fun loadRows() {
        val todayKey = StudyCalendarEngine.todayDateKey()
        val (tasks, subtasks) = runCatching {
            runBlocking(Dispatchers.IO) {
                val dao = FocusFlowDatabase.getInstance(context.applicationContext).dao()
                dao.getStudyTasksOnce() to dao.getSubtasksOnce()
            }
        }.getOrDefault(emptyList<StudyTaskEntity>() to emptyList())

        fun rowsFor(task: StudyTaskEntity, isCarryover: Boolean): List<WidgetTodoRow> {
            val parent = WidgetTodoRow(task = task, isCarryover = isCarryover, todayKey = todayKey)
            val children = subtasks
                .filter { it.taskId == task.id }
                .sortedBy { it.sortOrder }
                .map { subtask ->
                    WidgetTodoRow(
                        task = task,
                        subtask = subtask,
                        isCarryover = isCarryover,
                        todayKey = todayKey
                    )
                }
            return listOf(parent) + children
        }

        val carryover = tasks
            .filter {
                it.status == TaskStatus.PENDING &&
                    !it.carryoverDismissed &&
                    it.effectiveDateKey() < todayKey
            }
            .sortedWith(compareBy<StudyTaskEntity> { it.effectiveDateKey() }.thenBy { it.createdAt })
            .flatMap { rowsFor(it, true) }

        val today = tasks
            .filter { it.effectiveDateKey() == todayKey }
            .sortedWith(
                compareBy<StudyTaskEntity> { it.status == TaskStatus.DONE }
                    .thenByDescending { it.createdAt }
            )
            .flatMap { rowsFor(it, false) }

        rows = carryover + today
    }

    override fun getCount(): Int = rows.size

    override fun getViewAt(position: Int): RemoteViews {
        val item = rows.getOrNull(position) ?: return RemoteViews(context.packageName, R.layout.widget_today_todo_item)
        val subtask = item.subtask

        if (subtask != null) {
            val views = RemoteViews(context.packageName, R.layout.widget_today_todo_subtask_item)
            val checkGlyph = if (subtask.done) "☑" else "☐"
            views.setTextViewText(R.id.todo_subtask_checkbox, checkGlyph)
            views.setTextColor(
                R.id.todo_subtask_checkbox,
                if (subtask.done) 0xFF6EA8FF.toInt() else 0xFF9AA4B2.toInt()
            )
            views.setTextViewText(R.id.todo_subtask_title, subtask.title)
            views.setTextColor(
                R.id.todo_subtask_title,
                if (subtask.done) 0xFF7A8596.toInt() else 0xFFB8C2D0.toInt()
            )
            val fillInIntent = Intent().apply {
                putExtra(TodayTodoWidgetProvider.EXTRA_TASK_ID, item.task.id)
                putExtra(TodayTodoWidgetProvider.EXTRA_SUBTASK_ID, subtask.id)
            }
            // Collection templates are most reliable when the interactive child views
            // receive the fill-in intent directly (some launchers do not forward taps
            // placed only on the collection item's root container).
            views.setOnClickFillInIntent(R.id.todo_widget_subtask_row, fillInIntent)
            views.setOnClickFillInIntent(R.id.todo_subtask_checkbox, fillInIntent)
            views.setOnClickFillInIntent(R.id.todo_subtask_title, fillInIntent)
            return views
        }

        val task = item.task
        val isDone = task.status == TaskStatus.DONE
        val views = RemoteViews(context.packageName, R.layout.widget_today_todo_item)

        val checkGlyph = if (isDone) "☑" else "☐"
        val checkColor = when {
            isDone -> 0xFF6EA8FF.toInt()
            item.isCarryover -> 0xFFFF6B6B.toInt()
            else -> 0xFF9AA4B2.toInt()
        }
        views.setTextViewText(R.id.todo_item_checkbox, checkGlyph)
        views.setTextColor(R.id.todo_item_checkbox, checkColor)

        val titleColor = when {
            isDone -> 0xFF7A8596.toInt()
            item.isCarryover -> 0xFFFF8A80.toInt()
            else -> 0xFFF1F4F8.toInt()
        }
        views.setTextViewText(R.id.todo_item_title, task.title)
        views.setTextColor(R.id.todo_item_title, titleColor)

        if (item.isCarryover) {
            views.setViewVisibility(R.id.todo_item_subtitle, View.VISIBLE)
            views.setTextViewText(
                R.id.todo_item_subtitle,
                StudyCalendarEngine.formatCarryoverSubtitle(task.effectiveDateKey(), item.todayKey)
            )
        } else {
            views.setViewVisibility(R.id.todo_item_subtitle, View.GONE)
        }

        val mins = task.estimatedMinutes
        if (mins != null) {
            views.setViewVisibility(R.id.todo_item_duration, View.VISIBLE)
            views.setTextViewText(R.id.todo_item_duration, SessionClock.formatMinutesCompact(mins))
        } else {
            views.setViewVisibility(R.id.todo_item_duration, View.GONE)
        }

        val fillInIntent = Intent().apply {
            putExtra(TodayTodoWidgetProvider.EXTRA_TASK_ID, task.id)
        }
        // Attach the action to visible child controls as well as the row root so
        // checkbox taps work consistently across different Android launchers.
        views.setOnClickFillInIntent(R.id.todo_widget_row, fillInIntent)
        views.setOnClickFillInIntent(R.id.todo_item_checkbox, fillInIntent)
        views.setOnClickFillInIntent(R.id.todo_item_title, fillInIntent)
        return views
    }

    override fun getLoadingView(): RemoteViews? = null

    override fun getViewTypeCount(): Int = 2

    override fun getItemId(position: Int): Long {
        val row = rows.getOrNull(position) ?: return position.toLong()
        return row.subtask?.let { -it.id } ?: row.task.id
    }

    override fun hasStableIds(): Boolean = true
}
