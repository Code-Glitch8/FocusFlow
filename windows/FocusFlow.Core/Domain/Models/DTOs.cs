namespace FocusFlow.Core.Domain.Models;

public class BackupInfo
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string FileName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public long SizeBytes { get; set; }
    public string Type { get; set; } = "";
    public bool IsEncrypted { get; set; }
    public bool IsCloudBackup { get; set; }
    public double PercentComplete { get; set; }
    public string Message { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsValid { get; set; } = true;
}

public class BackupProgress
{
    public int TotalItems { get; set; }
    public int CompletedItems { get; set; }
    public string CurrentItem { get; set; } = "";
    public double PercentComplete { get; set; }
    public string Message { get; set; } = "";
}

public class BackupResult
{
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public string? BackupName { get; set; }
}

public class BackupVerificationResult
{
    public bool IsValid { get; set; }
    public string? ErrorMessage { get; set; }
}

public class BackupLogEntry
{
    public DateTime Timestamp { get; set; }
    public string Level { get; set; } = "";
    public string Message { get; set; } = "";
}

public enum BackupType
{
    Full,
    Incremental,
    SchemaOnly
}

public enum CompressionLevel
{
    None,
    Fast,
    Optimal,
    Maximum
}

public class SyncProgress
{
    public int TotalItems { get; set; }
    public int CompletedItems { get; set; }
    public string CurrentItem { get; set; } = "";
    public double ProgressPercent => TotalItems > 0 ? (double)CompletedItems / TotalItems * 100 : 0;
}

public class SyncStatus
{
    public bool IsSyncing { get; set; }
    public DateTime? LastSyncTime { get; set; }
    public int PendingItems { get; set; }
    public string StatusMessage { get; set; } = "";
}

public class BlockingStatus
{
    public bool IsActive { get; set; }
    public int BlockedCountToday { get; set; }
    public TimeSpan FocusTimeProtected { get; set; }
    public string StatusMessage { get; set; } = "";
}

public class SyncConflict
{
    public Guid Id { get; set; }
    public string EntityType { get; set; } = "";
    public Guid EntityId { get; set; }
    public string LocalVersion { get; set; } = "";
    public string RemoteVersion { get; set; } = "";
    public DateTime ConflictTime { get; set; }
}

public enum ConflictResolution
{
    KeepLocal,
    KeepRemote,
    Merge
}

public class LanDevice
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public int Port { get; set; }
    public bool IsConnected { get; set; }
    public DateTime LastSeen { get; set; }
}

public class SyncDevice
{
    public Guid DeviceId { get; set; }
    public string DeviceName { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime LastSync { get; set; }
    public int PendingChanges { get; set; }
    public bool IsCurrentDevice { get; set; }
}

public class UpdateCheckResult
{
    public bool HasUpdate { get; set; }
    public string Version { get; set; } = "";
    public string ReleaseNotes { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public bool IsMandatory { get; set; }
}

public class UpdateInfo
{
    public string Version { get; set; } = "";
    public string ReleaseNotes { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public bool IsMandatory { get; set; }
    public DateTime ReleaseDate { get; set; }
}

public class AIProviderTestResult
{
    public bool Success { get; set; }
    public string Response { get; set; } = "";
    public string Error { get; set; } = "";
}

public class ChatMessage
{
    public string Role { get; set; } = "";
    public string Content { get; set; } = "";
}

public class AIProvider
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public AiProviderType ProviderType { get; set; }
    public string BaseUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "";
    public bool IsDefault { get; set; }
    public bool IsEnabled { get; set; } = true;
    public int Priority { get; set; }
    public bool SupportsStreaming { get; set; }
    public bool SupportsFunctions { get; set; }
    public int MaxTokens { get; set; } = 4096;
    public double Temperature { get; set; } = 0.7;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public enum NotificationType
{
    Info,
    Success,
    Warning,
    Error
}

public class FileDialogResult
{
    public bool Success { get; set; }
    public string? FilePath { get; set; }
    public string[]? FilePaths { get; set; }
}

public class FileDialogOptions
{
    public string Title { get; set; } = "";
    public string Filter { get; set; } = "All Files|*.*";
    public string? InitialDirectory { get; set; }
    public bool Multiselect { get; set; }
    public bool SaveMode { get; set; }
    public string? DefaultFileName { get; set; }
}

public class FolderDialogResult
{
    public bool Success { get; set; }
    public string? FolderPath { get; set; }
}

public class FolderDialogOptions
{
    public string Title { get; set; } = "";
    public string? InitialDirectory { get; set; }
}

public enum MessageType
{
    Info,
    Success,
    Warning,
    Error
}

public class RecurringSchedule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public RecurringScheduleType Type { get; set; }
    public List<DayOfWeek> DaysOfWeek { get; set; } = new();
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public Guid? SubjectId { get; set; }
    public string Color { get; set; } = "#2196F3";
    public bool IsEnabled { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public enum RecurringScheduleType
{
    School,
    PW,
    Custom
}

public class Holiday
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public DateTime Date { get; set; }
    public bool IsNational { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}