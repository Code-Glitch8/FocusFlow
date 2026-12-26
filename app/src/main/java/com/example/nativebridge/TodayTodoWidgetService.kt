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
    val isCarryover: Boolean,
    val todayKey: String
)

private class TodayTodoRemoteViewsFactory(
    private val context: Context
) : RemoteViewsService.RemoteViewsFactory {

    private var rows: List<WidgetTodoRow> = emptyList()
    private var subtasks: List<SubtaskEntity> = emptyList()

    override fun onCreate() {
        loadRows()
    }

    override fun onDataSetChanged() {
        loadRows()
    }

    override fun onDestroy() {
        rows = emptyList()
        subtasks = emptyList()
    }

    private fun loadRows() {
        val todayKey = StudyCalendarEngine.todayDateKey()
        val (tasks, loadedSubtasks) = runCatching {
            runBlocking(Dispatchers.IO) {
                val dao = FocusFlowDatabase.getInstance(context.applicationContext).dao()
                dao.getStudyTasksOnce() to dao.getSubtasksOnce()
            }
        }.getOrDefault(emptyList<StudyTaskEntity>() to emptyList())
        subtasks = loadedSubtasks

        val carryover = tasks
            .filter {
                it.status == TaskStatus.PENDING &&
                    !it.carryoverDismissed &&
                    it.effectiveDateKey() < todayKey
            }
            .sortedWith(compareBy<StudyTaskEntity> { it.effectiveDateKey() }.thenBy { it.createdAt })
            .map { WidgetTodoRow(task = it, isCarryover = true, todayKey = todayKey) }

        val today = tasks
            .filter { it.effectiveDateKey() == todayKey }
            .sortedWith(
                compareBy<StudyTaskEntity> { it.status == TaskStatus.DONE }
                    .thenByDescending { it.createdAt }
            )
            .map { WidgetTodoRow(task = it, isCarryover = false, todayKey = todayKey) }

        rows = carryover + today
    }

    override fun getCount(): Int = rows.size

    override fun getViewAt(position: Int): RemoteViews {
        val views = RemoteViews(context.packageName, R.layout.widget_today_todo_item)
        val item = rows.getOrNull(position) ?: return views
        val task = item.task
        val isDone = task.status == TaskStatus.DONE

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

        val childLines = subtasks
            .filter { it.taskId == task.id }
            .sortedBy { it.sortOrder }
            .map { sub -> "    ${if (sub.done) "✓" else "•"} ${sub.title}" }
        val subtitleLines = buildList {
            if (item.isCarryover) {
                add(StudyCalendarEngine.formatCarryoverSubtitle(task.effectiveDateKey(), item.todayKey))
            }
            addAll(childLines)
        }
        if (subtitleLines.isNotEmpty()) {
            views.setViewVisibility(R.id.todo_item_subtitle, View.VISIBLE)
            views.setTextViewText(R.id.todo_item_subtitle, subtitleLines.joinToString("\n"))
            views.setTextColor(
                R.id.todo_item_subtitle,
                if (item.isCarryover) 0xFFFF8A80.toInt() else 0xFF9AA4B2.toInt()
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
        views.setOnClickFillInIntent(R.id.todo_widget_row, fillInIntent)
        return views
    }

    override fun getLoadingView(): RemoteViews? = null

    override fun getViewTypeCount(): Int = 1

    override fun getItemId(position: Int): Long = rows.getOrNull(position)?.task?.id ?: position.toLong()

    override fun hasStableIds(): Boolean = true
}
