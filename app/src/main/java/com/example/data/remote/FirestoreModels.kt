package com.example.data.remote

import androidx.annotation.Keep
import com.google.firebase.Timestamp
import com.google.firebase.firestore.DocumentId
import com.google.firebase.firestore.IgnoreExtraProperties
import com.google.firebase.firestore.ServerTimestamp

@Keep
@IgnoreExtraProperties
data class UserProfileDoc(
    @DocumentId val id: String = "",
    val userId: String = "",
    val displayName: String = "",
    val email: String? = null,
    val photoUrl: String? = null,
    @ServerTimestamp val lastSyncedAt: Timestamp? = null,
    @ServerTimestamp val createdAt: Timestamp? = null,
    @ServerTimestamp val updatedAt: Timestamp? = null
)

@Keep
@IgnoreExtraProperties
data class CloudStudyTask(
    @DocumentId val id: String = "",
    val localId: Long = 0L,
    val title: String = "",
    val subjectName: String = "",
    val estimatedMinutes: Long? = null,
    val scheduledDateKey: String = "",
    val carryoverDismissed: Boolean = false,
    val subtasks: List<Map<String, Any?>> = emptyList(),
    val completedAtMs: Long? = null,
    val status: String = "PENDING",
    val origin: String = "MANUAL",
    @ServerTimestamp val createdAt: Timestamp? = null,
    @ServerTimestamp val updatedAt: Timestamp? = null
)

@Keep
@IgnoreExtraProperties
data class CloudFocusSession(
    @DocumentId val id: String = "",
    val localId: Long = 0L,
    val label: String = "",
    val mode: String = "TIMED",
    val status: String = "ACTIVE",
    val plannedDurationMinutes: Long? = null,
    val startedAtMs: Long = 0L,
    val endedAtMs: Long? = null,
    val breakMsCompleted: Long = 0L,
    val strictMode: Boolean = true,
    val sourceDeviceId: String? = null,
    val summaryText: String? = null,
    val summaryProvider: String? = null,
    val sessionTasks: List<Map<String, Any?>> = emptyList(),
    @ServerTimestamp val createdAt: Timestamp? = null,
    @ServerTimestamp val updatedAt: Timestamp? = null
)

@Keep
@IgnoreExtraProperties
data class CloudCalendarEvent(
    @DocumentId val id: String = "",
    val localId: Long = 0L,
    val title: String = "",
    val description: String = "",
    val eventType: String = "STUDY",
    val startDateTime: Long = 0L,
    val endDateTime: Long = 0L,
    val durationMinutes: Long = 30L,
    val status: String = "PENDING",
    @ServerTimestamp val createdAt: Timestamp? = null,
    @ServerTimestamp val updatedAt: Timestamp? = null
)

@Keep
@IgnoreExtraProperties
data class CloudStudyGoal(
    @DocumentId val id: String = "",
    val localId: Long = 0L,
    val title: String = "",
    val totalTarget: Long = 100L,
    val completedTarget: Long = 0L,
    val unit: String = "questions",
    val startDate: Long = 0L,
    val endDate: Long = 0L,
    val dailyTarget: Long = 15L,
    val estimatedTotalMinutes: Long = 120L,
    val status: String = "ACTIVE",
    @ServerTimestamp val createdAt: Timestamp? = null,
    @ServerTimestamp val updatedAt: Timestamp? = null
)

@Keep
@IgnoreExtraProperties
data class CloudDashboardWidget(
    @DocumentId val id: String = "",
    val localId: Long = 0L,
    val title: String = "",
    val type: String = "TIMER",
    val action: String = "START_SESSION",
    val icon: String = "TIMER",
    val accent: String = "INDIGO",
    val size: String = "SMALL",
    val mode: String = "TIMED",
    val durationMinutes: Long? = null,
    val strictMode: Boolean = true,
    val subjectName: String? = null,
    val progressRange: String = "DAYS",
    val sortOrder: Long = 0L,
    val enabled: Boolean = true,
    val presetTasks: List<Map<String, Any?>> = emptyList(),
    @ServerTimestamp val createdAt: Timestamp? = null,
    @ServerTimestamp val updatedAt: Timestamp? = null
)

@Keep
@IgnoreExtraProperties
data class CloudSubject(
    @DocumentId val id: String = "",
    val localId: Long = 0L,
    val name: String = "",
    val builtIn: Boolean = false,
    val sortOrder: Long = 0L,
    @ServerTimestamp val createdAt: Timestamp? = null,
    @ServerTimestamp val updatedAt: Timestamp? = null
)

@Keep
@IgnoreExtraProperties
data class CloudChapter(
    @DocumentId val id: String = "",
    val localId: Long = 0L,
    val subjectLocalId: Long = 0L,
    val subjectName: String = "",
    val name: String = "",
    val sortOrder: Long = 0L,
    val confidence: Long? = null,
    @ServerTimestamp val createdAt: Timestamp? = null,
    @ServerTimestamp val updatedAt: Timestamp? = null
)

@Keep
@IgnoreExtraProperties
data class CloudPreset(
    @DocumentId val id: String = "",
    val localId: Long = 0L,
    val name: String = "",
    val mode: String = "TIMED",
    val plannedDurationMinutes: Long? = null,
    val strictMode: Boolean = true,
    val subjectNames: List<String> = emptyList(),
    val tasks: List<Map<String, Any?>> = emptyList(),
    @ServerTimestamp val createdAt: Timestamp? = null,
    @ServerTimestamp val updatedAt: Timestamp? = null
)

@Keep
@IgnoreExtraProperties
data class CloudShieldRule(
    @DocumentId val id: String = "",
    val identifier: String = "",
    val label: String = "",
    val category: String = "SOCIAL",
    val ruleType: String = "BLOCKED",
    val blockedDuringBreak: Boolean = false,
    val platform: String = "ANDROID",
    @ServerTimestamp val createdAt: Timestamp? = null,
    @ServerTimestamp val updatedAt: Timestamp? = null
)

@Keep
@IgnoreExtraProperties
data class CloudPreferences(
    @DocumentId val id: String = "",
    val themeMode: String = "DARK",
    val strictDefault: Boolean = true,
    val assistantBubbleEnabled: Boolean = true,
    val autoSummaryEnabled: Boolean = true,
    val voiceOfflineOnly: Boolean = false,
    val blockYoutubeShorts: String = "DURING_SESSIONS",
    val blockYoutubeApp: Boolean = false,
    val blockYoutubeAppDuringBreaks: Boolean = false,
    val skipYoutubeHomeFeed: Boolean = false,
    val blockAllExceptAllowed: Boolean = false,
    val autoLaunchSnapGpt: Boolean = false,
    val snapGptPackage: String = "com.snapgpt.assistant",
    val earnedBreaksEnabled: Boolean = true,
    val tasksForShortBreak: Long = 1L,
    val shortBreakMinutes: Long = 5L,
    val tasksForLongBreak: Long = 3L,
    val longBreakMinutes: Long = 15L,
    val pwLectureOneDurationMinutes: Long = 120L,
    val pwLectureTwoDurationMinutes: Long = 135L,
    @ServerTimestamp val createdAt: Timestamp? = null,
    @ServerTimestamp val updatedAt: Timestamp? = null
)
