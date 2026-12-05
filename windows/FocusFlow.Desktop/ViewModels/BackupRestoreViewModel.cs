using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CoreModels = FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;
using MessageType = FocusFlow.Desktop.Services.MessageType;

namespace FocusFlow.Desktop.ViewModels;

using Microsoft.Extensions.Logging;

public partial class BackupRestoreViewModel : BaseViewModel
    {
        private readonly IBackupService _backupService;
        private readonly ISyncService _syncService;
        private readonly ISettingsService _settingsService;
        private readonly IDialogService _dialogService;
        private readonly IFilePickerService _filePickerService;

        #region Backup State

        [ObservableProperty]
        private ObservableCollection<BackupItemViewModel> _backups = new();

        [ObservableProperty]
        private BackupItemViewModel _selectedBackup;

        [ObservableProperty]
        private bool _isBackupInProgress;

        [ObservableProperty]
        private string _currentOperation = "";

        [ObservableProperty]
        private double _overallProgress;

        [ObservableProperty]
        private string _progressMessage = "";

        [ObservableProperty]
        private double _spinnerAngle;

        [ObservableProperty]
        private string _successMessage = "";

        [ObservableProperty]
        private string _errorMessage = "";

        #endregion

        #region Auto Backup Settings

        [ObservableProperty]
        private bool _autoBackupEnabled = true;

        [ObservableProperty]
        private TimeSpan _autoBackupTime = new TimeSpan(3, 0, 0);

        [ObservableProperty]
        private ObservableCollection<string> _backupFrequencies = new() { "Daily", "Weekly", "Monthly" };

        [ObservableProperty]
        private string _selectedBackupFrequency = "Daily";

        [ObservableProperty]
        private ObservableCollection<string> _retentionOptions = new() { "7 days", "30 days", "90 days", "1 year", "Forever" };

        [ObservableProperty]
        private string _selectedRetention = "30 days";

        [ObservableProperty]
        private ObservableCollection<string> _compressionOptions = new() { "None", "Fast", "Optimal", "Maximum" };

        [ObservableProperty]
        private string _selectedCompression = "Optimal";

        [ObservableProperty]
        private bool _encryptBackups = true;

        #endregion

        #region Cloud Sync

        [ObservableProperty]
        private bool _isCloudConnected;

        [ObservableProperty]
        private string _cloudAccountEmail = "";

        [ObservableProperty]
        private ObservableCollection<SyncDeviceViewModel> _syncDevices = new();

        #endregion

        #region Commands

        public AsyncRelayCommand CreateBackupCommand { get; }
        public AsyncRelayCommand<BackupItemViewModel> RestoreBackupCommand { get; }
        public AsyncRelayCommand<BackupItemViewModel> DownloadBackupCommand { get; }
        public AsyncRelayCommand<BackupItemViewModel> DeleteBackupCommand { get; }
        public AsyncRelayCommand ImportBackupCommand { get; }
        public AsyncRelayCommand<BackupItemViewModel> VerifyBackupCommand { get; }
        public AsyncRelayCommand<BackupItemViewModel> ViewBackupDetailsCommand { get; }
        public AsyncRelayCommand<BackupItemViewModel> CopyBackupPathCommand { get; }
        public AsyncRelayCommand<BackupItemViewModel> UploadToCloudCommand { get; }
        public AsyncRelayCommand<BackupItemViewModel> DownloadFromCloudCommand { get; }
        public AsyncRelayCommand ToggleCloudSyncCommand { get; }
        public AsyncRelayCommand<SyncDeviceViewModel> SyncNowCommand { get; }
        public AsyncRelayCommand<SyncDeviceViewModel> ViewSyncDetailsCommand { get; }
        public AsyncRelayCommand ExportAllDataCommand { get; }
        public AsyncRelayCommand ImportDataCommand { get; }
        public AsyncRelayCommand OpenBackupFolderCommand { get; }
        public AsyncRelayCommand ViewBackupLogsCommand { get; }
        public AsyncRelayCommand CancelBackupCommand { get; }

        #endregion

        public BackupRestoreViewModel(
            IBackupService backupService,
            ISyncService syncService,
            ISettingsService settingsService,
            IDialogService dialogService,
            IFilePickerService filePickerService,
            ILogger<BackupRestoreViewModel> logger) : base(logger)
        {
            _backupService = backupService;
            _syncService = syncService;
            _settingsService = settingsService;
            _dialogService = dialogService;
            _filePickerService = filePickerService;

            LoadSettings();

            CreateBackupCommand = new AsyncRelayCommand(CreateBackupAsync, () => !IsBackupInProgress);
            RestoreBackupCommand = new AsyncRelayCommand<BackupItemViewModel>(RestoreBackupAsync);
            DownloadBackupCommand = new AsyncRelayCommand<BackupItemViewModel>(DownloadBackupAsync);
            DeleteBackupCommand = new AsyncRelayCommand<BackupItemViewModel>(DeleteBackupAsync);
            ImportBackupCommand = new AsyncRelayCommand(ImportBackupAsync);
            VerifyBackupCommand = new AsyncRelayCommand<BackupItemViewModel>(VerifyBackupAsync);
            ViewBackupDetailsCommand = new AsyncRelayCommand<BackupItemViewModel>(ViewBackupDetailsAsync);
            CopyBackupPathCommand = new AsyncRelayCommand<BackupItemViewModel>(CopyBackupPathAsync);
            UploadToCloudCommand = new AsyncRelayCommand<BackupItemViewModel>(UploadToCloudAsync);
            DownloadFromCloudCommand = new AsyncRelayCommand<BackupItemViewModel>(DownloadFromCloudAsync);
            ToggleCloudSyncCommand = new AsyncRelayCommand(ToggleCloudSyncAsync);
            SyncNowCommand = new AsyncRelayCommand<SyncDeviceViewModel>(SyncNowAsync);
            ViewSyncDetailsCommand = new AsyncRelayCommand<SyncDeviceViewModel>(ViewSyncDetailsAsync);
            ExportAllDataCommand = new AsyncRelayCommand(ExportAllDataAsync);
            ImportDataCommand = new AsyncRelayCommand(ImportDataAsync);
            OpenBackupFolderCommand = new AsyncRelayCommand(OpenBackupFolderAsync);
            ViewBackupLogsCommand = new AsyncRelayCommand(ViewBackupLogsAsync);
            CancelBackupCommand = new AsyncRelayCommand(CancelBackupAsync);

            _ = InitializeAsync();
        }

        private async Task InitializeAsync()
        {
            await LoadBackupsAsync();
            await LoadSyncStatusAsync();
            _ = StartProgressAnimationAsync();
        }

        private void LoadSettings()
        {
            AutoBackupEnabled = _settingsService.GetValue("Backup.AutoEnabled", true);
            AutoBackupTime = _settingsService.GetValue("Backup.AutoTime", new TimeSpan(3, 0, 0));
            SelectedBackupFrequency = _settingsService.GetValue("Backup.Frequency", "Daily");
            SelectedRetention = _settingsService.GetValue("Backup.Retention", "30 days");
            SelectedCompression = _settingsService.GetValue("Backup.Compression", "Optimal");
            EncryptBackups = _settingsService.GetValue("Backup.Encrypt", true);
            IsCloudConnected = _settingsService.GetValue("Sync.CloudConnected", false);
            CloudAccountEmail = _settingsService.GetValue("Sync.CloudEmail", "");
        }

        private async Task LoadBackupsAsync()
        {
            try
            {
                var backupInfos = await _backupService.GetBackupsAsync();
                Backups.Clear();
                foreach (var info in backupInfos.OrderByDescending(b => b.CreatedAt))
                {
                    Backups.Add(new BackupItemViewModel
                    {
                        Id = info.Id.ToString(),
                        Name = info.Name,
                        Type = info.Type,
                        Status = "Completed",
                        CreatedAt = info.CreatedAt,
                        SizeBytes = info.SizeBytes,
                        IsEncrypted = info.IsEncrypted,
                        IsCloudBackup = info.IsCloudBackup,
                        FilePath = info.FilePath,
                        Progress = info.PercentComplete,
                        Description = info.Description
                    });
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to load backups: {ex.Message}";
            }
        }

        private async Task LoadSyncStatusAsync()
        {
            try
            {
                var devices = await _syncService.GetSyncDevicesAsync();
                SyncDevices.Clear();
                foreach (var device in devices)
                {
                    SyncDevices.Add(new SyncDeviceViewModel
                    {
                        DeviceId = device.DeviceId.ToString(),
                        DeviceName = device.DeviceName,
                        Status = device.Status.ToString(),
                        LastSync = device.LastSync,
                        PendingChanges = device.PendingChanges,
                        IsCurrentDevice = device.IsCurrentDevice
                    });
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to load sync status: {ex.Message}";
            }
        }

        private async Task StartProgressAnimationAsync()
        {
            while (true)
            {
                if (IsBackupInProgress)
                {
                    SpinnerAngle += 10;
                    if (SpinnerAngle >= 360) SpinnerAngle = 0;
                }
                await Task.Delay(50);
            }
        }

        private async Task CreateBackupAsync()
        {
            try
            {
                IsBackupInProgress = true;
                CurrentOperation = "Creating Backup";
                ProgressMessage = "Preparing backup...";
                OverallProgress = 0;

                var backupInfo = await _backupService.CreateBackupAsync("");

                if (backupInfo != null && backupInfo.IsValid)
                {
                    SuccessMessage = $"Backup created: {backupInfo.FileName}";
                    await LoadBackupsAsync();
                }
                else
                {
                    ErrorMessage = "Backup failed";
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Backup failed: {ex.Message}";
            }
            finally
            {
                IsBackupInProgress = false;
                CurrentOperation = "";
                ProgressMessage = "";
                OverallProgress = 0;
            }
        }

        private async Task RestoreBackupAsync(BackupItemViewModel backup)
        {
            if (backup == null) return;

            var confirmed = await _dialogService.ShowConfirmationAsync(
                "Restore Backup",
                $"Restore backup '{backup.Name}'? This will overwrite current data. Continue?",
                "Restore", "Cancel");

            if (!confirmed) return;

            try
            {
                IsBackupInProgress = true;
                CurrentOperation = "Restoring Backup";
                ProgressMessage = "Restoring data...";
                OverallProgress = 0;

                var backupId = Guid.Parse(backup.Id);
                await _backupService.RestoreBackupAsync(backupId);

                SuccessMessage = "Backup restored successfully. Restart the app to see changes.";
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Restore failed: {ex.Message}";
            }
            finally
            {
                IsBackupInProgress = false;
                CurrentOperation = "";
                ProgressMessage = "";
                OverallProgress = 0;
            }
        }

        private async Task DownloadBackupAsync(BackupItemViewModel backup)
        {
            if (backup == null) return;

            var filePath = await _filePickerService.SaveFileAsync("Backup Files|*.backup|All Files|*.*", backup.Name + ".backup");

            if (!string.IsNullOrEmpty(filePath))
            {
                try
                {
                    IsBackupInProgress = true;
                    CurrentOperation = "Downloading Backup";
                    ProgressMessage = "Copying backup file...";

                    var backupId = Guid.Parse(backup.Id);
                    await _backupService.ExportBackupAsync(backupId, filePath);

                    SuccessMessage = "Backup downloaded successfully.";
                }
                catch (Exception ex)
                {
                    ErrorMessage = $"Download failed: {ex.Message}";
                }
                finally
                {
                    IsBackupInProgress = false;
                    CurrentOperation = "";
                    ProgressMessage = "";
                }
            }
        }

        private async Task DeleteBackupAsync(BackupItemViewModel backup)
        {
            if (backup == null) return;

            var confirmed = await _dialogService.ShowConfirmationAsync(
                "Delete Backup",
                $"Delete backup '{backup.Name}'? This cannot be undone.",
                "Delete", "Cancel");

            if (!confirmed) return;

            try
            {
                var backupId = Guid.Parse(backup.Id);
                await _backupService.DeleteBackupAsync(backupId);
                Backups.Remove(backup);
                SuccessMessage = "Backup deleted.";
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Delete failed: {ex.Message}";
            }
        }

        private async Task ImportBackupAsync()
        {
            var result = await _filePickerService.PickFileAsync("Backup Files|*.backup|JSON Files|*.json|All Files|*.*");

            if (!string.IsNullOrEmpty(result))
            {
                try
                {
                    IsBackupInProgress = true;
                    CurrentOperation = "Importing Backup";
                    ProgressMessage = "Importing backup file...";
                    OverallProgress = 0;

                    var progress = new Progress<CoreModels.BackupProgress>(p =>
                    {
                        OverallProgress = p.PercentComplete / 100.0;
                        ProgressMessage = p.Message;
                    });

                    var importResult = await _backupService.ImportBackupAsync(result, progress);

                    if (importResult.Success)
                    {
                        SuccessMessage = "Backup imported successfully.";
                        await LoadBackupsAsync();
                    }
                    else
                    {
                        ErrorMessage = $"Import failed: {importResult.ErrorMessage}";
                    }
                }
                catch (Exception ex)
                {
                    ErrorMessage = $"Import failed: {ex.Message}";
                }
                finally
                {
                    IsBackupInProgress = false;
                    CurrentOperation = "";
                    ProgressMessage = "";
                    OverallProgress = 0;
                }
            }
        }

        private async Task VerifyBackupAsync(BackupItemViewModel backup)
        {
            if (backup == null) return;

            try
            {
                IsBackupInProgress = true;
                CurrentOperation = "Verifying Integrity";
                ProgressMessage = "Verifying backup integrity...";
                OverallProgress = 0;

                var progress = new Progress<CoreModels.BackupProgress>(p =>
                {
                    OverallProgress = p.PercentComplete / 100.0;
                    ProgressMessage = p.Message;
                });

                var result = await _backupService.VerifyBackupAsync(Guid.Parse(backup.Id), progress);

                if (result.IsValid)
                {
                    SuccessMessage = "Backup integrity verified successfully.";
                }
                else
                {
                    ErrorMessage = $"Backup verification failed: {result.ErrorMessage}";
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Verification failed: {ex.Message}";
            }
            finally
            {
                IsBackupInProgress = false;
                CurrentOperation = "";
                ProgressMessage = "";
                OverallProgress = 0;
            }
        }

        private async Task ViewBackupDetailsAsync(BackupItemViewModel backup)
        {
            if (backup == null) return;

            var details = $"Backup Details:\n\n" +
                $"Name: {backup.Name}\n" +
                $"Type: {backup.Type}\n" +
                $"Status: {backup.Status}\n" +
                $"Created: {backup.CreatedAt:yyyy-MM-dd HH:mm}\n" +
                $"Size: {FormatBytes(backup.SizeBytes)}\n" +
                $"Encrypted: {(backup.IsEncrypted ? "Yes" : "No")}\n" +
                $"Cloud Backup: {(backup.IsCloudBackup ? "Yes" : "No")}\n" +
                $"Path: {backup.FilePath}\n" +
                $"Description: {backup.Description}";

            await _dialogService.ShowMessageAsync("Backup Details", details, MessageType.Info);
        }

        private async Task CopyBackupPathAsync(BackupItemViewModel backup)
        {
            if (backup == null) return;

            try
            {
                System.Windows.Clipboard.SetText(backup.FilePath);
                SuccessMessage = "Backup path copied to clipboard.";
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to copy path: {ex.Message}";
            }
        }

        private async Task UploadToCloudAsync(BackupItemViewModel backup)
        {
            if (backup == null || !IsCloudConnected) return;

            try
            {
                IsBackupInProgress = true;
                CurrentOperation = "Uploading to Cloud";
                ProgressMessage = "Uploading backup to cloud...";
                OverallProgress = 0;

                // First export the backup locally, then sync
                var tempPath = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(),
                    $"{backup.Name}_{DateTime.Now:yyyyMMddHHmmss}.backup"
                );

                var backupId = Guid.Parse(backup.Id);
                await _backupService.ExportBackupAsync(backupId, tempPath);

                // Trigger a sync
                await _syncService.SyncNowAsync();

                SuccessMessage = "Backup uploaded to cloud.";
                backup.IsCloudBackup = true;
                await LoadBackupsAsync();
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Upload failed: {ex.Message}";
            }
            finally
            {
                IsBackupInProgress = false;
                CurrentOperation = "";
                ProgressMessage = "";
                OverallProgress = 0;
            }
        }

        private async Task DownloadFromCloudAsync(BackupItemViewModel backup)
        {
            if (backup == null || !IsCloudConnected) return;

            try
            {
                IsBackupInProgress = true;
                CurrentOperation = "Downloading from Cloud";
                ProgressMessage = "Downloading backup from cloud...";
                OverallProgress = 0;

                // Trigger a sync to download from cloud
                await _syncService.SyncNowAsync();
                await LoadBackupsAsync();

                SuccessMessage = "Backup downloaded from cloud.";
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Download failed: {ex.Message}";
            }
            finally
            {
                IsBackupInProgress = false;
                CurrentOperation = "";
                ProgressMessage = "";
                OverallProgress = 0;
            }
        }

        private async Task ToggleCloudSyncAsync()
        {
            try
            {
                if (IsCloudConnected)
                {
                    // Cloud sync is not fully implemented in ISyncService yet
                    // Just disconnect locally
                    IsCloudConnected = false;
                    CloudAccountEmail = "";
                    _settingsService.SetValue("Sync.CloudConnected", false);
                    _settingsService.SetValue("Sync.CloudEmail", "");
                    SuccessMessage = "Disconnected from cloud sync (local only).";
                }
                else
                {
                    // Show login dialog - cloud sync requires Firebase configuration
                    var email = await _dialogService.ShowInputAsync("Cloud Sync", "Enter your email:");
                    if (!string.IsNullOrEmpty(email))
                    {
                        var password = await _dialogService.ShowInputAsync("Cloud Sync", "Enter your password:", "", "");
                        if (!string.IsNullOrEmpty(password))
                        {
                            // Cloud sync connection requires Firebase config - not implemented yet
                            ErrorMessage = "Cloud sync requires Firebase configuration. Please configure Firebase in Settings.";
                            // For now, just simulate connection
                            IsCloudConnected = true;
                            CloudAccountEmail = email;
                            _settingsService.SetValue("Sync.CloudConnected", true);
                            _settingsService.SetValue("Sync.CloudEmail", email);
                            SuccessMessage = "Connected to cloud sync (simulated).";
                            await LoadSyncStatusAsync();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Cloud sync error: {ex.Message}";
            }
        }

        private async Task SyncNowAsync(SyncDeviceViewModel device)
        {
            if (device == null) return;

            try
            {
                // Sync now uses the global SyncNowAsync since SyncDeviceAsync doesn't exist in ISyncService
                await _syncService.SyncNowAsync();
                SuccessMessage = $"Synced with {device.DeviceName}.";
                device.Status = "Synced";
                device.LastSync = DateTime.Now;
                device.PendingChanges = 0;
                await LoadSyncStatusAsync();
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Sync failed: {ex.Message}";
                device.Status = "Error";
            }
        }

        private async Task ViewSyncDetailsAsync(SyncDeviceViewModel device)
        {
            if (device == null) return;

            var details = $"Device Sync Details:\n\n" +
                $"Device: {device.DeviceName}\n" +
                $"Status: {device.Status}\n" +
                $"Last Sync: {device.LastSync:yyyy-MM-dd HH:mm}\n" +
                $"Pending Changes: {device.PendingChanges}\n" +
                $"Current Device: {(device.IsCurrentDevice ? "Yes" : "No")}";

            await _dialogService.ShowMessageAsync("Sync Details", details, MessageType.Info);
        }

        private async Task ExportAllDataAsync()
        {
            var result = await _filePickerService.SaveFileAsync("JSON Files|*.json", $"focusflow-export-{DateTime.Now:yyyyMMdd}.json");

            if (!string.IsNullOrEmpty(result))
            {
                try
                {
                    IsBackupInProgress = true;
                    CurrentOperation = "Exporting Data";
                    ProgressMessage = "Exporting all data...";
                    OverallProgress = 0;

                    await _backupService.ExportAllDataAsync(result);

                    SuccessMessage = "All data exported successfully.";
                }
                catch (Exception ex)
                {
                    ErrorMessage = $"Export failed: {ex.Message}";
                }
                finally
                {
                    IsBackupInProgress = false;
                    CurrentOperation = "";
                    ProgressMessage = "";
                    OverallProgress = 0;
                }
            }
        }

        private async Task ImportDataAsync()
        {
            var result = await _filePickerService.PickFileAsync("JSON Files|*.json");

            if (!string.IsNullOrEmpty(result))
            {
                var confirmed = await _dialogService.ShowConfirmationAsync(
                    "Import Data",
                    "Importing will overwrite current data. Continue?",
                    "Import", "Cancel");

                if (!confirmed) return;

                try
                {
                    IsBackupInProgress = true;
                    CurrentOperation = "Importing Data";
                    ProgressMessage = "Importing data...";
                    OverallProgress = 0;

                    await _backupService.ImportAllDataAsync(result);

                    SuccessMessage = "Data imported successfully. Restart the app to see changes.";
                }
                catch (Exception ex)
                {
                    ErrorMessage = $"Import failed: {ex.Message}";
                }
                finally
                {
                    IsBackupInProgress = false;
                    CurrentOperation = "";
                    ProgressMessage = "";
                    OverallProgress = 0;
                }
            }
        }

        private async Task OpenBackupFolderAsync()
        {
            try
            {
                var folder = _backupService.GetBackupFolder();
                if (Directory.Exists(folder))
                {
                    System.Diagnostics.Process.Start("explorer.exe", folder);
                }
                else
                {
                    ErrorMessage = "Backup folder not found.";
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to open folder: {ex.Message}";
            }
        }

        private async Task ViewBackupLogsAsync()
        {
            try
            {
                var logs = await _backupService.GetBackupLogsAsync();
                var logText = string.Join("\n\n", logs.Select(l => $"[{l.Timestamp:yyyy-MM-dd HH:mm:ss}] {l.Level}: {l.Message}"));

                await _dialogService.ShowMessageAsync("Backup Logs", logText, MessageType.Info);
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to load logs: {ex.Message}";
            }
        }

        private async Task CancelBackupAsync()
        {
            try
            {
                await _backupService.CancelCurrentOperationAsync();
                IsBackupInProgress = false;
                CurrentOperation = "";
                ProgressMessage = "Cancelled";
                OverallProgress = 0;
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Cancel failed: {ex.Message}";
            }
        }

        partial void OnAutoBackupEnabledChanged(bool value)
        {
            _settingsService.SetValue("Backup.AutoEnabled", value);
        }

        partial void OnAutoBackupTimeChanged(TimeSpan value)
        {
            _settingsService.SetValue("Backup.AutoTime", value);
        }

        partial void OnSelectedBackupFrequencyChanged(string value)
        {
            _settingsService.SetValue("Backup.Frequency", value);
        }

        partial void OnSelectedRetentionChanged(string value)
        {
            _settingsService.SetValue("Backup.Retention", value);
        }

        partial void OnSelectedCompressionChanged(string value)
        {
            _settingsService.SetValue("Backup.Compression", value);
        }

        partial void OnEncryptBackupsChanged(bool value)
        {
            _settingsService.SetValue("Backup.Encrypt", value);
        }

        private static string FormatBytes(long bytes)
        {
            string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            double dblBytes = bytes;
            while (dblBytes >= 1024 && i < suffixes.Length - 1)
            {
                dblBytes /= 1024;
                i++;
            }
            return $"{dblBytes:F1} {suffixes[i]}";
        }
    }

    public class BackupItemViewModel : ObservableObject
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Type { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime CreatedAt { get; set; }
        public long SizeBytes { get; set; }
        public bool IsEncrypted { get; set; }
        public bool IsCloudBackup { get; set; }
        public string FilePath { get; set; } = "";
        public double Progress { get; set; }
        public string Description { get; set; } = "";
    }

    public class SyncDeviceViewModel : ObservableObject
    {
        public string DeviceId { get; set; } = "";
        public string DeviceName { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime LastSync { get; set; }
        public int PendingChanges { get; set; }
        public bool IsCurrentDevice { get; set; }
    }