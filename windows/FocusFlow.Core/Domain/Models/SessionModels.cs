namespace FocusFlow.Core.Domain.Models;

public enum SessionStatus
{
    Pending,
    Active,
    OnBreak,
    Paused,
    Completed,
    Cancelled
}

public enum SessionType
{
    TIMED,
    OPEN_ENDED
}

public enum TaskStatus
{
    Pending,
    InProgress,
    Completed,
    Done,
    Skipped
}

public enum TaskOrigin
{
    USER_MANUAL,
    AI_TEXT,
    AI_VOICE,
    PRESET,
    CALENDAR
}

public enum TaskPriority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Urgent = 3
}

public enum BlockMode
{
    ALL,
    SELECTED,
    EXCEPT_WHITELIST
}

public record SessionTimeSnapshot(
    long FocusElapsedMs,
    long BreakElapsedMs,
    long? TotalPlannedMs,
    long? RemainingMs,
    bool IsOnBreak,
    long BreakRemainingMs,
    bool IsTimedFinished
)
{
    public string RemainingTimeFormatted
    {
        get
        {
            // Timed sessions show remaining focus time; open-ended sessions show elapsed time.
            var milliseconds = RemainingMs ?? FocusElapsedMs;
            return FocusFlow.Core.Domain.Services.SessionClock.FormatClock(milliseconds);
        }
    }

    public SessionStatus Status
    {
        get
        {
            if (IsTimedFinished) return SessionStatus.Completed;
            if (IsOnBreak) return SessionStatus.OnBreak;
            return SessionStatus.Active;
        }
    }
};

public record BreakConfig(
    int ShortBreakMinutes = 5,
    int LongBreakMinutes = 15,
    int TasksForShortBreak = 1,
    int TasksForLongBreak = 3,
    bool EnableLongBreak = true
);

public record BlockPolicyConfig(
    BlockMode Mode = BlockMode.SELECTED,
    IReadOnlyList<string> BlockedApps = null,
    IReadOnlyList<string> AllowedApps = null,
    IReadOnlyList<string> YouTubeAllowlistPatterns = null,
    bool EnableBrowserExtension = true
);

public record Preset(
    string Id,
    string Name,
    int? DurationMinutes,
    bool IsOpenEnded,
    IReadOnlyList<long> SubjectIds,
    BlockPolicyConfig BlockPolicy,
    BreakConfig BreakConfig,
    bool IsDefault
);

public record SubjectPlan(
    long SubjectId,
    string SubjectName,
    IReadOnlyList<long> ChapterIds,
    string ChaptersSummary
);

public record DraftStudyTask(
    string Id,
    string Title,
    int EstimatedMinutes,
    long? SubjectId,
    long? ChapterId,
    IReadOnlyList<SubtaskDraft> Subtasks,
    TaskOrigin Origin,
    string? DedupeKey = null
);

public record SubtaskDraft(
    string Id,
    string Title
);

public record DailyTodoDraft(
    string Id,
    string Title,
    int? EstimatedMinutes,
    long? SubjectId,
    long? ChapterId,
    IReadOnlyList<SubtaskDraft> Subtasks,
    TaskOrigin Origin
);

public record AiExtractResult(
    IReadOnlyList<DraftStudyTask> Tasks,
    string ProviderUsed,
    string? Warning
);

public record DailyTodoExtractResult(
    IReadOnlyList<DailyTodoDraft> Tasks,
    string ProviderUsed,
    string? Warning
);

public record AiSummaryResult(
    string Summary,
    string ProviderUsed,
    string? Warning
);

public record AiProviderProfile(
    string Id,
    string Name,
    AiProviderType Type,
    string BaseUrl,
    string ApiKey,
    string Model,
    bool IsActive
);

public enum AiProviderType
{
    FIREBASE_AI,
    FREE_LLM_API,
    OPENAI,
    GEMINI,
    OPENROUTER,
    OPENAI_COMPATIBLE
}

public record StudyStats(
    int TotalFocusMinutes,
    int TodayFocusMinutes,
    int Last7DaysMinutes,
    int TotalCompletedTasks,
    int TotalOpenTasks,
    int TodayCompletedTasks,
    int StreakDays,
    int TotalSessions,
    IReadOnlyList<(string Label, int Minutes)> DailyMinutes,
    IReadOnlyList<(string Label, int Minutes)> WeeklyMinutes,
    IReadOnlyList<(string Label, int Minutes)> MonthlyMinutes,
    IReadOnlyList<(string Subject, int Minutes)> SubjectBreakdown,
    IReadOnlyList<ChapterProgressItem> ChaptersThisWeek,
    IReadOnlyList<ChapterProgressItem> AllChapterProgress
);

public record ChapterProgressItem(
    long ChapterId,
    long SubjectId,
    string ChapterName,
    string SubjectName,
    int WeekMinutes,
    int TotalMinutes,
    int DoneTasks,
    int OpenTasks
);

public record CalendarEvent(
    string Id,
    string Title,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    CalendarEventType Type,
    long? SubjectId,
    long? ChapterId,
    string? RecurrenceRule,
    bool IsAllDay
);

public enum CalendarEventType
{
    STUDY_SESSION,
    RECURRING_CLASS,
    HOLIDAY,
    EXAM,
    PERSONAL
}

public record RecurringClass(
    string Id,
    string Name,
    RecurringClassType Type,
    IReadOnlyList<DayOfWeek> DaysOfWeek,
    TimeSpan StartTime,
    TimeSpan EndTime,
    long? SubjectId,
    string Color
);

public enum RecurringClassType
{
    SCHOOL,
    PW,
    CUSTOM
}

public record DashboardWidget(
    string Id,
    WidgetType Type,
    string ConfigJson,
    bool IsEnabled,
    int Order
);

public enum WidgetType
{
    FOCUS_TIMER,
    TODAYS_PROGRESS,
    STREAK,
    UPCOMING_SESSIONS,
    SUBJECT_BREAKDOWN,
    QUICK_ACTIONS
}

public record StudyGoal(
    string Id,
    long? SubjectId,
    long? ChapterId,
    int TargetMinutes,
    GoalPeriod Period,
    DateTimeOffset StartDate,
    DateTimeOffset EndDate,
    bool IsActive
);

public enum GoalPeriod
{
    DAILY,
    WEEKLY,
    MONTHLY,
    CUSTOM
}

public record SessionSummary(
    string Id,
    string SessionId,
    string SummaryText,
    string ProviderUsed,
    DateTimeOffset CreatedAt
);

public enum BlockRuleAction
{
    Block,
    Warn,
    Allow
}

public enum BlockRuleSchedule
{
    Always,
    WorkHours,
    Custom,
    SessionOnly
}

public enum BlockRuleType
{
    Process,
    WindowTitle,
    Domain,
    UrlPattern,
    IpAddress
}

public enum ScheduleProfileType
{
    Always,
    WorkHours,
    Custom,
    SessionOnly
}

public record BreakRatioOption(
    string Name,
    double Ratio,
    string Description
);