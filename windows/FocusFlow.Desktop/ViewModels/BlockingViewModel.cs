namespace FocusFlow.Desktop.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CoreModels = FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;
using Svc = FocusFlow.Desktop.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System;
using System.IO;
using System.Collections.ObjectModel;
using BlockingConfig = FocusFlow.Core.Domain.Models.BlockingConfig;
using BlockRule = FocusFlow.Core.Domain.Models.BlockRule;

using IBlockingService = FocusFlow.Desktop.Services.IBlockingService;
using ISettingsService = FocusFlow.Desktop.Services.ISettingsService;
using IDialogService = FocusFlow.Desktop.Services.IDialogService;

public partial class BlockingViewModel : BaseViewModel
{
        private readonly IBlockingService _blockingService;
        private readonly ISettingsService _settingsService;
        private readonly IDialogService _dialogService;

        #region Status

        [ObservableProperty]
        private bool _isBlockingActive;

        [ObservableProperty]
        private bool _isStrictMode;

        [ObservableProperty]
        private string _blockingStatus = "Inactive";

        [ObservableProperty]
        private int _blockedCountToday;

        [ObservableProperty]
        private TimeSpan _focusTimeProtected;

        #endregion

        #region Blocked Applications

        [ObservableProperty]
        private ObservableCollection<BlockedAppViewModel> _blockedApps = new();

        [ObservableProperty]
        private string _newAppName = "";

        [ObservableProperty]
        private string _newAppProcessName = "";

        [ObservableProperty]
        private BlockRuleAction _newAppAction = BlockRuleAction.Block;

        [ObservableProperty]
        private BlockRuleSchedule _newAppSchedule = BlockRuleSchedule.Always;

        #endregion

        #region Blocked Websites

        [ObservableProperty]
        private ObservableCollection<BlockedSiteViewModel> _blockedSites = new();

        [ObservableProperty]
        private string _newSiteUrl = "";

        [ObservableProperty]
        private BlockRuleAction _newSiteAction = BlockRuleAction.Block;

        [ObservableProperty]
        private BlockRuleSchedule _newSiteSchedule = BlockRuleSchedule.Always;

        #endregion

        #region Block Rules (Advanced)

        [ObservableProperty]
        private ObservableCollection<BlockRuleViewModel> _blockRules = new();

        [ObservableProperty]
        private BlockRuleViewModel _selectedRule;

        #endregion

        #region Browser Extension

        [ObservableProperty]
        private bool _isExtensionInstalled;

        [ObservableProperty]
        private string _extensionStatus = "Not installed";

        [ObservableProperty]
        private string _nativeHostStatus = "Not configured";

        #endregion

        #region Schedule Profiles

        [ObservableProperty]
        private ObservableCollection<ScheduleProfileViewModel> _scheduleProfiles = new();

        [ObservableProperty]
        private ScheduleProfileViewModel _selectedProfile;

        #endregion

        public IAsyncRelayCommand AddBlockedAppCommand { get; }
        public IAsyncRelayCommand RemoveBlockedAppCommand { get; }
        public IAsyncRelayCommand AddBlockedSiteCommand { get; }
        public IAsyncRelayCommand RemoveBlockedSiteCommand { get; }
        public IAsyncRelayCommand AddBlockRuleCommand { get; }
        public IAsyncRelayCommand EditBlockRuleCommand { get; }
        public IAsyncRelayCommand DeleteBlockRuleCommand { get; }
        public IAsyncRelayCommand ToggleBlockingCommand { get; }
        public IAsyncRelayCommand InstallExtensionCommand { get; }
        public IAsyncRelayCommand TestBlockingCommand { get; }
        public IAsyncRelayCommand ImportRulesCommand { get; }
        public IAsyncRelayCommand ExportRulesCommand { get; }
        public IAsyncRelayCommand ViewBlockedAttemptsCommand { get; }

        public BlockingViewModel(
            IBlockingService blockingService,
            ISettingsService settingsService,
            IDialogService dialogService,
            ILogger<BlockingViewModel> logger) : base(logger)
        {
            _blockingService = blockingService;
            _settingsService = settingsService;
            _dialogService = dialogService;

            InitializeScheduleProfiles();
            LoadSettings();

            AddBlockedAppCommand = new AsyncRelayCommand(AddBlockedAppAsync);
            RemoveBlockedAppCommand = new AsyncRelayCommand<BlockedAppViewModel>(RemoveBlockedAppAsync);
            AddBlockedSiteCommand = new AsyncRelayCommand(AddBlockedSiteAsync);
            RemoveBlockedSiteCommand = new AsyncRelayCommand<BlockedSiteViewModel>(RemoveBlockedSiteAsync);
            AddBlockRuleCommand = new AsyncRelayCommand(AddBlockRuleAsync);
            EditBlockRuleCommand = new AsyncRelayCommand<BlockRuleViewModel>(EditBlockRuleAsync);
            DeleteBlockRuleCommand = new AsyncRelayCommand<BlockRuleViewModel>(DeleteBlockRuleAsync);
            ToggleBlockingCommand = new AsyncRelayCommand(ToggleBlockingAsync);
            InstallExtensionCommand = new AsyncRelayCommand(InstallExtensionAsync);
            TestBlockingCommand = new AsyncRelayCommand(TestBlockingAsync);
            ImportRulesCommand = new AsyncRelayCommand(ImportRulesAsync);
            ExportRulesCommand = new AsyncRelayCommand(ExportRulesAsync);
            ViewBlockedAttemptsCommand = new AsyncRelayCommand(ViewBlockedAttemptsAsync);

            _ = InitializeBlockingAsync();
        }

        private void InitializeScheduleProfiles()
        {
            ScheduleProfiles = new ObservableCollection<ScheduleProfileViewModel>
            {
                new ScheduleProfileViewModel
                {
                    Id = "Always",
                    Name = "Always Active",
                    Description = "Block at all times during focus sessions",
                    Type = ScheduleProfileType.Always
                },
                new ScheduleProfileViewModel
                {
                    Id = "WorkHours",
                    Name = "Work Hours (9-18)",
                    Description = "Block only during work hours",
                    Type = ScheduleProfileType.WorkHours,
                    StartTime = new TimeSpan(9, 0, 0),
                    EndTime = new TimeSpan(18, 0, 0),
                    Days = new List<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
                },
                new ScheduleProfileViewModel
                {
                    Id = "StudyHours",
                    Name = "Study Hours (Custom)",
                    Description = "Custom study time blocking",
                    Type = ScheduleProfileType.Custom,
                    StartTime = new TimeSpan(19, 0, 0),
                    EndTime = new TimeSpan(22, 0, 0),
                    Days = new List<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday }
                },
                new ScheduleProfileViewModel
                {
                    Id = "PomodoroOnly",
                    Name = "During Pomodoros Only",
                    Description = "Block only during active focus phases",
                    Type = ScheduleProfileType.SessionOnly
                }
            };
            SelectedProfile = ScheduleProfiles.First();
        }

        private void LoadSettings()
        {
            IsStrictMode = _settingsService.GetValue("Blocking.StrictMode", true);
            IsBlockingActive = _settingsService.GetValue("Blocking.Enabled", false);

            // Load blocked apps
            var savedApps = _settingsService.GetValue<List<BlockedAppViewModel>>("Blocking.BlockedApps", new());
            foreach (var app in savedApps)
            {
                BlockedApps.Add(app);
            }

            // Load blocked sites
            var savedSites = _settingsService.GetValue<List<BlockedSiteViewModel>>("Blocking.BlockedSites", new());
            foreach (var site in savedSites)
            {
                BlockedSites.Add(site);
            }

            // Load block rules
            var savedRules = _settingsService.GetValue<List<BlockRuleViewModel>>("Blocking.BlockRules", new());
            foreach (var rule in savedRules)
            {
                BlockRules.Add(rule);
            }

            // Check extension status
            CheckExtensionStatus();
        }

        private void CheckExtensionStatus()
        {
            // Check if native messaging host is installed
            var hostPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FocusFlow", "NativeMessagingHost", "FocusFlow.NativeMessagingHost.exe");

            IsExtensionInstalled = File.Exists(hostPath);
            ExtensionStatus = IsExtensionInstalled ? "Installed" : "Not installed";
            NativeHostStatus = IsExtensionInstalled ? "Configured" : "Not configured";
        }

        private async Task InitializeBlockingAsync()
        {
            try
            {
                if (IsBlockingActive)
                {
                    var started = await _blockingService.StartBlockingAsync(BuildBlockingConfig());
                    IsBlockingActive = started;
                    if (!started)
                    {
                        BlockingStatus = BlockedApps.Any(a => a.IsEnabled)
                            ? "Inactive - app blocking could not be started"
                            : "Inactive - add at least one desktop app rule";
                        _settingsService.SetValue("Blocking.Enabled", false);
                    }
                }

                await RefreshStatusAsync();
            }
            catch (Exception ex)
            {
                IsBlockingActive = false;
                _settingsService.SetValue("Blocking.Enabled", false);
                BlockingStatus = "Inactive - startup recovery failed";
                ErrorMessage = $"Could not restore blocking after startup: {ex.Message}";
            }
        }

        private BlockingConfig BuildBlockingConfig()
        {
            return new BlockingConfig
            {
                StrictMode = IsStrictMode,
                BlockedApps = BlockedApps.Where(a => a.IsEnabled).Select(a => a.ProcessName).ToList(),
                BlockedDomains = BlockedSites.Where(s => s.IsEnabled).Select(s => s.Domain).ToList(),
                Rules = BlockRules.Where(r => r.IsEnabled).Select(r => new CoreModels.BlockRule
                {
                    Id = r.Id,
                    Name = r.Name,
                    RuleType = (CoreModels.BlockRuleType)r.RuleType,
                    Pattern = r.Pattern,
                    Action = (CoreModels.BlockRuleAction)r.Action,
                    Schedule = (CoreModels.BlockRuleSchedule)r.Schedule,
                    Priority = r.Priority
                }).ToList()
            };
        }

        private async Task RefreshStatusAsync()
        {
            try
            {
                var status = await _blockingService.GetStatusAsync();
                IsBlockingActive = status.IsActive;
                BlockedCountToday = status.BlockedCountToday;
                FocusTimeProtected = status.FocusTimeProtected;
                BlockingStatus = status.IsActive ? "Active - Protecting Focus" : "Inactive";
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to get blocking status: {ex.Message}";
            }
        }

        private async Task AddBlockedAppAsync()
        {
            if (string.IsNullOrWhiteSpace(NewAppName) || string.IsNullOrWhiteSpace(NewAppProcessName)) return;

            var app = new BlockedAppViewModel
            {
                Name = NewAppName,
                ProcessName = NewAppProcessName,
                Action = NewAppAction,
                Schedule = NewAppSchedule,
                IsEnabled = true
            };

            BlockedApps.Add(app);
            NewAppName = "";
            NewAppProcessName = "";
            await SaveSettingsAsync();
        }

        private async Task RemoveBlockedAppAsync(BlockedAppViewModel app)
        {
            if (app == null) return;
            BlockedApps.Remove(app);
            await SaveSettingsAsync();
        }

        private async Task AddBlockedSiteAsync()
        {
            if (string.IsNullOrWhiteSpace(NewSiteUrl)) return;

            // Normalize URL
            var url = NewSiteUrl.Trim();
            if (!url.StartsWith("http://") && !url.StartsWith("https://"))
            {
                url = "https://" + url;
            }

            // Extract domain
            try
            {
                var uri = new Uri(url);
                var domain = uri.Host.Replace("www.", "");

                var site = new BlockedSiteViewModel
                {
                    Url = url,
                    Domain = domain,
                    Action = NewSiteAction,
                    Schedule = NewSiteSchedule,
                    IsEnabled = true
                };

                if (!BlockedSites.Any(s => s.Domain == domain))
                {
                    BlockedSites.Add(site);
                    NewSiteUrl = "";
                    await SaveSettingsAsync();
                }
                else
                {
                    ErrorMessage = "This domain is already blocked.";
                }
            }
            catch
            {
                ErrorMessage = "Invalid URL format.";
            }
        }

        private async Task RemoveBlockedSiteAsync(BlockedSiteViewModel site)
        {
            if (site == null) return;
            BlockedSites.Remove(site);
            await SaveSettingsAsync();
        }

        private async Task AddBlockRuleAsync()
        {
            var rule = new BlockRuleViewModel
            {
                Id = Guid.NewGuid(),
                Name = "New Rule",
                Description = "",
                RuleType = BlockRuleType.Process,
                Pattern = "",
                Action = BlockRuleAction.Block,
                Schedule = BlockRuleSchedule.Always,
                IsEnabled = true,
                Priority = BlockRules.Count
            };

            BlockRules.Add(rule);
            SelectedRule = rule;
            await SaveSettingsAsync();
        }

        private async Task EditBlockRuleAsync(BlockRuleViewModel rule)
        {
            if (rule == null) return;
            SelectedRule = rule;
            // TODO: Open rule editor dialog
        }

        private async Task DeleteBlockRuleAsync(BlockRuleViewModel rule)
        {
            if (rule == null) return;

            var confirmed = await _dialogService.ShowConfirmationAsync(
                "Delete Rule",
                $"Delete rule '{rule.Name}'?");

            if (confirmed)
            {
                BlockRules.Remove(rule);
                await SaveSettingsAsync();
            }
        }

        private async Task ToggleBlockingAsync()
        {
            try
            {
                if (IsBlockingActive)
                {
                    await _blockingService.StopBlockingAsync();
                    IsBlockingActive = false;
                    BlockingStatus = "Inactive";
                }
                else
                {
                    var started = await _blockingService.StartBlockingAsync(BuildBlockingConfig());
                    IsBlockingActive = started;
                    BlockingStatus = started
                        ? "Active - selected desktop apps will be closed when detected"
                        : "Inactive - add at least one desktop app rule; website blocking is not available yet";
                }
                _settingsService.SetValue("Blocking.Enabled", IsBlockingActive);
                await RefreshStatusAsync();
            }
            catch (Exception ex)
            {
                IsBlockingActive = false;
                _settingsService.SetValue("Blocking.Enabled", false);
                ErrorMessage = $"Failed to toggle blocking: {ex.Message}";
            }
        }

        private async Task InstallExtensionAsync()
        {
            try
            {
                // Install native messaging host
                var hostSource = Path.Combine(AppContext.BaseDirectory, "NativeMessagingHost", "FocusFlow.NativeMessagingHost.exe");
                var hostDestDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FocusFlow", "NativeMessagingHost");
                var hostDest = Path.Combine(hostDestDir, "FocusFlow.NativeMessagingHost.exe");

                if (!File.Exists(hostSource))
                {
                    throw new FileNotFoundException(
                        "The Windows native messaging host executable is not included in this build. Browser extension installation is not available yet.",
                        hostSource);
                }

                Directory.CreateDirectory(hostDestDir);
                File.Copy(hostSource, hostDest, true);

                // The native messaging host must be shipped and registered before browsers can connect.
                await InstallNativeMessagingRegistryAsync();

                // Show instructions for browser extension
                await _dialogService.ShowMessageAsync(
                    "Extension Installation",
                    "Native messaging host installed. To complete setup:\n\n" +
                    "1. Open Chrome/Edge and go to Extensions page\n" +
                    "2. Enable Developer mode\n" +
                    "3. Click 'Load unpacked' and select the 'BrowserExtension' folder\n" +
                    "4. Or install from Chrome Web Store when available",
                    FocusFlow.Desktop.Services.MessageType.Info);

                CheckExtensionStatus();
                SuccessMessage = "Native host installed. Follow browser steps to complete.";
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to install extension: {ex.Message}";
            }
        }

        private async Task InstallNativeMessagingRegistryAsync()
        {
            var hostPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FocusFlow", "NativeMessagingHost", "FocusFlow.NativeMessagingHost.exe");

            var manifest = new
            {
                name = "com.focusflow.nativehost",
                description = "FocusFlow Native Messaging Host",
                path = hostPath,
                type = "stdio",
                allowed_origins = new[] { "chrome-extension://focusflow-extension-id/" }
            };

            var manifestJson = System.Text.Json.JsonSerializer.Serialize(manifest, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            var manifestPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FocusFlow", "NativeMessagingHost", "manifest.json");

            File.WriteAllText(manifestPath, manifestJson);

            // Registry registration would be done here in a real implementation
            // For now, just log that it should be done
            Logger.LogInformation("Native messaging manifest written to {Path}. Registry registration needed for Chrome/Edge.", manifestPath);
        }

        private async Task TestBlockingAsync()
        {
            try
            {
                await _blockingService.TestBlockingAsync();
                SuccessMessage = "Blocking test completed. Check notifications.";
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Blocking test failed: {ex.Message}";
            }
        }

        private async Task ImportRulesAsync()
        {
            var result = await _dialogService.ShowFileDialogAsync(new Svc.FileDialogOptions
            {
                Title = "Import Blocking Rules",
                Filter = "JSON Files|*.json|All Files|*.*"
            });

            if (result?.Success == true && !string.IsNullOrEmpty(result.FilePath))
            {
                try
                {
                    var json = File.ReadAllText(result.FilePath);
                    var imported = System.Text.Json.JsonSerializer.Deserialize<List<BlockRuleViewModel>>(json);

                    if (imported != null)
                    {
                        foreach (var rule in imported)
                        {
                            rule.Id = Guid.NewGuid();
                            BlockRules.Add(rule);
                        }
                        await SaveSettingsAsync();
                        SuccessMessage = $"Imported {imported.Count} rules.";
                    }
                }
                catch (Exception ex)
                {
                    ErrorMessage = $"Failed to import rules: {ex.Message}";
                }
            }
        }

        private async Task ExportRulesAsync()
        {
            var result = await _dialogService.ShowFileDialogAsync(new Svc.FileDialogOptions
            {
                Title = "Export Blocking Rules",
                Filter = "JSON Files|*.json",
                SaveMode = true,
                DefaultFileName = "focusflow-blocking-rules.json"
            });

            if (result?.Success == true && !string.IsNullOrEmpty(result.FilePath))
            {
                try
                {
                    var json = System.Text.Json.JsonSerializer.Serialize(BlockRules.ToList(), new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(result.FilePath, json);
                    SuccessMessage = "Rules exported successfully.";
                }
                catch (Exception ex)
                {
                    ErrorMessage = $"Failed to export rules: {ex.Message}";
                }
            }
        }

        private async Task ViewBlockedAttemptsAsync()
        {
            // TODO: Navigate to blocked attempts view
            await _dialogService.ShowMessageAsync(
                "Blocked Attempts",
                "This feature will show a history of blocked applications and websites.",
                FocusFlow.Desktop.Services.MessageType.Info);
        }

        private async Task SaveSettingsAsync()
        {
            try
            {
                _settingsService.SetValue("Blocking.Enabled", IsBlockingActive);
                _settingsService.SetValue("Blocking.StrictMode", IsStrictMode);
                _settingsService.SetValue("Blocking.BlockedApps", BlockedApps.ToList());
                _settingsService.SetValue("Blocking.BlockedSites", BlockedSites.ToList());
                _settingsService.SetValue("Blocking.BlockRules", BlockRules.ToList());

                await RefreshStatusAsync();
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to save settings: {ex.Message}";
            }
        }

        partial void OnIsStrictModeChanged(bool value)
        {
            _settingsService.SetValue("Blocking.StrictMode", value);
        }
    }

    // Supporting ViewModels
    public class BlockedAppViewModel : ObservableObject
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = "";
        public string ProcessName { get; set; } = "";
        public BlockRuleAction Action { get; set; }
        public BlockRuleSchedule Schedule { get; set; }
        public bool IsEnabled { get; set; } = true;
        public DateTime AddedAt { get; set; } = DateTime.Now;
        public int TimesBlocked { get; set; }
        public string BlockReason { get; set; } = "";
    }

    public class BlockedSiteViewModel : ObservableObject
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Url { get; set; } = "";
        public string Domain { get; set; } = "";
        public BlockRuleAction Action { get; set; }
        public BlockRuleSchedule Schedule { get; set; }
        public bool IsEnabled { get; set; } = true;
        public DateTime AddedAt { get; set; } = DateTime.Now;
        public int TimesBlocked { get; set; }
        public string BlockType { get; set; } = "Domain";
    }

    public class BlockRuleViewModel : ObservableObject
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public BlockRuleType RuleType { get; set; }
        public string Pattern { get; set; } = "";
        public BlockRuleAction Action { get; set; }
        public BlockRuleSchedule Schedule { get; set; }
        public bool IsEnabled { get; set; } = true;
        public int Priority { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        // Properties used by SettingsViewModel for compatibility
        public string Mode { get; set; } = "";
        public List<Guid> BlockedAppIds { get; set; } = new();
        public List<Guid> BlockedWebsiteIds { get; set; } = new();
        public List<Guid> AllowedAppIds { get; set; } = new();
        public List<Guid> AllowedWebsiteIds { get; set; } = new();
    }

    public class ScheduleProfileViewModel : ObservableObject
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public ScheduleProfileType Type { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public List<DayOfWeek> Days { get; set; } = new();
    }

    // Enums (matching Core.Models)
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
