namespace FocusFlow.Core.Domain.Models;

public enum ChapterDifficulty
{
    Easy,
    Medium,
    Hard
}

public class Subject
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public int Order { get; set; }
    public bool IsBuiltIn { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
    public List<Chapter> Chapters { get; set; } = new();
    public int TotalFocusMinutes { get; set; }
    public int TotalSessions { get; set; }
}

public class Chapter
{
    public long Id { get; set; }
    public long SubjectId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Order { get; set; }
    public int TargetMinutes { get; set; }
    public bool IsBuiltIn { get; set; }
    public bool IsCompleted { get; set; }
    public int TotalQuestions { get; set; }
    public int CompletedQuestions { get; set; }
    public double EstimatedHours { get; set; }
    public double ActualHours { get; set; }
    public ChapterDifficulty Difficulty { get; set; }
    public List<TaskTagEntity> Tags { get; set; } = new();
    public Subject? Subject { get; set; }
}

public class SessionPhase
{
    public int PhaseNumber { get; set; }
    public SessionPhaseType Type { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime EndedAt { get; set; }
    public int PlannedMinutes { get; set; }
    public bool IsCompleted { get; set; }
    public int Interruptions { get; set; }
}

public class FocusSession
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public SubjectEntity? Subject { get; set; }
    public long? SubjectId { get; set; }
    public SessionMode Mode { get; set; }
    public SessionMode SessionMode { get => Mode; set => Mode = value; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public DateTime? ScheduledStartTime { get; set; }
    public int TotalFocusMinutes { get; set; }
    public int TotalBreakMinutes { get; set; }
    public int CompletedPomodoros { get; set; }
    public int InterruptionCount { get; set; }
    public string? Mood { get; set; }
    public string? Notes { get; set; }
    public List<FocusSessionTask> Tasks { get; set; } = new();
    public List<FocusSessionPhase> Phases { get; set; } = new();
    public SessionStatus Status { get; set; }
    public bool IsOpenEnded { get; set; }
    public int? PlannedDurationMinutes { get; set; }
    public long BreakMsCompleted { get; set; }
    public long? BreakStartedAt { get; set; }
    public long? BreakEndsAt { get; set; }
    public string BreakConfigJson { get; set; } = string.Empty;

    // Computed properties share the persisted session clock semantics with the entity model.
    public TimeSpan? PlannedDuration => PlannedDurationMinutes.HasValue ? TimeSpan.FromMinutes(PlannedDurationMinutes.Value) : null;
    public TimeSpan? ActualDuration => TimeSpan.FromMilliseconds(GetTimeSnapshot().FocusElapsedMs);
    public int RemainingSeconds => GetTimeSnapshot().RemainingMs.HasValue
        ? (int)Math.Ceiling(GetTimeSnapshot().RemainingMs!.Value / 1000d)
        : 0;
    public int BreakRemainingSeconds => (int)Math.Ceiling(GetTimeSnapshot().BreakRemainingMs / 1000d);

    private FocusFlow.Core.Domain.Models.SessionTimeSnapshot GetTimeSnapshot()
    {
        var entity = new FocusSessionEntity
        {
            StartedAt = new DateTimeOffset(StartedAt.ToUniversalTime()).ToUnixTimeMilliseconds(),
            EndedAt = EndedAt.HasValue
                ? new DateTimeOffset(EndedAt.Value.ToUniversalTime()).ToUnixTimeMilliseconds()
                : null,
            PlannedDurationMinutes = PlannedDurationMinutes,
            Status = Status,
            BreakMsCompleted = BreakMsCompleted,
            BreakStartedAt = BreakStartedAt,
            BreakEndsAt = BreakEndsAt
        };

        return FocusFlow.Core.Domain.Services.SessionClock.ComputeSnapshot(
            entity,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }
}

public class FocusSessionTask
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public long? SubjectId { get; set; }
    public long? ChapterId { get; set; }
    public int EstimatedMinutes { get; set; }
    public int ActualMinutes { get; set; }
    public bool IsCompleted { get; set; }
    public long? CompletedAt { get; set; }
    public int Order { get; set; }
    public TaskOrigin Origin { get; set; }
    public TaskPriority Priority { get; set; }
    public SubjectEntity? Subject { get; set; }
}

public class FocusSessionPhase
{
    public int PhaseNumber { get; set; }
    public SessionPhaseType Type { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime EndedAt { get; set; }
    public int PlannedMinutes { get; set; }
    public bool IsCompleted { get; set; }
    public int Interruptions { get; set; }
}

public enum SessionMode
{
    Pomodoro,
    DeepWork,
    Custom,
    OpenEnded,
    Flow
}

public enum SessionPhaseType
{
    Preparation,
    Focus,
    ShortBreak,
    LongBreak,
    WrapUp
}

public class StudyStatistics
{
    public int TotalFocusMinutes { get; set; }
    public double FocusTimeChangePercent { get; set; }
    public int SessionsCompleted { get; set; }
    public int SessionsCancelled { get; set; }
    public double SessionsChangePercent { get; set; }
    public int TasksCompleted { get; set; }
    public double TasksChangePercent { get; set; }
    public int TotalBreakMinutes { get; set; }
    public double BreakTimeChangePercent { get; set; }
    public int TotalPomodoros { get; set; }
    public double AverageEfficiency { get; set; }
    public double AverageSessionLength { get; set; }
    public double AvgSessionChangePercent { get; set; }
    public int CurrentStreak { get; set; }
    public int LongestStreak { get; set; }
    public DateTime LastActiveDate { get; set; }
    public Dictionary<DateTime, int> DailyFocusMinutes { get; set; } = new();
    public List<SubjectStat> SubjectStats { get; set; } = new();
}

public class SubjectStat
{
    public Guid SubjectId { get; set; }
    public string SubjectName { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public int Sessions { get; set; }
    public int TotalFocusMinutes { get; set; }
    public int TotalBreakMinutes { get; set; }
    public double AverageSessionLength { get; set; }
    public double ProgressPercent { get; set; }
}

public class DailyStat
{
    public DateTime Date { get; set; }
    public int TotalFocusMinutes { get; set; }
    public int SessionsCompleted { get; set; }
    public int TotalBreakMinutes { get; set; }
}

public class AverageSessionStats
{
    public double AverageFocusMinutes { get; set; }
    public double AverageTotalMinutes { get; set; }
    public double AverageEfficiency { get; set; }
}

public class SubjectStatistics
{
    public Guid SubjectId { get; set; }
    public string SubjectName { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public int Sessions { get; set; }
    public int TotalFocusMinutes { get; set; }
    public int TotalBreakMinutes { get; set; }
    public double AverageSessionLength { get; set; }
    public double ProgressPercent { get; set; }
}

public class DailyStatistics
{
    public DateTime Date { get; set; }
    public int TotalFocusMinutes { get; set; }
    public int TotalBreakMinutes { get; set; }
    public int SessionsCompleted { get; set; }
    public int TasksCompleted { get; set; }
    public double AverageEfficiency { get; set; }
}

public class WeeklyStatistics
{
    public DateTime WeekStart { get; set; }
    public int TotalFocusMinutes { get; set; }
    public int SessionsCompleted { get; set; }
    public int TasksCompleted { get; set; }
    public double AverageEfficiency { get; set; }
    public int ActiveDays { get; set; }
}

public class MonthlyStatistics
{
    public int Year { get; set; }
    public int Month { get; set; }
    public int TotalFocusMinutes { get; set; }
    public int SessionsCompleted { get; set; }
    public int TasksCompleted { get; set; }
    public double AverageEfficiency { get; set; }
    public int ActiveDays { get; set; }
}

public class TimeDistributionStats
{
    public int TotalFocusMinutes { get; set; }
    public int TotalBreakMinutes { get; set; }
    public Dictionary<string, int> BySubject { get; set; } = new();
    public Dictionary<string, int> BySessionMode { get; set; } = new();
    public Dictionary<int, int> ByHourOfDay { get; set; } = new();
}

public class StreakInfo
{
    public int CurrentStreakDays { get; set; }
    public int LongestStreakDays { get; set; }
    public DateTime? LastActiveDate { get; set; }
}

// From DTOs.cs - needed by services through CoreModels namespace
// SyncProgress, SyncStatus, SyncConflict, ConflictResolution, LanDevice, SyncDevice,
// BackupInfo, BackupProgress, BackupResult, BackupVerificationResult, BackupLogEntry,
// BackupLogLevel, BackupType, AIProvider, AIProviderTestResult, ChatMessage are defined in DTOs.cs
// to avoid duplicate definitions.

// From Entities.cs - needed by services
// SubjectEntity, ChapterEntity, FocusSessionEntity, StudyTaskEntity, SubtaskEntity,
// TaskTagEntity, CalendarEventEntity, WebsiteCatalogEntity, BlockedAppEntity,
// BlockedWebsiteEntity, BlockRule, BlockedApp, BlockedWebsite, BlockingStatus,
// BackupType, SessionStatus, SessionType, TaskStatus, TaskOrigin, TaskPriority,
// CalendarEventType, BlockRuleType, BlockRuleAction, BlockRuleSchedule are defined in Entities.cs