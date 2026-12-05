using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CoreModels = FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;
using Microsoft.Win32;

namespace FocusFlow.Desktop.ViewModels;

using Microsoft.Extensions.Logging;

public partial class SettingsViewModel : BaseViewModel
{
    private readonly ISettingsService _settingsService;
    private readonly IAIProviderService _aiProviderService;
    private readonly IDialogService _dialogService;
    private readonly IBlockingService _blockingService;
    private readonly ISyncService _syncService;
    private readonly IBackupService _backupService;

    #region General State

    [ObservableProperty]
    private bool _isLoading = false;

    [ObservableProperty]
    private bool _isSaving = false;

    [ObservableProperty]
    private string _successMessage = "";

    [ObservableProperty]
    private string _errorMessage = "";

    #endregion

    #region Appearance Settings

    [ObservableProperty]
    private string _selectedTheme = "System";

    [ObservableProperty]
    private ObservableCollection<string> _themeOptions = new() { "Light", "Dark", "System" };

    [ObservableProperty]
    private string _selectedAccentColor = "Blue";

    [ObservableProperty]
    private ObservableCollection<AccentColorOption> _accentColors = new();

    [ObservableProperty]
    private string _selectedFont = "Inter";

    [ObservableProperty]
    private ObservableCollection<string> _fontOptions = new() { "Inter", "JetBrains Mono", "Segoe UI", "Roboto", "Open Sans" };

    [ObservableProperty]
    private bool _animationsEnabled = true;

    [ObservableProperty]
    private bool _compactMode = false;

    [ObservableProperty]
    private bool _reduceMotion = false;

    [ObservableProperty]
    private double _uiScale = 1.0;

    [ObservableProperty]
    private ObservableCollection<double> _uiScaleOptions = new() { 0.8, 0.9, 1.0, 1.1, 1.25, 1.5 };

    #endregion

    #region Focus Engine Settings

    [ObservableProperty]
    private string _defaultSessionMode = "Pomodoro";

    [ObservableProperty]
    private ObservableCollection<string> _sessionModes = new() { "Pomodoro", "OpenEnded", "Custom", "Flow" };

    [ObservableProperty]
    private int _defaultDurationMinutes = 25;

    [ObservableProperty]
    private int _defaultBreakMinutes = 5;

    [ObservableProperty]
    private int _longBreakMinutes = 15;

    [ObservableProperty]
    private int _sessionsBeforeLongBreak = 4;

    [ObservableProperty]
    private bool _autoStartBreaks = true;

    [ObservableProperty]
    private bool _autoStartSessions = false;

    [ObservableProperty]
    private bool _enableEarnedBreaks = true;

    [ObservableProperty]
    private double _breakRatio = 0.2; // 5 min break per 25 min focus

    [ObservableProperty]
    private ObservableCollection<BreakRatioOption> _breakRatios = new();

    [ObservableProperty]
    private bool _enableStrictShield = true;

    [ObservableProperty]
    private bool _playCompletionSound = true;

    [ObservableProperty]
    private bool _playBreakSound = true;

    [ObservableProperty]
    private string _completionSound = "Default";

    [ObservableProperty]
    private string _breakSound = "Default";

    [ObservableProperty]
    private ObservableCollection<string> _soundOptions = new() { "Default", "Bell", "Chime", "Soft", "None" };

    [ObservableProperty]
    private int _dailyGoalMinutes = 120;

    [ObservableProperty]
    private bool _showDailyGoalNotification = true;

    [ObservableProperty]
    private bool _enableSessionNotes = true;

    #endregion

    #region AI Providers

    [ObservableProperty]
    private ObservableCollection<AIProviderConfigViewModel> _aiProviders = new();

    [ObservableProperty]
    private AIProviderConfigViewModel _selectedAIProvider;

    [ObservableProperty]
    private bool _isTestingAIProvider = false;

    [ObservableProperty]
    private string _aiTestPrompt = "Hello, how are you?";

    [ObservableProperty]
    private string _aiTestResult = "";

    public IAsyncRelayCommand AddAIProviderCommand { get; private set; }
    public IAsyncRelayCommand EditAIProviderCommand { get; private set; }
    public IAsyncRelayCommand DeleteAIProviderCommand { get; private set; }
    public IAsyncRelayCommand TestAIProviderCommand { get; private set; }
    public IAsyncRelayCommand SetDefaultAIProviderCommand { get; private set; }

    #endregion

    #region App & Website Shield

    [ObservableProperty]
    private bool _shieldEnabled = true;

    [ObservableProperty]
    private bool _strictShieldMode = true;

    [ObservableProperty]
    private bool _shieldDuringBreaks = false;

    [ObservableProperty]
    private ObservableCollection<BlockedAppViewModel> _blockedApps = new();

    [ObservableProperty]
    private ObservableCollection<BlockedSiteViewModel> _blockedWebsites = new();

    [ObservableProperty]
    private string _newBlockedApp = "";

    [ObservableProperty]
    private string _newBlockedWebsite = "";

    [ObservableProperty]
    private ObservableCollection<BlockRuleViewModel> _blockRules = new();

    [ObservableProperty]
    private bool _enableBrowserExtension = true;

    [ObservableProperty]
    private string _browserExtensionStatus = "Not Connected";

    public IAsyncRelayCommand AddBlockedAppCommand { get; private set; }
    public IAsyncRelayCommand RemoveBlockedAppCommand { get; private set; }
    public IAsyncRelayCommand AddBlockedWebsiteCommand { get; private set; }
    public IAsyncRelayCommand RemoveBlockedWebsiteCommand { get; private set; }
    public IAsyncRelayCommand AddBlockRuleCommand { get; private set; }
    public IAsyncRelayCommand RemoveBlockRuleCommand { get; private set; }
    public IAsyncRelayCommand TestBrowserExtensionCommand { get; private set; }
    public IAsyncRelayCommand InstallBrowserExtensionCommand { get; private set; }

    #endregion

    #region Sync & Backup

    [ObservableProperty]
    private bool _cloudSyncEnabled = false;

    [ObservableProperty]
    private string _firebaseProjectId = "";

    [ObservableProperty]
    private string _firebaseApiKey = "";

    [ObservableProperty]
    private string _firebaseAuthDomain = "";

    [ObservableProperty]
    private string _firebaseStorageBucket = "";

    [ObservableProperty]
    private bool _autoSync = true;

    [ObservableProperty]
    private int _syncIntervalMinutes = 15;

    [ObservableProperty]
    private ObservableCollection<int> _syncIntervalOptions = new() { 5, 15, 30, 60, 120 };

    [ObservableProperty]
    private bool _syncOverWifiOnly = false;

    [ObservableProperty]
    private bool _lanSyncEnabled = false;

    [ObservableProperty]
    private int _lanSyncPort = 5000;

    [ObservableProperty]
    private string _lanDeviceName = Environment.MachineName;

    [ObservableProperty]
    private ObservableCollection<LanDeviceViewModel> _lanDevices = new();

    [ObservableProperty]
    private bool _autoBackup = true;

    [ObservableProperty]
    private int _backupIntervalHours = 24;

    [ObservableProperty]
    private ObservableCollection<int> _backupIntervalOptions = new() { 6, 12, 24, 48, 168 };

    [ObservableProperty]
    private int _maxBackups = 10;

    [ObservableProperty]
    private string _backupLocation = "";

    [ObservableProperty]
    private ObservableCollection<BackupInfoViewModel> _backups = new();

    public IAsyncRelayCommand TestFirebaseConnectionCommand { get; private set; }
    public IAsyncRelayCommand SyncNowCommand { get; private set; }
    public IAsyncRelayCommand CreateBackupCommand { get; private set; }
    public IAsyncRelayCommand RestoreBackupCommand { get; private set; }
    public IAsyncRelayCommand DeleteBackupCommand { get; private set; }
    public IAsyncRelayCommand BrowseBackupLocationCommand { get; private set; }
    public IAsyncRelayCommand RefreshLanDevicesCommand { get; private set; }

    #endregion

    #region Advanced Settings

    [ObservableProperty]
    private bool _minimizeToTray = true;

    [ObservableProperty]
    private bool _closeToTray = true;

    [ObservableProperty]
    private bool _startMinimized = false;

    [ObservableProperty]
    private bool _startWithWindows = false;

    [ObservableProperty]
    private bool _hardwareAcceleration = true;

    [ObservableProperty]
    private bool _enableTelemetry = false;

    [ObservableProperty]
    private bool _checkForUpdates = true;

    [ObservableProperty]
    private string _logLevel = "Information";

    [ObservableProperty]
    private ObservableCollection<string> _logLevels = new() { "Debug", "Information", "Warning", "Error", "None" };

    [ObservableProperty]
    private string _dataFolderPath = "";

    [ObservableProperty]
    private long _databaseSizeBytes = 0;

    [ObservableProperty]
    private string _formattedDatabaseSize = "0 MB";

    [ObservableProperty]
    private string _appVersion = "1.0.0";

    public IAsyncRelayCommand OpenDataFolderCommand { get; private set; }
    public IAsyncRelayCommand ResetSettingsCommand { get; private set; }
    public IAsyncRelayCommand ClearCacheCommand { get; private set; }
    public IAsyncRelayCommand CheckUpdatesCommand { get; private set; }

    #endregion

    #region General

    [ObservableProperty]
    private string _selectedTab = "Appearance";

    [ObservableProperty]
    private ObservableCollection<TabItemViewModel> _settingsTabs = new();

    #endregion

    public SettingsViewModel(
        ISettingsService settingsService,
        IAIProviderService aiProviderService,
        IDialogService dialogService,
        IBlockingService blockingService,
        ISyncService syncService,
        IBackupService backupService,
        ILogger<SettingsViewModel> logger) : base(logger)
    {
        _settingsService = settingsService;
        _aiProviderService = aiProviderService;
        _dialogService = dialogService;
        _blockingService = blockingService;
        _syncService = syncService;
        _backupService = backupService;

        InitializeTabs();
        InitializeBreakRatios();
        InitializeAccentColors();
        LoadSettingsAsync();
        InitializeCommands();
    }

    private void InitializeTabs()
    {
        SettingsTabs = new ObservableCollection<TabItemViewModel>
        {
            new TabItemViewModel { Key = "Appearance", Title = "Appearance", Icon = "Palette" },
            new TabItemViewModel { Key = "FocusEngine", Title = "Focus Engine", Icon = "Timer" },
            new TabItemViewModel { Key = "AIProviders", Title = "AI Providers", Icon = "Robot" },
            new TabItemViewModel { Key = "Blocking", Title = "App & Website Shield", Icon = "Shield" },
            new TabItemViewModel { Key = "SyncBackup", Title = "Sync & Backup", Icon = "CloudSync" },
            new TabItemViewModel { Key = "Advanced", Title = "Advanced", Icon = "Settings" }
        };
        SelectedTab = "Appearance";
    }

    private void InitializeBreakRatios()
    {
        BreakRatios = new ObservableCollection<BreakRatioOption>
        {
            new BreakRatioOption { Name = "1:5 (5 min per 25 min)", Ratio = 0.2, Description = "Standard Pomodoro" },
            new BreakRatioOption { Name = "1:4 (5 min per 20 min)", Ratio = 0.25, Description = "Shorter sessions" },
            new BreakRatioOption { Name = "1:3 (10 min per 30 min)", Ratio = 0.33, Description = "Balanced" },
            new BreakRatioOption { Name = "1:2 (15 min per 30 min)", Ratio = 0.5, Description = "Long breaks" },
            new BreakRatioOption { Name = "Custom", Ratio = -1, Description = "Set your own ratio" }
        };
    }

    private void InitializeAccentColors()
    {
        AccentColors = new ObservableCollection<AccentColorOption>
        {
            new AccentColorOption { Name = "Blue", Color = "#1976D2", Preview = "#1976D2" },
            new AccentColorOption { Name = "Green", Color = "#388E3C", Preview = "#388E3C" },
            new AccentColorOption { Name = "Orange", Color = "#F57C00", Preview = "#F57C00" },
            new AccentColorOption { Name = "Purple", Color = "#7B1FA2", Preview = "#7B1FA2" },
            new AccentColorOption { Name = "Red", Color = "#D32F2F", Preview = "#D32F2F" },
            new AccentColorOption { Name = "Teal", Color = "#009688", Preview = "#009688" },
            new AccentColorOption { Name = "Pink", Color = "#C2185B", Preview = "#C2185B" },
            new AccentColorOption { Name = "Indigo", Color = "#3F51B5", Preview = "#3F51B5" }
        };
    }

    private void InitializeCommands()
    {
        // AI Providers
        AddAIProviderCommand = new AsyncRelayCommand(AddAIProviderAsync);
        EditAIProviderCommand = new AsyncRelayCommand(EditAIProviderAsync, () => SelectedAIProvider != null);
        DeleteAIProviderCommand = new AsyncRelayCommand(DeleteAIProviderAsync, () => SelectedAIProvider != null);
        TestAIProviderCommand = new AsyncRelayCommand(TestAIProviderAsync, () => SelectedAIProvider != null && !IsTestingAIProvider);
        SetDefaultAIProviderCommand = new AsyncRelayCommand(SetDefaultAIProviderAsync, () => SelectedAIProvider != null);

        // Blocking
        AddBlockedAppCommand = new AsyncRelayCommand(AddBlockedAppAsync, () => !string.IsNullOrWhiteSpace(NewBlockedApp));
        RemoveBlockedAppCommand = new AsyncRelayCommand<BlockedAppViewModel>(RemoveBlockedAppAsync);
        AddBlockedWebsiteCommand = new AsyncRelayCommand(AddBlockedWebsiteAsync, () => !string.IsNullOrWhiteSpace(NewBlockedWebsite));
        RemoveBlockedWebsiteCommand = new AsyncRelayCommand<BlockedSiteViewModel>(RemoveBlockedWebsiteAsync);
        AddBlockRuleCommand = new AsyncRelayCommand(AddBlockRuleAsync);
        RemoveBlockRuleCommand = new AsyncRelayCommand<BlockRuleViewModel>(RemoveBlockRuleAsync);
        TestBrowserExtensionCommand = new AsyncRelayCommand(TestBrowserExtensionAsync);
        InstallBrowserExtensionCommand = new AsyncRelayCommand(InstallBrowserExtensionAsync);

        // Sync & Backup
        TestFirebaseConnectionCommand = new AsyncRelayCommand(TestFirebaseConnectionAsync);
        SyncNowCommand = new AsyncRelayCommand(SyncNowAsync);
        CreateBackupCommand = new AsyncRelayCommand(CreateBackupAsync);
        RestoreBackupCommand = new AsyncRelayCommand<BackupInfoViewModel>(RestoreBackupAsync);
        DeleteBackupCommand = new AsyncRelayCommand<BackupInfoViewModel>(DeleteBackupAsync);
        BrowseBackupLocationCommand = new AsyncRelayCommand(BrowseBackupLocationAsync);
        RefreshLanDevicesCommand = new AsyncRelayCommand(RefreshLanDevicesAsync);

        // Advanced
        OpenDataFolderCommand = new AsyncRelayCommand(OpenDataFolderAsync);
        ResetSettingsCommand = new AsyncRelayCommand(ResetSettingsAsync);
        ClearCacheCommand = new AsyncRelayCommand(ClearCacheAsync);
        CheckUpdatesCommand = new AsyncRelayCommand(CheckUpdatesAsync);
    }

    private async Task LoadSettingsAsync()
    {
        IsLoading = true;
        try
        {
            // Appearance
            SelectedTheme = _settingsService.GetValue("Appearance.Theme", "System");
            SelectedAccentColor = _settingsService.GetValue("Appearance.AccentColor", "Blue");
            SelectedFont = _settingsService.GetValue("Appearance.Font", "Inter");
            AnimationsEnabled = _settingsService.GetValue("Appearance.AnimationsEnabled", true);
            CompactMode = _settingsService.GetValue("Appearance.CompactMode", false);
            ReduceMotion = _settingsService.GetValue("Appearance.ReduceMotion", false);
            UiScale = _settingsService.GetValue("Appearance.UIScale", 1.0);

            // Focus Engine
            DefaultSessionMode = _settingsService.GetValue("FocusEngine.DefaultMode", "Pomodoro");
            DefaultDurationMinutes = _settingsService.GetValue("FocusEngine.DefaultDuration", 25);
            DefaultBreakMinutes = _settingsService.GetValue("FocusEngine.DefaultBreak", 5);
            LongBreakMinutes = _settingsService.GetValue("FocusEngine.LongBreak", 15);
            SessionsBeforeLongBreak = _settingsService.GetValue("FocusEngine.SessionsBeforeLongBreak", 4);
            AutoStartBreaks = _settingsService.GetValue("FocusEngine.AutoStartBreaks", true);
            AutoStartSessions = _settingsService.GetValue("FocusEngine.AutoStartSessions", false);
            EnableEarnedBreaks = _settingsService.GetValue("FocusEngine.EnableEarnedBreaks", true);
            BreakRatio = _settingsService.GetValue("FocusEngine.BreakRatio", 0.2);
            EnableStrictShield = _settingsService.GetValue("FocusEngine.EnableStrictShield", true);
            PlayCompletionSound = _settingsService.GetValue("FocusEngine.PlayCompletionSound", true);
            PlayBreakSound = _settingsService.GetValue("FocusEngine.PlayBreakSound", true);
            CompletionSound = _settingsService.GetValue("FocusEngine.CompletionSound", "Default");
            BreakSound = _settingsService.GetValue("FocusEngine.BreakSound", "Default");
            DailyGoalMinutes = _settingsService.GetValue("FocusEngine.DailyGoal", 120);
            ShowDailyGoalNotification = _settingsService.GetValue("FocusEngine.ShowDailyGoalNotification", true);
            EnableSessionNotes = _settingsService.GetValue("FocusEngine.EnableSessionNotes", true);

            // AI Providers
            await LoadAIProvidersAsync();

            // Blocking
            ShieldEnabled = _settingsService.GetValue("Blocking.Enabled", true);
            StrictShieldMode = _settingsService.GetValue("Blocking.StrictMode", true);
            ShieldDuringBreaks = _settingsService.GetValue("Blocking.ShieldDuringBreaks", false);
            EnableBrowserExtension = _settingsService.GetValue("Blocking.EnableBrowserExtension", true);
            await LoadBlockedAppsAsync();
            await LoadBlockedWebsitesAsync();
            await LoadBlockRulesAsync();

            // Sync & Backup
            CloudSyncEnabled = _settingsService.GetValue("Sync.CloudEnabled", false);
            FirebaseProjectId = _settingsService.GetValue("Sync.FirebaseProjectId", "");
            FirebaseApiKey = _settingsService.GetValue("Sync.FirebaseApiKey", "");
            FirebaseAuthDomain = _settingsService.GetValue("Sync.FirebaseAuthDomain", "");
            FirebaseStorageBucket = _settingsService.GetValue("Sync.FirebaseStorageBucket", "");
            AutoSync = _settingsService.GetValue("Sync.AutoSync", true);
            SyncIntervalMinutes = _settingsService.GetValue("Sync.SyncInterval", 15);
            SyncOverWifiOnly = _settingsService.GetValue("Sync.WifiOnly", false);
            LanSyncEnabled = _settingsService.GetValue("Sync.LanEnabled", false);
            LanSyncPort = _settingsService.GetValue("Sync.LanPort", 5000);
            LanDeviceName = _settingsService.GetValue("Sync.LanDeviceName", Environment.MachineName);
            AutoBackup = _settingsService.GetValue("Backup.AutoBackup", true);
            BackupIntervalHours = _settingsService.GetValue("Backup.IntervalHours", 24);
            MaxBackups = _settingsService.GetValue("Backup.MaxBackups", 10);
            BackupLocation = _settingsService.GetValue("Backup.Location", "");
            await LoadBackupsAsync();

            // Advanced
            MinimizeToTray = _settingsService.GetValue("Advanced.MinimizeToTray", true);
            CloseToTray = _settingsService.GetValue("Advanced.CloseToTray", true);
            StartMinimized = _settingsService.GetValue("Advanced.StartMinimized", false);
            StartWithWindows = _settingsService.GetValue("Advanced.StartWithWindows", false);
            HardwareAcceleration = _settingsService.GetValue("Advanced.HardwareAcceleration", true);
            EnableTelemetry = _settingsService.GetValue("Advanced.EnableTelemetry", false);
            CheckForUpdates = _settingsService.GetValue("Advanced.CheckForUpdates", true);
            LogLevel = _settingsService.GetValue("Advanced.LogLevel", "Information");

            DataFolderPath = _settingsService.GetDataFolderPath();
            await UpdateDatabaseSizeAsync();
            AppVersion = GetAppVersion();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load settings: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadAIProvidersAsync()
    {
        var providers = await _aiProviderService.GetAllAsync();
        AiProviders.Clear();
        foreach (var p in providers)
        {
            AiProviders.Add(new AIProviderConfigViewModel
            {
                Id = p.Id,
                Name = p.Name,
                ProviderType = p.ProviderType,
                BaseUrl = p.BaseUrl,
                ApiKey = p.ApiKey,
                Model = p.Model,
                IsDefault = p.IsDefault,
                IsEnabled = p.IsEnabled,
                Priority = p.Priority,
                SupportsStreaming = p.SupportsStreaming,
                SupportsFunctions = p.SupportsFunctions,
                MaxTokens = p.MaxTokens,
                Temperature = p.Temperature
            });
        }
        SelectedAIProvider = AiProviders.FirstOrDefault(p => p.IsDefault);
    }

    private async Task LoadBlockedAppsAsync()
    {
        var apps = await _blockingService.GetBlockedAppsAsync();
        BlockedApps.Clear();
        foreach (var app in apps)
        {
            BlockedApps.Add(new BlockedAppViewModel
            {
                Id = app.Id,
                Name = app.Name,  // Use Name instead of DisplayName
                ProcessName = app.ProcessName,
                IsEnabled = app.IsEnabled,
                BlockReason = "User added",
                Action = (BlockRuleAction)app.Action,
                Schedule = (BlockRuleSchedule)app.Schedule
            });
        }
    }

    private async Task LoadBlockedWebsitesAsync()
    {
        var sites = await _blockingService.GetBlockedWebsitesAsync();
        BlockedWebsites.Clear();
        foreach (var site in sites)
        {
            BlockedWebsites.Add(new BlockedSiteViewModel
            {
                Id = site.Id,
                Url = "https://" + site.Domain,
                Domain = site.Domain,
                IsEnabled = site.IsEnabled,
                BlockType = "Domain",
                Action = (BlockRuleAction)site.Action,
                Schedule = (BlockRuleSchedule)site.Schedule
            });
        }
    }

    private async Task LoadBlockRulesAsync()
    {
        var rules = await _blockingService.GetBlockRulesAsync();
        BlockRules.Clear();
        foreach (var rule in rules)
        {
            BlockRules.Add(new BlockRuleViewModel
            {
                Id = rule.Id,
                Name = rule.Name,
                Description = rule.Description,
                RuleType = (BlockRuleType)rule.RuleType,
                Pattern = rule.Pattern,
                Action = (BlockRuleAction)rule.Action,
                Schedule = (BlockRuleSchedule)rule.Schedule,
                IsEnabled = rule.IsEnabled,
                Priority = rule.Priority
            });
        }
    }

    private async Task LoadBackupsAsync()
    {
        var backups = await _backupService.GetBackupsAsync();
        Backups.Clear();
        foreach (var backup in backups.OrderByDescending(b => b.CreatedAt))
        {
            Backups.Add(new BackupInfoViewModel
            {
                Id = backup.Id,
                FileName = Path.GetFileName(backup.FilePath), // Map FilePath to FileName
                CreatedAt = backup.CreatedAt,
                SizeBytes = backup.SizeBytes,
                Type = backup.Type,
                Description = backup.Description
            });
        }
    }

    private async Task UpdateDatabaseSizeAsync()
    {
        DatabaseSizeBytes = await _settingsService.GetDatabaseSizeAsync();
        FormattedDatabaseSize = FormatBytes(DatabaseSizeBytes);
    }

    private string FormatBytes(long bytes)
    {
        string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
        int i = 0;
        double size = bytes;
        while (size >= 1024 && i < suffixes.Length - 1)
        {
            size /= 1024;
            i++;
        }
        return $"{size:F1} {suffixes[i]}";
    }

    private string GetAppVersion()
    {
        return System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0";
    }

    #region Save Settings

    public async Task SaveAllSettingsAsync()
    {
        IsSaving = true;
        try
        {
            var settings = new Dictionary<string, object>
            {
                // Appearance
                ["Appearance.Theme"] = SelectedTheme,
                ["Appearance.AccentColor"] = SelectedAccentColor,
                ["Appearance.Font"] = SelectedFont,
                ["Appearance.AnimationsEnabled"] = AnimationsEnabled,
                ["Appearance.CompactMode"] = CompactMode,
                ["Appearance.ReduceMotion"] = ReduceMotion,
                ["Appearance.UIScale"] = UiScale,

                // Focus Engine
                ["FocusEngine.DefaultMode"] = DefaultSessionMode,
                ["FocusEngine.DefaultDuration"] = DefaultDurationMinutes,
                ["FocusEngine.DefaultBreak"] = DefaultBreakMinutes,
                ["FocusEngine.LongBreak"] = LongBreakMinutes,
                ["FocusEngine.SessionsBeforeLongBreak"] = SessionsBeforeLongBreak,
                ["FocusEngine.AutoStartBreaks"] = AutoStartBreaks,
                ["FocusEngine.AutoStartSessions"] = AutoStartSessions,
                ["FocusEngine.EnableEarnedBreaks"] = EnableEarnedBreaks,
                ["FocusEngine.BreakRatio"] = BreakRatio,
                ["FocusEngine.EnableStrictShield"] = EnableStrictShield,
                ["FocusEngine.PlayCompletionSound"] = PlayCompletionSound,
                ["FocusEngine.PlayBreakSound"] = PlayBreakSound,
                ["FocusEngine.CompletionSound"] = CompletionSound,
                ["FocusEngine.BreakSound"] = BreakSound,
                ["FocusEngine.DailyGoal"] = DailyGoalMinutes,
                ["FocusEngine.ShowDailyGoalNotification"] = ShowDailyGoalNotification,
                ["FocusEngine.EnableSessionNotes"] = EnableSessionNotes,

                // Blocking
                ["Blocking.Enabled"] = ShieldEnabled,
                ["Blocking.StrictMode"] = StrictShieldMode,
                ["Blocking.ShieldDuringBreaks"] = ShieldDuringBreaks,
                ["Blocking.EnableBrowserExtension"] = EnableBrowserExtension,

                // Sync & Backup
                ["Sync.CloudEnabled"] = CloudSyncEnabled,
                ["Sync.FirebaseProjectId"] = FirebaseProjectId,
                ["Sync.FirebaseApiKey"] = FirebaseApiKey,
                ["Sync.FirebaseAuthDomain"] = FirebaseAuthDomain,
                ["Sync.FirebaseStorageBucket"] = FirebaseStorageBucket,
                ["Sync.AutoSync"] = AutoSync,
                ["Sync.SyncInterval"] = SyncIntervalMinutes,
                ["Sync.WifiOnly"] = SyncOverWifiOnly,
                ["Sync.LanEnabled"] = LanSyncEnabled,
                ["Sync.LanPort"] = LanSyncPort,
                ["Sync.LanDeviceName"] = LanDeviceName,
                ["Backup.AutoBackup"] = AutoBackup,
                ["Backup.IntervalHours"] = BackupIntervalHours,
                ["Backup.MaxBackups"] = MaxBackups,
                ["Backup.Location"] = BackupLocation,

                // Advanced
                ["Advanced.MinimizeToTray"] = MinimizeToTray,
                ["Advanced.CloseToTray"] = CloseToTray,
                ["Advanced.StartMinimized"] = StartMinimized,
                ["Advanced.StartWithWindows"] = StartWithWindows,
                ["Advanced.HardwareAcceleration"] = HardwareAcceleration,
                ["Advanced.EnableTelemetry"] = EnableTelemetry,
                ["Advanced.CheckForUpdates"] = CheckForUpdates,
                ["Advanced.LogLevel"] = LogLevel
            };

            await _settingsService.SaveAllAsync(settings);

            // Save AI Providers
            foreach (var provider in AiProviders)
            {
                await _aiProviderService.SaveAsync(new CoreModels.AIProvider
                {
                    Id = provider.Id,
                    Name = provider.Name,
                    ProviderType = provider.ProviderType,
                    BaseUrl = provider.BaseUrl,
                    ApiKey = provider.ApiKey,
                    Model = provider.Model,
                    IsDefault = provider.IsDefault,
                    IsEnabled = provider.IsEnabled,
                    Priority = provider.Priority,
                    SupportsStreaming = provider.SupportsStreaming,
                    SupportsFunctions = provider.SupportsFunctions,
                    MaxTokens = provider.MaxTokens,
                    Temperature = provider.Temperature
                });
            }

            // Save Blocking
            foreach (var app in BlockedApps)
            {
                await _blockingService.SaveBlockedAppAsync(new CoreModels.BlockedApp
                {
                    Id = app.Id,
                    Name = app.Name,
                    ProcessName = app.ProcessName,
                    IsEnabled = app.IsEnabled,
                    BlockReason = app.BlockReason,
                    Action = (CoreModels.BlockRuleAction)app.Action,
                    Schedule = (CoreModels.BlockRuleSchedule)app.Schedule
                });
            }

            foreach (var site in BlockedWebsites)
            {
                await _blockingService.SaveBlockedWebsiteAsync(new CoreModels.BlockedWebsite
                {
                    Id = site.Id,
                    Url = "https://" + site.Domain,
                    Domain = site.Domain,
                    IsEnabled = site.IsEnabled,
                    Action = (CoreModels.BlockRuleAction)site.Action,
                    Schedule = (CoreModels.BlockRuleSchedule)site.Schedule
                });
            }

            foreach (var rule in BlockRules)
            {
                await _blockingService.SaveBlockRuleAsync(new CoreModels.BlockRule
                {
                    Id = rule.Id,
                    Name = rule.Name,
                    Description = rule.Description,
                    RuleType = (CoreModels.BlockRuleType)rule.RuleType,
                    Pattern = rule.Pattern,
                    Action = (CoreModels.BlockRuleAction)rule.Action,
                    Schedule = (CoreModels.BlockRuleSchedule)rule.Schedule,
                    IsEnabled = rule.IsEnabled,
                    Priority = rule.Priority
                });
            }

            SuccessMessage = "Settings saved successfully!";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to save settings: {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    #endregion

    #region AI Provider Commands

    private async Task AddAIProviderAsync()
    {
        try
        {
            var typeText = await _dialogService.ShowInputAsync(
                "Add AI Provider",
                "Provider type: FREE_LLM_API, OPENAI, GEMINI, FIREBASE_AI, OPENROUTER, or OPENAI_COMPATIBLE.",
                "Provider type",
                "FREE_LLM_API");
            if (typeText == null) return;

            if (!Enum.TryParse<CoreModels.AiProviderType>(typeText.Trim(), true, out var providerType))
            {
                ErrorMessage = "Unknown provider type. Choose one of the listed provider types.";
                return;
            }

            var name = await _dialogService.ShowInputAsync(
                "Provider name", "Enter a display name for this provider.", "Name", DefaultProviderName(providerType));
            if (string.IsNullOrWhiteSpace(name)) return;

            var baseUrl = await _dialogService.ShowInputAsync(
                "Provider base URL",
                "Use the provider's OpenAI-compatible base URL, or leave blank to use its default.",
                "Base URL",
                DefaultProviderBaseUrl(providerType));
            if (baseUrl == null) return;

            var model = await _dialogService.ShowInputAsync(
                "Provider model",
                "Enter the model name or FreeLLMAPI routing name.",
                "Model",
                DefaultProviderModel(providerType));
            if (model == null) return;

            var apiKey = await _dialogService.ShowInputAsync(
                "Provider API key",
                "Optional. Leave blank to use the provider's environment variable. A supplied key is saved in the local FocusFlow database.",
                "API key",
                string.Empty);
            if (apiKey == null) return;

            var provider = new CoreModels.AIProvider
            {
                Id = Guid.NewGuid(),
                Name = name.Trim(),
                ProviderType = providerType,
                BaseUrl = baseUrl.Trim(),
                ApiKey = apiKey.Trim(),
                Model = model.Trim(),
                IsDefault = AiProviders.Count == 0,
                IsEnabled = true,
                Priority = AiProviders.Count,
                SupportsStreaming = true,
                SupportsFunctions = providerType is CoreModels.AiProviderType.OPENAI or CoreModels.AiProviderType.OPENROUTER or CoreModels.AiProviderType.OPENAI_COMPATIBLE,
                MaxTokens = 4096,
                Temperature = 0.7,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            var saved = await _aiProviderService.CreateAsync(provider);
            var viewModel = ToProviderViewModel(saved);
            AiProviders.Add(viewModel);
            SelectedAIProvider = viewModel;
            SuccessMessage = $"Added AI provider '{saved.Name}'.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not add AI provider: {ex.Message}";
        }
    }

    private async Task EditAIProviderAsync()
    {
        if (SelectedAIProvider == null) return;

        try
        {
            var name = await _dialogService.ShowInputAsync(
                "Edit AI Provider", "Change the provider display name.", "Name", SelectedAIProvider.Name);
            if (name == null) return;

            var baseUrl = await _dialogService.ShowInputAsync(
                "Edit Provider URL", "Change the provider base URL.", "Base URL", SelectedAIProvider.BaseUrl);
            if (baseUrl == null) return;

            var model = await _dialogService.ShowInputAsync(
                "Edit Provider Model", "Change the model or routing name.", "Model", SelectedAIProvider.Model);
            if (model == null) return;

            var apiKey = await _dialogService.ShowInputAsync(
                "Edit Provider API Key",
                "A supplied key is saved in the local FocusFlow database. Leave blank to keep the current key.",
                "API key",
                string.Empty);
            if (apiKey == null) return;

            var updated = new CoreModels.AIProvider
            {
                Id = SelectedAIProvider.Id,
                Name = string.IsNullOrWhiteSpace(name) ? SelectedAIProvider.Name : name.Trim(),
                ProviderType = SelectedAIProvider.ProviderType,
                BaseUrl = string.IsNullOrWhiteSpace(baseUrl) ? SelectedAIProvider.BaseUrl : baseUrl.Trim(),
                ApiKey = string.IsNullOrWhiteSpace(apiKey) ? SelectedAIProvider.ApiKey : apiKey.Trim(),
                Model = string.IsNullOrWhiteSpace(model) ? SelectedAIProvider.Model : model.Trim(),
                IsDefault = SelectedAIProvider.IsDefault,
                IsEnabled = SelectedAIProvider.IsEnabled,
                Priority = SelectedAIProvider.Priority,
                SupportsStreaming = SelectedAIProvider.SupportsStreaming,
                SupportsFunctions = SelectedAIProvider.SupportsFunctions,
                MaxTokens = SelectedAIProvider.MaxTokens,
                Temperature = SelectedAIProvider.Temperature,
                UpdatedAt = DateTime.UtcNow
            };

            await _aiProviderService.UpdateAsync(updated);
            var index = AiProviders.IndexOf(SelectedAIProvider);
            var viewModel = ToProviderViewModel(updated);
            if (index >= 0) AiProviders[index] = viewModel;
            SelectedAIProvider = viewModel;
            SuccessMessage = $"Updated AI provider '{updated.Name}'.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not update AI provider: {ex.Message}";
        }
    }

    private static AIProviderConfigViewModel ToProviderViewModel(CoreModels.AIProvider provider) =>
        new()
        {
            Id = provider.Id,
            Name = provider.Name,
            ProviderType = provider.ProviderType,
            BaseUrl = provider.BaseUrl,
            ApiKey = provider.ApiKey,
            Model = provider.Model,
            IsDefault = provider.IsDefault,
            IsEnabled = provider.IsEnabled,
            Priority = provider.Priority,
            SupportsStreaming = provider.SupportsStreaming,
            SupportsFunctions = provider.SupportsFunctions,
            MaxTokens = provider.MaxTokens,
            Temperature = provider.Temperature
        };

    private static string DefaultProviderName(CoreModels.AiProviderType type) => type switch
    {
        CoreModels.AiProviderType.FREE_LLM_API => "FreeLLMAPI",
        CoreModels.AiProviderType.OPENAI => "OpenAI",
        CoreModels.AiProviderType.GEMINI => "Google Gemini",
        CoreModels.AiProviderType.FIREBASE_AI => "Gemini (Firebase AI)",
        CoreModels.AiProviderType.OPENROUTER => "OpenRouter",
        _ => "OpenAI Compatible"
    };

    private static string DefaultProviderBaseUrl(CoreModels.AiProviderType type) => type switch
    {
        CoreModels.AiProviderType.FREE_LLM_API => "http://localhost:3001/v1",
        CoreModels.AiProviderType.OPENAI => "https://api.openai.com/v1",
        CoreModels.AiProviderType.GEMINI or CoreModels.AiProviderType.FIREBASE_AI => "https://generativelanguage.googleapis.com/v1beta",
        CoreModels.AiProviderType.OPENROUTER => "https://openrouter.ai/api/v1",
        _ => string.Empty
    };

    private static string DefaultProviderModel(CoreModels.AiProviderType type) => type switch
    {
        CoreModels.AiProviderType.FREE_LLM_API => "auto",
        CoreModels.AiProviderType.OPENAI => "gpt-4o-mini",
        CoreModels.AiProviderType.GEMINI or CoreModels.AiProviderType.FIREBASE_AI => "gemini-2.0-flash",
        CoreModels.AiProviderType.OPENROUTER => "openai/gpt-4o-mini",
        _ => "gpt-4o-mini"
    };

    private async Task DeleteAIProviderAsync()
    {
        if (SelectedAIProvider == null) return;

        await _aiProviderService.DeleteAsync(SelectedAIProvider.Id);
        AiProviders.Remove(SelectedAIProvider);
        SelectedAIProvider = AiProviders.FirstOrDefault(p => p.IsDefault) ?? AiProviders.FirstOrDefault();
    }

    private async Task TestAIProviderAsync()
    {
        if (SelectedAIProvider == null) return;

        IsTestingAIProvider = true;
        AiTestResult = "Testing...";

        try
        {
            var result = await _aiProviderService.TestAsync(SelectedAIProvider.Id, AiTestPrompt);
            AiTestResult = result.Success ? $"Success: {result.Response}" : $"Failed: {result.Error}";
        }
        catch (Exception ex)
        {
            AiTestResult = $"Error: {ex.Message}";
        }
        finally
        {
            IsTestingAIProvider = false;
        }
    }

    private async Task SetDefaultAIProviderAsync()
    {
        if (SelectedAIProvider == null) return;

        foreach (var p in AiProviders)
            p.IsDefault = p.Id == SelectedAIProvider.Id;

        await _aiProviderService.SetDefaultAsync(SelectedAIProvider.Id);
    }

    #endregion

    #region Blocking Commands

    private async Task AddBlockedAppAsync()
    {
        if (string.IsNullOrWhiteSpace(NewBlockedApp)) return;

        var app = new BlockedAppViewModel
        {
            Id = Guid.NewGuid(),
            Name = NewBlockedApp,
            ProcessName = NewBlockedApp,
            IsEnabled = true,
            BlockReason = "User added"
        };

        BlockedApps.Add(app);
        NewBlockedApp = "";
        await _blockingService.SaveBlockedAppAsync(new CoreModels.BlockedApp
        {
            Id = app.Id,
            Name = app.Name,
            ProcessName = app.ProcessName,
            IsEnabled = app.IsEnabled,
            BlockReason = app.BlockReason
        });
    }

    private async Task RemoveBlockedAppAsync(BlockedAppViewModel app)
    {
        if (app == null) return;

        BlockedApps.Remove(app);
        await _blockingService.DeleteBlockedAppAsync(app.Id);
    }

    private async Task AddBlockedWebsiteAsync()
    {
        if (string.IsNullOrWhiteSpace(NewBlockedWebsite)) return;

        var site = new BlockedSiteViewModel
        {
            Id = Guid.NewGuid(),
            Url = NewBlockedWebsite,
            IsEnabled = true,
            BlockType = "Domain"
        };

        BlockedWebsites.Add(site);
        NewBlockedWebsite = "";
        await _blockingService.SaveBlockedWebsiteAsync(new CoreModels.BlockedWebsite
        {
            Id = site.Id,
            Url = "https://" + site.Domain,
            Domain = site.Domain,
            IsEnabled = site.IsEnabled
        });
    }

    private async Task RemoveBlockedWebsiteAsync(BlockedSiteViewModel site)
    {
        if (site == null) return;

        BlockedWebsites.Remove(site);
        await _blockingService.DeleteBlockedWebsiteAsync(site.Id);
    }

    private async Task AddBlockRuleAsync()
    {
        // TODO: Show dialog to add block rule
        await Task.CompletedTask;
    }

    private async Task RemoveBlockRuleAsync(BlockRuleViewModel rule)
    {
        if (rule == null) return;

        BlockRules.Remove(rule);
        await _blockingService.DeleteBlockRuleAsync(rule.Id);
    }

    private async Task TestBrowserExtensionAsync()
    {
        var result = await _blockingService.TestBrowserExtensionAsync();
        BrowserExtensionStatus = result ? "Connected" : "Not Connected";
    }

    private async Task InstallBrowserExtensionAsync()
    {
        // TODO: Launch browser extension install
        await Task.CompletedTask;
    }

    #endregion

    #region Sync & Backup Commands

    private async Task TestFirebaseConnectionAsync()
    {
        try
        {
            var result = await _syncService.TestFirebaseConnectionAsync(FirebaseProjectId, FirebaseApiKey, FirebaseAuthDomain);
            SuccessMessage = result ? "Firebase connection successful!" : "Firebase connection failed.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Firebase test failed: {ex.Message}";
        }
    }

    private async Task SyncNowAsync()
    {
        IsLoading = true;
        try
        {
            await _syncService.SyncNowAsync();
            SuccessMessage = "Sync completed successfully!";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Sync failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task CreateBackupAsync()
    {
        IsLoading = true;
        try
        {
            var backup = await _backupService.CreateBackupAsync("Manual backup");
            Backups.Insert(0, new BackupInfoViewModel
            {
                Id = backup.Id,
                FileName = Path.GetFileName(backup.FilePath),
                CreatedAt = backup.CreatedAt,
                SizeBytes = backup.SizeBytes,
                Type = backup.Type,
                Description = backup.Description
            });
            SuccessMessage = "Backup created successfully!";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Backup failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task RestoreBackupAsync(BackupInfoViewModel backup)
    {
        if (backup == null) return;

        // TODO: Show confirmation dialog
        IsLoading = true;
        try
        {
            await _backupService.RestoreBackupAsync(backup.Id);
            SuccessMessage = "Backup restored successfully! Please restart the app.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Restore failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task DeleteBackupAsync(BackupInfoViewModel backup)
    {
        if (backup == null) return;

        // TODO: Show confirmation dialog
        try
        {
            await _backupService.DeleteBackupAsync(backup.Id);
            Backups.Remove(backup);
            SuccessMessage = "Backup deleted.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Delete failed: {ex.Message}";
        }
    }

    private async Task BrowseBackupLocationAsync()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select Backup Location"
        };

        if (dialog.ShowDialog() == true)
        {
            BackupLocation = dialog.FolderName;
        }
    }

    private async Task RefreshLanDevicesAsync()
    {
        var devices = await _syncService.DiscoverLanDevicesAsync();
        LanDevices.Clear();
        foreach (var device in devices)
        {
            LanDevices.Add(new LanDeviceViewModel
            {
                Id = device.Id,
                Name = device.Name,
                IpAddress = device.IpAddress,
                Port = device.Port,
                IsConnected = device.IsConnected,
                LastSeen = device.LastSeen
            });
        }
    }

    #endregion

    #region Advanced Commands

    private async Task OpenDataFolderAsync()
    {
        try
        {
            System.Diagnostics.Process.Start("explorer.exe", DataFolderPath);
        }
        catch
        {
            ErrorMessage = "Could not open data folder.";
        }
    }

    private async Task ResetSettingsAsync()
    {
        // TODO: Show confirmation dialog
        await _settingsService.ResetAsync();
        await LoadSettingsAsync();
        SuccessMessage = "Settings reset to defaults.";
    }

    private async Task ClearCacheAsync()
    {
        await _settingsService.ClearCacheAsync();
        await UpdateDatabaseSizeAsync();
        SuccessMessage = "Cache cleared.";
    }

    private async Task CheckUpdatesAsync()
    {
        IsLoading = true;
        try
        {
            var result = await _settingsService.CheckForUpdatesAsync();
            if (result.HasUpdate)
            {
                SuccessMessage = $"Update available: {result.Version}";
            }
            else
            {
                SuccessMessage = "You are using the latest version.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Update check failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    #endregion

    partial void OnSelectedTabChanged(string value)
    {
        // Tab changed - could load tab-specific data
    }
}

// Supporting ViewModels (specific to SettingsViewModel)
public class AccentColorOption
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "";
    public string Preview { get; set; } = "";
}

public class LanDeviceViewModel : ObservableObject
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public int Port { get; set; }
    public bool IsConnected { get; set; }
    public DateTime LastSeen { get; set; }
}

public class BackupInfoViewModel : ObservableObject
{
    public Guid Id { get; set; }
    public string FileName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public long SizeBytes { get; set; }
    public string FormattedSize => FormatBytes(SizeBytes);
    public string Type { get; set; } = "";
    public string Description { get; set; } = "";

    private static string FormatBytes(long bytes)
    {
        string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
        int i = 0;
        double size = bytes;
        while (size >= 1024 && i < suffixes.Length - 1)
        {
            size /= 1024;
            i++;
        }
        return $"{size:F1} {suffixes[i]}";
    }
}

public class TabItemViewModel
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public string Icon { get; set; } = "";
}

// AIProviderConfigViewModel - matches Core.Models.AIProvider (for Settings)
public class AIProviderConfigViewModel : ObservableObject
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public CoreModels.AiProviderType ProviderType { get; set; }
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
}