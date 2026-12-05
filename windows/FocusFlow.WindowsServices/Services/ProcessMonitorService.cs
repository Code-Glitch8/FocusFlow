namespace FocusFlow.WindowsServices.Services;

using FocusFlow.Core.Domain.Models;
using FocusFlow.Core.Domain.Services;
using FocusFlow.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Management;
using System.Net.Sockets;
using System.IO;
using System.Security.Cryptography;

public class ProcessMonitorService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ProcessMonitorService> _logger;
    private readonly TimeSpan _checkInterval = TimeSpan.FromSeconds(2);
    private readonly HashSet<int> _blockedProcessIds = new();
    private volatile bool _isSessionActive = false;
    private BlockPolicyConfig _currentConfig = new BlockPolicyConfig(
        Mode: BlockMode.SELECTED,
        BlockedApps: Array.Empty<string>(),
        AllowedApps: Array.Empty<string>(),
        YouTubeAllowlistPatterns: Array.Empty<string>(),
        EnableBrowserExtension: false);

    public ProcessMonitorService(
        IServiceScopeFactory scopeFactory,
        ILogger<ProcessMonitorService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public void SetSessionActive(bool active, BlockPolicyConfig? config = null)
    {
        _isSessionActive = active;
        if (config != null)
            _currentConfig = config;

        if (!active)
        {
            lock (_blockedProcessIds)
                _blockedProcessIds.Clear();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Process Monitor Service started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (_isSessionActive)
                {
                    await CheckAndBlockProcessesAsync(stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in process monitoring loop");
            }

            try
            {
                await Task.Delay(_checkInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Process Monitor Service stopped");
    }

    private async Task CheckAndBlockProcessesAsync(CancellationToken ct)
    {
        var processes = Process.GetProcesses();
        foreach (var process in processes)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                var processName = process.ProcessName;
                if (!ShouldBlock(process))
                    continue;

                bool firstDetection;
                lock (_blockedProcessIds)
                    firstDetection = _blockedProcessIds.Add(process.Id);

                if (!firstDetection)
                    continue;

                _logger.LogInformation("Closing selected distracting process: {ProcessName} (PID {ProcessId})", processName, process.Id);

                // CloseMainWindow asks a normal desktop application to exit and lets it
                // display its own unsaved-work prompts. This service never force-kills apps.
                var closeRequested = false;
                try
                {
                    closeRequested = process.CloseMainWindow();
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Could not request a graceful close for {ProcessName}.", processName);
                }

                if (!closeRequested)
                {
                    _logger.LogInformation(
                        "No closeable main window was available for {ProcessName}; leaving the process running.",
                        processName);
                }

                await NotifyBlockedAsync(processName, processName, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Process may have exited during monitoring.");
            }
            finally
            {
                process.Dispose();
            }
        }

        var liveIds = Process.GetProcesses().Select(process =>
        {
            using (process) return process.Id;
        }).ToHashSet();
        lock (_blockedProcessIds)
            _blockedProcessIds.RemoveWhere(id => !liveIds.Contains(id));
    }

    private bool ShouldBlock(Process process)
    {
        var processName = process.ProcessName;
        if (IsSystemProcess(processName) || IsFocusFlowProcess(processName))
            return false;

        var configured = _currentConfig.BlockedApps ?? Array.Empty<string>();
        if (configured.Count == 0)
            return false;

        var identifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            NormalizeProcessIdentifier(processName)
        };

        try
        {
            var path = process.MainModule?.FileName;
            if (!string.IsNullOrWhiteSpace(path))
            {
                identifiers.Add(NormalizeProcessIdentifier(path));
                identifiers.Add(NormalizeProcessIdentifier(Path.GetFileNameWithoutExtension(path)));
            }
        }
        catch
        {
            // Some system/other-user processes deny MainModule access.
        }

        return configured.Any(value =>
            identifiers.Contains(NormalizeProcessIdentifier(value)) ||
            identifiers.Contains(NormalizeProcessIdentifier(Path.GetFileNameWithoutExtension(value))));
    }

    private static string NormalizeProcessIdentifier(string value)
    {
        var candidate = value.Trim().Trim('"');
        candidate = Path.GetFileName(candidate);
        return Path.GetFileNameWithoutExtension(candidate);
    }

    private static bool IsFocusFlowProcess(string processName) =>
        processName.Equals("FocusFlow", StringComparison.OrdinalIgnoreCase);

    private bool IsSystemProcess(string processName)
    {
        // These processes are deliberately never targeted by app blocking.
        // Windows desktop shell, security, service, input and graphics processes are protected.
        return WindowsSystemProcesses.Contains(processName);
    }

    private static readonly HashSet<string> WindowsSystemProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "system", "registry", "smss", "csrss", "wininit", "winlogon", "services",
        "lsass", "lsm", "svchost", "spoolsv", "taskhost", "taskhostw", "dwm",
        "explorer", "taskmgr", "conhost", "fontdrvhost", "memory compression",
        "system idle process", "sihost", "ctfmon", "runtimebroker", "dllhost",
        "audiodg", "securityhealthservice", "securityhealthsystray", "wudfhost",
        "searchhost", "startmenuexperiencehost", "shellexperiencehost", "applicationframehost"
    };

    private bool IsSystemProcess(string processName)
    {
        var systemProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "system", "registry", "smss", "csrss", "wininit", "services", "lsass",
            "lsm", "svchost", "spoolsv", "taskhost", "dwm", "explorer", "taskmgr",
            "conhost", "fontdrvhost", "memory compression", "system idle process"
        };

        return systemProcesses.Contains(processName);
    }

    private string GetPackageName(Process process)
    {
        try
        {
            // For UWP/Store apps, try to get package family name
            var mainModule = process.MainModule;
            if (mainModule != null)
            {
                var fileName = mainModule.FileName;
                var fileVersionInfo = mainModule.FileVersionInfo;

                // Try to get package family name from AppUserModelId
                // This is a simplified version - in production would use GetApplicationUserModelId
                return fileVersionInfo?.ProductName ?? process.ProcessName;
            }
        }
        catch
        {
            // Access denied or process exited
        }

        return process.ProcessName;
    }

    private async Task NotifyBlockedAsync(string packageName, string processName, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var blockedRepo = scope.ServiceProvider.GetRequiredService<IBlockedAppRepository>();

        // Ensure blocked app is in database
        var existing = (await blockedRepo.GetAllAsync()).FirstOrDefault(a => a.ProcessName.Equals(packageName, StringComparison.OrdinalIgnoreCase));
        if (existing == null)
        {
            await blockedRepo.AddAsync(new BlockedApp
            {
                Id = Guid.NewGuid(),
                Name = processName,
                ProcessName = packageName,
                Action = BlockRuleAction.Block,
                Schedule = BlockRuleSchedule.Always,
                IsEnabled = true,
                AddedAt = DateTime.UtcNow,
                TimesBlocked = 1,
                BlockReason = "Auto-detected distracting process"
            });
        }
        else
        {
            existing.TimesBlocked++;
            await blockedRepo.UpdateAsync(existing);
        }

        // Could raise an event here for UI notification
    }
}

public class FloatingTimerService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<FloatingTimerService> _logger;
    private readonly TimeSpan _updateInterval = TimeSpan.FromMilliseconds(500);
    private IFocusSessionRepository? _sessionRepo;

    public FloatingTimerService(
        IServiceScopeFactory scopeFactory,
        ILogger<FloatingTimerService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public event Action<SessionTimeSnapshot>? TimerUpdated;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var scope = _scopeFactory.CreateScope();
        _sessionRepo = scope.ServiceProvider.GetRequiredService<IFocusSessionRepository>();

        _logger.LogInformation("Floating Timer Service started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var activeSession = await _sessionRepo.GetActiveSessionAsync();
                if (activeSession != null)
                {
                    var snapshot = SessionClock.ComputeSnapshot(activeSession, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    TimerUpdated?.Invoke(snapshot);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating floating timer");
            }

            try
            {
                await Task.Delay(_updateInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Floating Timer Service stopped");
    }
}

public class BreakNotificationService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BreakNotificationService> _logger;
    private readonly TimeSpan _checkInterval = TimeSpan.FromSeconds(10);

    public BreakNotificationService(
        IServiceScopeFactory scopeFactory,
        ILogger<BreakNotificationService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public event Action<string, bool>? BreakStateChanged; // sessionId, isBreakStarting

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Break Notification Service started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var sessionRepo = scope.ServiceProvider.GetRequiredService<IFocusSessionRepository>();

                var activeSession = await sessionRepo.GetActiveSessionAsync();
                if (activeSession != null && activeSession.BreakEndsAt.HasValue)
                {
                    var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    var breakEndsAt = activeSession.BreakEndsAt.Value;

                    if (now >= breakEndsAt && activeSession.Status != SessionStatus.Completed)
                    {
                        // Break ended, notify
                        BreakStateChanged?.Invoke(activeSession.Id, false);
                    }
                    else if (activeSession.BreakStartedAt.HasValue && now >= activeSession.BreakStartedAt.Value && activeSession.Status == SessionStatus.Active)
                    {
                        // Break started, notify
                        BreakStateChanged?.Invoke(activeSession.Id, true);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking break state");
            }

            try
            {
                await Task.Delay(_checkInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Break Notification Service stopped");
    }
}

public class LanSyncService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<LanSyncService> _logger;
    private readonly TimeSpan _syncInterval = TimeSpan.FromMinutes(5);
    private UdpClient? _udpClient;
    private const int LanSyncPort = 51827;
    private string _deviceId = Guid.NewGuid().ToString();

    public LanSyncService(
        IServiceScopeFactory scopeFactory,
        ILogger<LanSyncService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("LAN Sync Service started on port {Port}", LanSyncPort);

        try
        {
            _udpClient = new UdpClient(LanSyncPort) { EnableBroadcast = true };

            // Start listening
            _ = Task.Run(() => ListenForPeersAsync(stoppingToken), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await BroadcastPresenceAsync(stoppingToken);
                    await PerformSyncAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error in LAN sync cycle");
                }

                try
                {
                    await Task.Delay(_syncInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to start LAN sync service");
        }
        finally
        {
            _udpClient?.Close();
            _logger.LogInformation("LAN Sync Service stopped");
        }
    }

    private async Task ListenForPeersAsync(CancellationToken ct)
    {
        if (_udpClient == null) return;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = await _udpClient.ReceiveAsync(ct);
                var message = System.Text.Encoding.UTF8.GetString(result.Buffer);

                // Parse peer announcement
                HandlePeerMessage(result.RemoteEndPoint, message);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Error receiving LAN message");
            }
        }
    }

    private void HandlePeerMessage(System.Net.IPEndPoint endpoint, string message)
    {
        // Parse JSON message from peer
        // Could trigger sync with this peer
        _logger.LogDebug("Received LAN message from {Endpoint}: {Message}", endpoint, message);
    }

    private async Task BroadcastPresenceAsync(CancellationToken ct)
    {
        if (_udpClient == null) return;

        var message = System.Text.Json.JsonSerializer.Serialize(new
        {
            type = "presence",
            deviceId = _deviceId,
            timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            capabilities = new[] { "sessions", "tasks", "settings" }
        });

        var bytes = System.Text.Encoding.UTF8.GetBytes(message);
        var broadcastEndpoint = new System.Net.IPEndPoint(System.Net.IPAddress.Broadcast, LanSyncPort);

        await _udpClient.SendAsync(bytes, broadcastEndpoint, ct);
    }

    private async Task PerformSyncAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var syncRepo = scope.ServiceProvider.GetRequiredService<ISyncMetadataRepository>();

        // Get pending changes and sync with peers
        // Implementation would sync data via TCP connections to known peers
        _logger.LogDebug("Performing LAN sync");
    }
}

public class BackupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BackupService> _logger;
    private readonly TimeSpan _checkInterval = TimeSpan.FromHours(1);

    public BackupService(
        IServiceScopeFactory scopeFactory,
        ILogger<BackupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public event Action<string>? BackupCompleted; // file path
    public event Action<string>? BackupFailed; // error message

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Backup Service started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var settingsRepo = scope.ServiceProvider.GetRequiredService<ISettingsRepository>();

                var autoBackup = await settingsRepo.GetAsync<bool>("backup_auto");
                if (autoBackup)
                {
                    var frequencyDays = await settingsRepo.GetAsync<int>("backup_frequency_days");
                    var lastBackup = await GetLastBackupTimeAsync(scope.ServiceProvider);

                    if (lastBackup == null || DateTimeOffset.UtcNow - lastBackup.Value > TimeSpan.FromDays(frequencyDays))
                    {
                        await CreateBackupAsync(scope.ServiceProvider, stoppingToken);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in backup service");
                BackupFailed?.Invoke(ex.Message);
            }

            try
            {
                await Task.Delay(_checkInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Backup Service stopped");
    }

    private async Task<DateTimeOffset?> GetLastBackupTimeAsync(IServiceProvider services)
    {
        var backupRepo = services.GetRequiredService<IBackupRecordRepository>();
        var backups = await backupRepo.GetAllAsync();
        var latest = backups.FirstOrDefault();

        if (latest != null)
            return DateTimeOffset.FromUnixTimeMilliseconds(latest.CreatedAt);

        return null;
    }

    private async Task CreateBackupAsync(IServiceProvider services, CancellationToken ct)
    {
        var backupRepo = services.GetRequiredService<IBackupRecordRepository>();
        var context = services.GetRequiredService<FocusFlow.Infrastructure.Data.FocusFlowDbContext>();
        var sourcePath = context.Database.GetDbConnection().DataSource;
        if (string.IsNullOrWhiteSpace(sourcePath) || sourcePath.Equals(":memory:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Automatic backup requires a file-backed SQLite database.");

        var backupDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FocusFlow", "Backups");
        Directory.CreateDirectory(backupDir);

        var fileName = $"focusflow_backup_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss}.sqlite";
        var filePath = Path.Combine(backupDir, fileName);

        await using (var source = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = sourcePath, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly }.ToString()))
        await using (var destination = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = filePath }.ToString()))
        {
            await source.OpenAsync(ct);
            await destination.OpenAsync(ct);
            source.BackupDatabase(destination);
        }

        var fileInfo = new FileInfo(filePath);
        var checksum = await ComputeChecksumAsync(filePath, ct);
        var record = new BackupRecordEntity
        {
            Id = Guid.NewGuid().ToString(),
            FilePath = filePath,
            CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            SizeBytes = fileInfo.Length,
            Checksum = checksum,
            Type = BackupType.Full
        };
        await backupRepo.AddAsync(record);
        BackupCompleted?.Invoke(filePath);
        _logger.LogInformation("Automatic SQLite backup created: {FilePath} ({Size} bytes)", filePath, fileInfo.Length);
    }

    private async Task<string> ComputeChecksumAsync(string filePath, CancellationToken ct)
    {
        using var sha256 = System.Security.Cryptography.SHA256.Create();
        using var stream = File.OpenRead(filePath);
        var hash = await sha256.ComputeHashAsync(stream, ct);
        return Convert.ToHexString(hash);
    }
}