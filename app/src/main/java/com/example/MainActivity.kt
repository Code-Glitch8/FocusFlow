package com.example

import android.content.Intent
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.example.ai.configureAppCheck
import com.example.nativebridge.FloatingOverlayManager
import com.example.nativebridge.FocusFlowWidgetProvider
import com.example.nativebridge.MicFocusWidgetProvider
import com.example.nativebridge.ShieldStateBridge
import com.example.nativebridge.StudyCalendarWidgetProvider
import com.example.nativebridge.TodayTodoWidgetProvider
import com.example.ui.FocusFlowRoot
import com.example.ui.TopTab

class MainActivity : ComponentActivity() {

    private var pendingInitialTab by mutableStateOf<TopTab?>(null)
    private var pendingOpenTodayTodo by mutableStateOf(false)

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        // Configure Firebase App Check before any UI, ViewModels, or Firebase calls.
        configureAppCheck(this, intent)

        handleIntentTarget(intent)

        enableEdgeToEdge()
        setContent {
            FocusFlowRoot(
                initialTab = pendingInitialTab,
                openTodayTodos = pendingOpenTodayTodo,
                onConsumeInitialTab = {
                    pendingInitialTab = null
                    pendingOpenTodayTodo = false
                }
            )
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        handleIntentTarget(intent)
    }

    override fun onStart() {
        super.onStart()
        ShieldStateBridge.setAppInForeground(true)
        FloatingOverlayManager.hide(this)
    }

    override fun onStop() {
        super.onStop()
        ShieldStateBridge.setAppInForeground(false)
        FloatingOverlayManager.sync(this)
        FocusFlowWidgetProvider.refreshAllWidgets(this)
        MicFocusWidgetProvider.refreshAllWidgets(this)
        StudyCalendarWidgetProvider.refreshAllWidgets(this)
        TodayTodoWidgetProvider.refreshAllWidgets(this)
    }

    private fun handleIntentTarget(intent: Intent?) {
        when {
            intent?.getBooleanExtra(EXTRA_OPEN_TODAY_TODO, false) == true -> {
                intent.removeExtra(EXTRA_OPEN_TODAY_TODO)
                pendingOpenTodayTodo = true
                pendingInitialTab = TopTab.TASKS
            }
            intent?.getBooleanExtra(EXTRA_OPEN_FOCUS, false) == true -> {
                intent.removeExtra(EXTRA_OPEN_FOCUS)
                pendingOpenTodayTodo = false
                pendingInitialTab = TopTab.FOCUS
            }
            intent?.getBooleanExtra(EXTRA_OPEN_CALENDAR, false) == true -> {
                intent.removeExtra(EXTRA_OPEN_CALENDAR)
                pendingOpenTodayTodo = false
                pendingInitialTab = TopTab.CALENDAR
            }
        }
    }

    companion object {
        const val EXTRA_OPEN_FOCUS = "extra_open_focus"
        const val EXTRA_OPEN_CALENDAR = "extra_open_calendar"
        const val EXTRA_OPEN_TODAY_TODO = "extra_open_today_todo"
    }
}
