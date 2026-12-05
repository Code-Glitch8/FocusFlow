namespace FocusFlow.Desktop.Services;

using FocusFlow.Core.Domain.Models;
using CoreModels = FocusFlow.Core.Domain.Models;
using FocusFlow.Infrastructure.Repositories;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Input;
using TaskStatus = FocusFlow.Core.Domain.Models.TaskStatus;

public interface ISettingsService
{
    Task<Dictionary<string, object>> GetAllAsync();
    T GetValue<T>(string key, T defaultValue = default!);
    Task<T> GetAsync<T>(string key) where T : struct;
    Task SetAsync<T>(string key, T value) where T : struct;
    void SetValue<T>(string key, T value);
    Task SaveAllAsync(Dictionary<string, object> settings);
    Task ResetAsync();
    Task ClearCacheAsync();
    string GetDataFolderPath();
    Task<long> GetDatabaseSizeAsync();
    Task<UpdateCheckResult> CheckForUpdatesAsync();
}

public interface ISubjectService
{
    Task<List<FocusFlow.Core.Domain.Models.Subject>> GetAllAsync();
    Task<FocusFlow.Core.Domain.Models.Subject?> GetByIdAsync(Guid id);
    Task<FocusFlow.Core.Domain.Models.Subject> CreateAsync(FocusFlow.Core.Domain.Models.Subject subject);
    Task<FocusFlow.Core.Domain.Models.Subject> UpdateAsync(FocusFlow.Core.Domain.Models.Subject subject);
    Task DeleteAsync(Guid id);
    Task<List<FocusFlow.Core.Domain.Models.Subject>> GetActiveAsync();
}

public interface ITaskService
{
    Task<List<FocusFlow.Core.Domain.Models.StudyTaskEntity>> GetAllAsync();
    Task<FocusFlow.Core.Domain.Models.StudyTaskEntity?> GetByIdAsync(string id);
    Task<List<FocusFlow.Core.Domain.Models.StudyTaskEntity>> GetBySubjectAsync(long subjectId);
    Task<List<FocusFlow.Core.Domain.Models.StudyTaskEntity>> GetByStatusAsync(TaskStatus status);
    Task<FocusFlow.Core.Domain.Models.StudyTaskEntity> CreateAsync(FocusFlow.Core.Domain.Models.StudyTaskEntity task);
    Task<FocusFlow.Core.Domain.Models.StudyTaskEntity> UpdateAsync(FocusFlow.Core.Domain.Models.StudyTaskEntity task);
    Task DeleteAsync(string id);
    Task<int> GetCompletedCountAsync(long subjectId);
    Task<int> GetPendingCountAsync(long subjectId);
}

public interface IFocusSessionService
{
    Task<FocusFlow.Core.Domain.Models.FocusSession?> GetSessionAsync(string id);
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetSessionsAsync(DateTime startDate, DateTime endDate);
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetRecentSessionsAsync(long? subjectId, int count);
    Task<FocusFlow.Core.Domain.Models.FocusSession> CreateAsync(FocusFlow.Core.Domain.Models.FocusSession session);
    Task<FocusFlow.Core.Domain.Models.FocusSession> UpdateAsync(FocusFlow.Core.Domain.Models.FocusSession session);
    Task DeleteAsync(string id);
    Task<FocusFlow.Core.Domain.Models.FocusSession?> GetActiveSessionAsync();
    Task<FocusFlow.Core.Domain.Models.FocusSession> StartSessionAsync(FocusFlow.Core.Domain.Models.FocusSession session);
    Task<FocusFlow.Core.Domain.Models.FocusSession> PauseSessionAsync(string sessionId);
    Task<FocusFlow.Core.Domain.Models.FocusSession> ResumeSessionAsync(string sessionId);
    Task<FocusFlow.Core.Domain.Models.FocusSession> StartBreakAsync(string sessionId, int minutes);
    Task<FocusFlow.Core.Domain.Models.FocusSession> EndBreakAsync(string sessionId);
    Task<FocusFlow.Core.Domain.Models.FocusSession> EndSessionAsync(string sessionId);
    Task<FocusFlow.Core.Domain.Models.FocusSession> CancelSessionAsync(string sessionId);
    Task AddPhaseAsync(string sessionId, FocusFlow.Core.Domain.Models.FocusSessionPhase phase);
    Task UpdatePhaseAsync(string sessionId, FocusFlow.Core.Domain.Models.FocusSessionPhase phase);
    Task AddTaskAsync(string sessionId, FocusFlow.Core.Domain.Models.FocusSessionTask task);
    Task UpdateTaskAsync(string sessionId, FocusFlow.Core.Domain.Models.FocusSessionTask task);
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetSessionsBySubjectAsync(long subjectId, DateTime startDate, DateTime endDate);
    Task<TimeSpan> GetTotalFocusTimeAsync(DateTime startDate, DateTime endDate);
    TimeSpan GetTotalFocusTime();
}

public interface IAIProviderService
{
    Task<List<AIProvider>> GetAllAsync();
    Task<AIProvider?> GetByIdAsync(Guid id);
    Task<AIProvider?> GetDefaultAsync();
    Task<AIProvider> CreateAsync(AIProvider provider);
    Task<AIProvider> UpdateAsync(AIProvider provider);
    Task<AIProvider> SaveAsync(AIProvider provider);
    Task DeleteAsync(Guid id);
    Task SetDefaultAsync(Guid id);
    Task<AIProviderTestResult> TestAsync(Guid providerId, string prompt);
    Task<string> GenerateStudyPlanAsync(string prompt, Guid? providerId = null);
    Task<string> GenerateSubjectPlanAsync(string subjectName, List<string> chapters, int days, Guid? providerId = null);
    Task<string> ChatAsync(List<ChatMessage> messages, Guid? providerId = null);
}

public interface IBlockingService
{
    Task<List<BlockedApp>> GetBlockedAppsAsync();
    Task<BlockedApp?> GetBlockedAppAsync(Guid id);
    Task<BlockedApp> SaveBlockedAppAsync(BlockedApp app);
    Task DeleteBlockedAppAsync(Guid id);
    Task<List<BlockedWebsite>> GetBlockedWebsitesAsync();
    Task<BlockedWebsite?> GetBlockedWebsiteAsync(Guid id);
    Task<BlockedWebsite> SaveBlockedWebsiteAsync(BlockedWebsite website);
    Task DeleteBlockedWebsiteAsync(Guid id);
    Task<List<BlockRule>> GetBlockRulesAsync();
    Task<BlockRule?> GetBlockRuleAsync(Guid id);
    Task<BlockRule> SaveBlockRuleAsync(BlockRule rule);
    Task DeleteBlockRuleAsync(Guid id);
    Task<bool> TestBrowserExtensionAsync();
    Task<bool> StartBlockingAsync(BlockingConfig config);
    Task<bool> StopBlockingAsync();
    Task<bool> IsBlockingActiveAsync();
    Task<BlockingStatus> GetStatusAsync();
    Task<List<string>> GetActiveProcessesAsync();
    Task<bool> BlockProcessAsync(string processName);
    Task<bool> UnblockProcessAsync(string processName);
    Task TestBlockingAsync();
}

public interface ISyncService
{
    Task<bool> TestFirebaseConnectionAsync(string projectId, string apiKey, string authDomain);
    Task SyncNowAsync();
    Task<bool> IsSyncingAsync();
    Task<FocusFlow.Core.Domain.Models.SyncStatus> GetSyncStatusAsync();
    Task<List<FocusFlow.Core.Domain.Models.SyncConflict>> GetConflictsAsync();
    Task ResolveConflictAsync(Guid conflictId, FocusFlow.Core.Domain.Models.ConflictResolution resolution);
    Task<List<FocusFlow.Core.Domain.Models.LanDevice>> DiscoverLanDevicesAsync();
    Task<bool> StartLanSyncAsync(int port);
    Task StopLanSyncAsync();
    Task<bool> IsLanSyncActiveAsync();
    Task<List<FocusFlow.Core.Domain.Models.SyncDevice>> GetSyncDevicesAsync();
    event Action<FocusFlow.Core.Domain.Models.SyncProgress>? SyncProgressChanged;
    event Action? SyncCompleted;
    event Action<string>? SyncFailed;
}

public interface IBackupService
{
    Task<FocusFlow.Core.Domain.Models.BackupInfo> CreateBackupAsync(string description = "");
    Task<List<FocusFlow.Core.Domain.Models.BackupInfo>> GetBackupsAsync();
    Task<FocusFlow.Core.Domain.Models.BackupInfo?> GetBackupAsync(Guid id);
    Task RestoreBackupAsync(Guid id);
    Task DeleteBackupAsync(Guid id);
    Task<bool> ValidateBackupAsync(Guid id);
    Task<string> GetBackupFolderPathAsync();
    Task<long> GetTotalBackupSizeAsync();
    Task ScheduleAutoBackupAsync(int intervalHours, int maxBackups);
    Task CancelAutoBackupAsync();
    Task ExportBackupAsync(Guid id, string filePath);
    Task<FocusFlow.Core.Domain.Models.BackupResult> ImportBackupAsync(string filePath, IProgress<FocusFlow.Core.Domain.Models.BackupProgress>? progress = null);
    Task<FocusFlow.Core.Domain.Models.BackupVerificationResult> VerifyBackupAsync(Guid id, IProgress<FocusFlow.Core.Domain.Models.BackupProgress>? progress = null);
    Task<List<FocusFlow.Core.Domain.Models.BackupLogEntry>> GetBackupLogsAsync();
    Task CancelCurrentOperationAsync();
    string GetBackupFolder();
    Task<FocusFlow.Core.Domain.Models.BackupResult> ExportAllDataAsync(string filePath);
    Task<FocusFlow.Core.Domain.Models.BackupResult> ImportAllDataAsync(string filePath);
    event Action<FocusFlow.Core.Domain.Models.BackupProgress>? BackupProgressChanged;
    event Action<FocusFlow.Core.Domain.Models.BackupInfo>? BackupCompleted;
    event Action<string>? BackupFailed;
}


public interface IStudyStatsService
{
    Task<FocusFlow.Core.Domain.Models.StudyStatistics> GetStatisticsAsync(DateTime startDate, DateTime endDate);
    Task<FocusFlow.Core.Domain.Models.SubjectStatistics> GetSubjectStatisticsAsync(Guid subjectId, DateTime startDate, DateTime endDate);
    Task<List<FocusFlow.Core.Domain.Models.SubjectStatistics>> GetAllSubjectStatisticsAsync(DateTime startDate, DateTime endDate);
    Task<FocusFlow.Core.Domain.Models.DailyStatistics> GetDailyStatisticsAsync(DateTime date);
    Task<List<FocusFlow.Core.Domain.Models.DailyStatistics>> GetDailyStatisticsAsync(DateTime startDate, DateTime endDate);
    Task<FocusFlow.Core.Domain.Models.WeeklyStatistics> GetWeeklyStatisticsAsync(DateTime weekStart);
    Task<FocusFlow.Core.Domain.Models.MonthlyStatistics> GetMonthlyStatisticsAsync(int year, int month);
    Task<int> GetCurrentStreakAsync();
    Task<int> GetLongestStreakAsync();
    Task<FocusFlow.Core.Domain.Models.AverageSessionStats> GetAverageSessionStatsAsync(Guid? subjectId);
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetTopSessionsAsync(int count, Guid? subjectId = null);
    Task<FocusFlow.Core.Domain.Models.TimeDistributionStats> GetTimeDistributionAsync(DateTime startDate, DateTime endDate);
    Task<Dictionary<DateTime, int>> GetDailyFocusMinutesAsync(DateTime startDate, DateTime endDate);
}

public interface INavigationService
{
    void NavigateTo<TViewModel>() where TViewModel : class;
    void NavigateTo(string viewName, object? parameter = null);
    void GoBack();
    bool CanGoBack { get; }
    event Action<string>? NavigationChanged;
}

public interface IDialogService
{
    Task<bool> ShowConfirmationAsync(string title, string message, string confirmText = "Yes", string cancelText = "No");
    Task<string?> ShowInputAsync(string title, string message, string placeholder = "", string defaultValue = "");
    Task<T?> ShowSelectionAsync<T>(string title, IEnumerable<T> items, Func<T, string> displaySelector);
    Task ShowMessageAsync(string title, string message, MessageType type = MessageType.Info);
    Task<FileDialogResult?> ShowFileDialogAsync(FileDialogOptions options);
    Task<FolderDialogResult?> ShowFolderDialogAsync(FolderDialogOptions options);
}

public interface IThemeService
{
    Task InitializeAsync();
    ThemeMode CurrentTheme { get; }
    Task SetThemeAsync(ThemeMode theme);
    event Action<ThemeMode>? ThemeChanged;
}

public interface ISystemTrayService
{
    void Initialize();
    void ShowMainWindow();
    void HideMainWindow();
    void ShowFloatingTimer();
    void HideFloatingTimer();
    void ShowSessionMenu();
    void UpdateSessionStatus(string status, string? timeRemaining = null);
    event Action? ShowMainWindowRequested;
    event Action? StartSessionRequested;
    event Action? PauseSessionRequested;
    event Action? StopSessionRequested;
    event Action? TakeBreakRequested;
    event Action? QuitRequested;
}

public interface IFloatingWindowService
{
    void Show();
    void Hide();
    void UpdateTimer(FocusFlow.Core.Domain.Models.SessionTimeSnapshot snapshot);
    bool IsVisible { get; }
    event Action? CloseRequested;
    event Action? DragStarted;
    event Action? DragCompleted;
}

public interface INotificationService
{
    void ShowToast(string title, string message, NotificationType type = NotificationType.Info, TimeSpan? duration = null);
    void ShowBreakStarted(string sessionId);
    void ShowBreakEnded(string sessionId);
    void ShowSessionCompleted(string sessionId, TimeSpan duration);
    void ShowBackupCompleted(string filePath);
    void ShowBackupFailed(string error);
    void ShowSyncCompleted(int itemsSynced);
    void ShowSyncFailed(string error);
    void ShowBlockingActivated(string appName);
    void ShowGoalAchieved(string goalName);
}

public interface IClipboardService
{
    Task<string?> GetTextAsync();
    Task SetTextAsync(string text);
    Task<bool> ContainsTextAsync();
}

public interface IFilePickerService
{
    Task<string?> PickFileAsync(string filter = "All Files|*.*");
    Task<string[]> PickFilesAsync(string filter = "All Files|*.*");
    Task<string?> PickFolderAsync();
    Task<string?> SaveFileAsync(string filter = "All Files|*.*", string? defaultName = null);
}

public interface IAppInfoService
{
    string AppName { get; }
    string Version { get; }
    string BuildDate { get; }
    string DataDirectory { get; }
    string LogsDirectory { get; }
    Task OpenFolderAsync(string path);
    Task OpenUrlAsync(string url);
    Task RestartAppAsync();
}

public interface IKeyboardShortcutService
{
    void RegisterGlobalHotkey(string name, KeyCombination combination, Action callback);
    void UnregisterGlobalHotkey(string name);
    void UnregisterAll();
}

public struct KeyCombination
{
    public ModifierKeys Modifiers { get; set; }
    public Key Key { get; set; }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(Key.ToString());
        return string.Join("+", parts);
    }
}

public interface IVoiceInputService
{
    Task<string?> StartListeningAsync(CancellationToken cancellationToken);
    void StopListening();
    event Action<string>? SpeechRecognized;
    event Action<string>? SpeechError;
    bool IsListening { get; }
}

public interface IUpdateService
{
    Task<UpdateInfo?> CheckForUpdatesAsync();
    Task DownloadAndInstallAsync(UpdateInfo update, IProgress<double> progress);
    event Action<UpdateInfo>? UpdateAvailable;
}

public interface IAnalyticsService
{
    void TrackEvent(string eventName, Dictionary<string, object>? properties = null);
    void TrackScreenView(string screenName);
    void SetUserProperty(string name, object value);
    Task FlushAsync();
}

// ============================================================
// Repository Interfaces (for ViewModels to use via Svc alias)
// ============================================================

public interface ITaskRepository
{
    Task<IReadOnlyList<FocusFlow.Core.Domain.Models.StudyTaskEntity>> GetAllAsync();
    Task<FocusFlow.Core.Domain.Models.StudyTaskEntity?> GetByIdAsync(string id);
    Task<IReadOnlyList<FocusFlow.Core.Domain.Models.StudyTaskEntity>> GetBySubjectIdAsync(long subjectId);
    Task<IReadOnlyList<FocusFlow.Core.Domain.Models.StudyTaskEntity>> GetBySessionIdAsync(string sessionId);
    Task<IReadOnlyList<FocusFlow.Core.Domain.Models.StudyTaskEntity>> GetPendingTasksAsync();
    Task<int> GetCompletedCountAsync();
    Task<int> GetPendingCountAsync();
    Task<FocusFlow.Core.Domain.Models.StudyTaskEntity> AddAsync(FocusFlow.Core.Domain.Models.StudyTaskEntity task);
    Task UpdateAsync(FocusFlow.Core.Domain.Models.StudyTaskEntity task);
    Task DeleteAsync(string id);
}

public interface IWebsiteCatalogRepository
{
    Task<List<FocusFlow.Core.Domain.Models.WebsiteCatalogEntity>> GetAllAsync();
    Task<FocusFlow.Core.Domain.Models.WebsiteCatalogEntity?> GetByIdAsync(string id);
    Task<FocusFlow.Core.Domain.Models.WebsiteCatalogEntity> CreateAsync(FocusFlow.Core.Domain.Models.WebsiteCatalogEntity entity);
    Task<FocusFlow.Core.Domain.Models.WebsiteCatalogEntity> UpdateAsync(FocusFlow.Core.Domain.Models.WebsiteCatalogEntity entity);
    Task DeleteAsync(string id);
}

public interface ISubjectRepository
{
    Task<List<FocusFlow.Core.Domain.Models.Subject>> GetAllAsync();
    Task<FocusFlow.Core.Domain.Models.Subject?> GetByIdAsync(long id);
    Task<FocusFlow.Core.Domain.Models.Subject> CreateAsync(FocusFlow.Core.Domain.Models.Subject subject);
    Task<FocusFlow.Core.Domain.Models.Subject> UpdateAsync(FocusFlow.Core.Domain.Models.Subject subject);
    Task DeleteAsync(long id);
    Task<List<FocusFlow.Core.Domain.Models.Subject>> GetActiveAsync();
}

public interface ICalendarEventRepository
{
    Task<List<FocusFlow.Core.Domain.Models.CalendarEvent>> GetAllAsync();
    Task<FocusFlow.Core.Domain.Models.CalendarEvent?> GetByIdAsync(long id);
    Task<List<FocusFlow.Core.Domain.Models.CalendarEvent>> GetByDateRangeAsync(DateTime start, DateTime end);
    Task<FocusFlow.Core.Domain.Models.CalendarEvent> CreateAsync(FocusFlow.Core.Domain.Models.CalendarEvent calendarEvent);
    Task<FocusFlow.Core.Domain.Models.CalendarEvent> UpdateAsync(FocusFlow.Core.Domain.Models.CalendarEvent calendarEvent);
    Task DeleteAsync(long id);
}

public interface IChapterRepository
{
    Task<List<FocusFlow.Core.Domain.Models.Chapter>> GetAllAsync();
    Task<FocusFlow.Core.Domain.Models.Chapter?> GetByIdAsync(long id);
    Task<List<FocusFlow.Core.Domain.Models.Chapter>> GetBySubjectAsync(long subjectId);
    Task<FocusFlow.Core.Domain.Models.Chapter> CreateAsync(FocusFlow.Core.Domain.Models.Chapter chapter);
    Task<FocusFlow.Core.Domain.Models.Chapter> UpdateAsync(FocusFlow.Core.Domain.Models.Chapter chapter);
    Task DeleteAsync(long id);
}

public interface IStatisticsRepository
{
    Task<FocusFlow.Core.Domain.Models.StudyStatistics> GetTodayStatisticsAsync();
    Task<FocusFlow.Core.Domain.Models.StudyStatistics> GetStatisticsAsync(DateTime startDate, DateTime endDate);
    Task<FocusFlow.Core.Domain.Models.SubjectStatistics> GetSubjectStatisticsAsync(Guid subjectId, DateTime startDate, DateTime endDate);
    Task<List<FocusFlow.Core.Domain.Models.SubjectStatistics>> GetAllSubjectStatisticsAsync(DateTime startDate, DateTime endDate);
    Task<FocusFlow.Core.Domain.Models.DailyStatistics> GetDailyStatisticsAsync(DateTime date);
    Task<List<FocusFlow.Core.Domain.Models.DailyStatistics>> GetDailyStatisticsAsync(DateTime startDate, DateTime endDate);
    Task<FocusFlow.Core.Domain.Models.WeeklyStatistics> GetWeeklyStatisticsAsync(DateTime weekStart);
    Task<FocusFlow.Core.Domain.Models.MonthlyStatistics> GetMonthlyStatisticsAsync(int year, int month);
    Task<FocusFlow.Core.Domain.Models.StreakInfo> GetCurrentStreakAsync();
    Task<FocusFlow.Core.Domain.Models.AverageSessionStats> GetAverageSessionStatsAsync(Guid? subjectId);
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetTopSessionsAsync(int count, Guid? subjectId = null);
    Task<FocusFlow.Core.Domain.Models.TimeDistributionStats> GetTimeDistributionAsync(DateTime startDate, DateTime endDate);
    Task<Dictionary<DateTime, int>> GetDailyFocusMinutesAsync(DateTime startDate, DateTime endDate);
}

public interface ISyncRepository
{
    Task<int> GetPendingSyncCountAsync();
    Task UpdateLastSyncTimeAsync(DateTime lastSyncTime);
    Task<List<SyncConflict>> GetConflictsAsync();
    Task ResolveConflictAsync(Guid conflictId, ConflictResolution resolution);
    Task SaveAutoBackupSettingsAsync(int intervalHours, int maxBackups);
}

public interface IFirebaseSyncClient
{
    Task<bool> TestConnectionAsync(string projectId, string apiKey, string authDomain);
    Task SyncAsync(Action<SyncProgress> progressCallback);
}

public interface ILanSyncManager
{
    Task<List<LanDevice>> DiscoverDevicesAsync();
    Task<bool> StartAsync(int port);
    Task StopAsync();
    Task<bool> IsActiveAsync();
    Task SyncAsync(Action<SyncProgress> progressCallback);
}

public interface IBackupRepository
{
    Task<FocusFlow.Core.Domain.Models.BackupInfo> SaveBackupInfoAsync(FocusFlow.Core.Domain.Models.BackupInfo backupInfo);
    Task<List<FocusFlow.Core.Domain.Models.BackupInfo>> GetBackupsAsync();
    Task<FocusFlow.Core.Domain.Models.BackupInfo?> GetBackupAsync(Guid id);
    Task DeleteBackupAsync(Guid id);
    Task SaveAutoBackupSettingsAsync(int intervalHours, int maxBackups);
}

public interface IAIProviderRepository
{
    Task<List<AIProvider>> GetAllAsync();
    Task<AIProvider?> GetByIdAsync(Guid id);
    Task<AIProvider?> GetDefaultAsync();
    Task<AIProvider> AddAsync(AIProvider provider);
    Task<AIProvider> UpdateAsync(AIProvider provider);
    Task DeleteAsync(Guid id);
    Task SetDefaultAsync(Guid id);
}

public interface ISettingsRepository
{
    Task<T?> GetAsync<T>(string key, T? defaultValue = default) where T : struct;
    Task<string?> GetStringAsync(string key, string? defaultValue = null);
    Task SetAsync<T>(string key, T value);
    Task SetStringAsync(string key, string? value);
    Task<bool> ContainsKeyAsync(string key);
    Task RemoveAsync(string key);
    Task ClearAsync();
    Task<Dictionary<string, object>> GetAllAsync();
    Task SaveAllAsync(Dictionary<string, object> settings);
}

public interface ISessionRepository
{
    Task<FocusFlow.Core.Domain.Models.FocusSession?> GetByIdAsync(string id);
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetSessionsAsync(DateTime startDate, DateTime endDate);
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetRecentSessionsAsync(long? subjectId, int count);
    Task<FocusFlow.Core.Domain.Models.FocusSession> AddAsync(FocusFlow.Core.Domain.Models.FocusSession session);
    Task<FocusFlow.Core.Domain.Models.FocusSession> UpdateAsync(FocusFlow.Core.Domain.Models.FocusSession session);
    Task DeleteAsync(string id);
    Task<FocusFlow.Core.Domain.Models.FocusSession?> GetActiveSessionAsync();
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetUpcomingSessionsAsync(int count);
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetSessionsBySubjectAsync(long subjectId, DateTime startDate, DateTime endDate);
}

public interface ISessionService
{
    Task<FocusFlow.Core.Domain.Models.FocusSession?> GetSessionAsync(Guid id);
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetSessionsAsync(DateTime startDate, DateTime endDate);
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetRecentSessionsAsync(Guid? subjectId, int count);
    Task<FocusFlow.Core.Domain.Models.FocusSession> CreateAsync(FocusFlow.Core.Domain.Models.FocusSession session);
    Task<FocusFlow.Core.Domain.Models.FocusSession> UpdateAsync(FocusFlow.Core.Domain.Models.FocusSession session);
    Task DeleteAsync(Guid id);
    Task<FocusFlow.Core.Domain.Models.FocusSession?> GetActiveSessionAsync();
    Task<FocusFlow.Core.Domain.Models.FocusSession> StartSessionAsync(FocusFlow.Core.Domain.Models.FocusSession session);
    Task<FocusFlow.Core.Domain.Models.FocusSession> PauseSessionAsync(Guid sessionId);
    Task<FocusFlow.Core.Domain.Models.FocusSession> ResumeSessionAsync(Guid sessionId);
    Task<FocusFlow.Core.Domain.Models.FocusSession> EndSessionAsync(Guid sessionId);
    Task<FocusFlow.Core.Domain.Models.FocusSession> CancelSessionAsync(Guid sessionId);
    Task AddPhaseAsync(Guid sessionId, FocusFlow.Core.Domain.Models.SessionPhase phase);
    Task UpdatePhaseAsync(Guid sessionId, FocusFlow.Core.Domain.Models.SessionPhase phase);
    Task AddTaskAsync(Guid sessionId, FocusFlow.Core.Domain.Models.StudyTaskEntity task);
    Task UpdateTaskAsync(Guid sessionId, FocusFlow.Core.Domain.Models.StudyTaskEntity task);
    Task<List<FocusFlow.Core.Domain.Models.FocusSession>> GetSessionsBySubjectAsync(Guid subjectId, DateTime startDate, DateTime endDate);
}

public interface IEarnedBreakCalculator
{
    Task<TimeSpan> CalculateEarnedBreakAsync(TimeSpan sessionDuration, SessionMode mode);
    int CalculateEarnedBreakMinutes(TimeSpan sessionDuration, SessionMode mode);
}

public enum SessionPhaseType
{
    Focus,
    ShortBreak,
    LongBreak,
    Preparation,
    WrapUp
}

public interface IStudyCalendarEngine
{
    Task<List<CoreModels.RecurringSchedule>> GetRecurringSchedulesAsync();
    Task<List<CoreModels.Holiday>> GetIndianHolidaysAsync(int year);
    Task<CoreModels.RecurringSchedule> CreateRecurringScheduleAsync(CoreModels.RecurringSchedule schedule);
    Task<CoreModels.Holiday> CreateIndianHolidayAsync(CoreModels.Holiday holiday);
    Task UpdateRecurringScheduleAsync(CoreModels.RecurringSchedule schedule);
    Task UpdateIndianHolidayAsync(CoreModels.Holiday holiday);
    Task DeleteRecurringScheduleAsync(Guid id);
    Task DeleteIndianHolidayAsync(Guid id);
}

public interface IRecurringScheduleRepository
{
    Task<List<CoreModels.RecurringSchedule>> GetAllAsync();
    Task<CoreModels.RecurringSchedule?> GetByIdAsync(Guid id);
    Task<CoreModels.RecurringSchedule> CreateAsync(CoreModels.RecurringSchedule schedule);
    Task<CoreModels.RecurringSchedule> UpdateAsync(CoreModels.RecurringSchedule schedule);
    Task DeleteAsync(Guid id);
}

public interface IHolidayRepository
{
    Task<List<CoreModels.Holiday>> GetAllAsync();
    Task<CoreModels.Holiday?> GetByIdAsync(Guid id);
    Task<List<CoreModels.Holiday>> GetByYearAsync(int year);
    Task<CoreModels.Holiday> CreateAsync(CoreModels.Holiday holiday);
    Task<CoreModels.Holiday> UpdateAsync(CoreModels.Holiday holiday);
    Task DeleteAsync(Guid id);
}

public interface IBlockRuleRepository
{
    Task<List<BlockRule>> GetAllAsync();
    Task<BlockRule?> GetByIdAsync(Guid id);
    Task<BlockRule> CreateAsync(BlockRule rule);
    Task<BlockRule> UpdateAsync(BlockRule rule);
    Task DeleteAsync(Guid id);
}

public interface INativeMessagingHost
{
    bool IsExtensionEnabled { get; }
    Task<bool> EnableExtensionAsync();
    Task<bool> DisableExtensionAsync();
    Task<bool> TestConnectionAsync();
    Task<bool> StartAsync();
    Task<bool> StopAsync();
}

// ============================================================
// Dialog and Notification DTOs
// ============================================================

public enum MessageType
{
    Info,
    Success,
    Warning,
    Error
}

public enum NotificationType
{
    Info,
    Success,
    Warning,
    Error
}

public class FileDialogOptions
{
    public string Title { get; set; } = "";
    public string Filter { get; set; } = "All Files|*.*";
    public string InitialDirectory { get; set; } = "";
    public string DefaultFileName { get; set; } = "";
    public bool Multiselect { get; set; } = false;
    public bool SaveMode { get; set; } = false;
}

public class FileDialogResult
{
    public bool Success { get; set; }
    public string? FilePath { get; set; }
    public string[]? FilePaths { get; set; }
}

public class FolderDialogOptions
{
    public string Title { get; set; } = "";
    public string InitialDirectory { get; set; } = "";
}

public class FolderDialogResult
{
    public bool Success { get; set; }
    public string? FolderPath { get; set; }
}

// ============================================================
// Update DTOs
// ============================================================

public class UpdateInfo
{
    public string Version { get; set; } = "";
    public string ReleaseNotes { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public bool IsMandatory { get; set; } = false;
    public DateTime ReleaseDate { get; set; }
}

public class UpdateCheckResult
{
    public bool HasUpdate { get; set; }
    public string Version { get; set; } = "";
    public string ReleaseNotes { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public bool IsMandatory { get; set; }
}
