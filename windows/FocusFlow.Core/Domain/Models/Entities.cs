namespace FocusFlow.Core.Domain.Models;

public enum ThemeMode
{
    Light,
    Dark,
    System
}

public class SubjectEntity
{
    public long Id { get; set; }
    public long IdAsLong => Id;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public int Order { get; set; }
    public bool IsBuiltIn { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
    public List<ChapterEntity> Chapters { get; set; } = new();
}

public class ChapterEntity
{
    public long Id { get; set; }
    public long SubjectId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Order { get; set; }
    public int TargetMinutes { get; set; }
    public bool IsBuiltIn { get; set; }
    public SubjectEntity? Subject { get; set; }
}

public class FocusSessionEntity
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public long StartedAt { get; set; }
    public long? EndedAt { get; set; }
    public int? PlannedDurationMinutes { get; set; }
    public SessionStatus Status { get; set; }
    public SessionMode SessionMode { get; set; }
    public long BreakMsCompleted { get; set; }
    public long? BreakStartedAt { get; set; }
    public long? BreakEndsAt { get; set; }
    public int TotalBreakMinutes { get; set; }
    public int TotalFocusMinutes { get; set; }
    public int CompletedPomodoros { get; set; }
    public int InterruptionCount { get; set; }
    public string? Mood { get; set; }
    public string BreakConfigJson { get; set; } = string.Empty;
    public SessionType SessionType { get; set; }
    public bool IsOpenEnded { get; set; }
    public List<SessionChapterEntity> SessionChapters { get; set; } = new();
    public List<SessionTaskEntity> SessionTasks { get; set; } = new();
    public SubjectEntity? Subject { get; set; }
    public long? SubjectId { get; set; }

    // Computed properties use the shared clock for active, paused, completed, and break states.
    public TimeSpan? PlannedDuration => PlannedDurationMinutes.HasValue ? TimeSpan.FromMinutes(PlannedDurationMinutes.Value) : null;
    public TimeSpan? ActualDuration => TimeSpan.FromMilliseconds(GetTimeSnapshot().FocusElapsedMs);
    public int RemainingSeconds => GetTimeSnapshot().RemainingMs.HasValue
        ? (int)Math.Ceiling(GetTimeSnapshot().RemainingMs!.Value / 1000d)
        : 0;
    public int BreakRemainingSeconds => (int)Math.Ceiling(GetTimeSnapshot().BreakRemainingMs / 1000d);

    private FocusFlow.Core.Domain.Models.SessionTimeSnapshot GetTimeSnapshot() =>
        FocusFlow.Core.Domain.Services.SessionClock.ComputeSnapshot(this, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
}

public class SessionChapterEntity
{
    public string Id { get; set; } = string.Empty;
    public string SessionId { get; set; } = string.Empty;
    public long SubjectId { get; set; }
    public long? ChapterId { get; set; }
}

public class SessionTaskEntity
{
    public string Id { get; set; } = string.Empty;
    public string SessionId { get; set; } = string.Empty;
    public string TaskId { get; set; } = string.Empty;
    public long? ChapterId { get; set; }
    public bool Completed { get; set; }
    public long? CompletedAt { get; set; }
}

public class StudyTaskEntity
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public long? SubjectId { get; set; }
    public long? ChapterId { get; set; }
    public int EstimatedMinutes { get; set; }
    public int ActualMinutes { get; set; }
    public TaskStatus Status { get; set; }
    public TaskPriority Priority { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
    public long? CompletedAt { get; set; }
    public long? DueDate { get; set; }
    public int Order { get; set; }
    public TaskOrigin Origin { get; set; }
    public string? ParentTaskId { get; set; }
    public bool IsSubtask { get; set; }
    public bool IsCompleted => Status == TaskStatus.Completed;
    public List<SubtaskEntity> Subtasks { get; set; } = new();
    public List<TaskTagEntity> Tags { get; set; } = new();
    public SubjectEntity? Subject { get; set; }
}

public class SubtaskEntity
{
    public string Id { get; set; } = string.Empty;
    public string ParentTaskId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public bool Completed { get; set; }
    public long? CompletedAt { get; set; }
    public int Order { get; set; }
    public StudyTaskEntity? ParentTask { get; set; }
}

public class TaskTagEntity
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
}

public class CalendarEventEntity
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public CalendarEventType Type { get; set; }
    public long? SubjectId { get; set; }
    public long? ChapterId { get; set; }
    public string? RecurrenceRule { get; set; }
    public bool IsAllDay { get; set; }
    public string Color { get; set; } = "#3F51B5";
}

public class RecurringClassEntity
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public RecurringClassType Type { get; set; }
    public string DaysOfWeekJson { get; set; } = string.Empty;
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public long? SubjectId { get; set; }
    public string Color { get; set; } = string.Empty;
}

public class DashboardWidgetEntity
{
    public string Id { get; set; } = string.Empty;
    public WidgetType Type { get; set; }
    public string ConfigJson { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public int Order { get; set; }
}

public class StudyGoalEntity
{
    public string Id { get; set; } = string.Empty;
    public long? SubjectId { get; set; }
    public long? ChapterId { get; set; }
    public int TargetMinutes { get; set; }
    public GoalPeriod Period { get; set; }
    public DateTimeOffset StartDate { get; set; }
    public DateTimeOffset EndDate { get; set; }
    public bool IsActive { get; set; }
}

public class SessionSummaryEntity
{
    public string Id { get; set; } = string.Empty;
    public string SessionId { get; set; } = string.Empty;
    public string SummaryText { get; set; } = string.Empty;
    public string ProviderUsed { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public class AiProviderProfileEntity
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public AiProviderType Type { get; set; }
    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    public string? Model { get; set; }
    public bool IsActive { get; set; }
}

public class BlockedAppEntity
{
    public string Id { get; set; } = string.Empty;
    public string PackageName { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public bool IsSystemApp { get; set; }
}

public class AllowedAppEntity
{
    public string Id { get; set; } = string.Empty;
    public string PackageName { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}

public class BlockedApp
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ProcessName { get; set; } = string.Empty;
    public BlockRuleAction Action { get; set; }
    public BlockRuleSchedule Schedule { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTime AddedAt { get; set; }
    public int TimesBlocked { get; set; }
    public string BlockReason { get; set; } = string.Empty;
}

public class BlockedWebsite
{
    public Guid Id { get; set; }
    public string Url { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public BlockRuleAction Action { get; set; }
    public BlockRuleSchedule Schedule { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTime AddedAt { get; set; }
    public int TimesBlocked { get; set; }
    public string BlockType { get; set; } = "Domain";
}

public class BlockRule
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public BlockRuleType RuleType { get; set; }
    public string Pattern { get; set; } = string.Empty;
    public BlockRuleAction Action { get; set; }
    public BlockRuleSchedule Schedule { get; set; }
    public bool IsEnabled { get; set; } = true;
    public int Priority { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class BlockingConfig
{
    public bool StrictMode { get; set; }
    public List<string> BlockedApps { get; set; } = new();
    public List<string> BlockedDomains { get; set; } = new();
    public List<BlockRule> Rules { get; set; } = new();
}

public class AppCatalogEntity
{
    public string Id { get; set; } = string.Empty;
    public string PackageName { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public bool IsDistracting { get; set; }
}

public class WebsiteCatalogEntity
{
    public string Id { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public bool IsDistracting { get; set; }
}

public class StudyQuoteEntity
{
    public string Id { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string? Author { get; set; }
    public string? Category { get; set; }
}

public class BackupRecordEntity
{
    public string Id { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public long CreatedAt { get; set; }
    public long SizeBytes { get; set; }
    public string Checksum { get; set; } = string.Empty;
    public FocusFlow.Core.Domain.Models.BackupType Type { get; set; }
}

public class SyncMetadataEntity
{
    public string Id { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public long LastSyncedAt { get; set; }
    public string Checksum { get; set; } = string.Empty;
}

public class SettingsEntity
{
    public string Key { get; set; } = string.Empty;
    public string ValueJson { get; set; } = string.Empty;
}