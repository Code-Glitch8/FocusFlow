namespace FocusFlow.Desktop.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusFlow.Desktop.Services;
using FocusFlow.Core.Domain.Models;
using ThemeMode = FocusFlow.Core.Domain.Models.ThemeMode;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Windows;

public partial class MainWindowViewModel : BaseViewModel
{
    private readonly INavigationService _navigationService;
    private readonly ISystemTrayService _systemTrayService;
    private readonly IFloatingWindowService _floatingWindowService;
    private readonly IThemeService _themeService;
    private readonly ISettingsRepository _settingsRepository;
    private readonly ISessionRepository _sessionRepository;
    private readonly ILogger<MainWindowViewModel> _logger;

    [ObservableProperty]
    private string _currentView = "Home";

    [ObservableProperty]
    private object? _currentViewModel;

    [ObservableProperty]
    private string _currentPageTitle = "Home";

    [ObservableProperty]
    private ObservableCollection<NavigationItemViewModel> _navigationItems = new();

    [ObservableProperty]
    private NavigationItemViewModel? _selectedNavigationItem;

    [ObservableProperty]
    private bool _isSidebarOpen = true;

    [ObservableProperty]
    private bool _isSessionActive;

    [ObservableProperty]
    private string _sessionStatus = "Ready";

    [ObservableProperty]
    private string _timeRemaining = "00:00";

    [ObservableProperty]
    private bool _isFloatingTimerVisible;

    [ObservableProperty]
    private bool _hasUnreadNotifications;

    [ObservableProperty]
    private string _activeSessionTitle = "";

    [ObservableProperty]
    private string _activeSessionTimeRemaining = "00:00";

    [ObservableProperty]
    private bool _hasActiveSession;

    [ObservableProperty]
    private string _themeIcon = "WeatherNight";

    public MainWindowViewModel(
        INavigationService navigationService,
        ISystemTrayService systemTrayService,
        IFloatingWindowService floatingWindowService,
        IThemeService themeService,
        ISettingsRepository settingsRepository,
        ISessionRepository sessionRepository,
        ILogger<MainWindowViewModel> logger) : base(logger)
    {
        _navigationService = navigationService;
        _systemTrayService = systemTrayService;
        _floatingWindowService = floatingWindowService;
        _themeService = themeService;
        _settingsRepository = settingsRepository;
        _sessionRepository = sessionRepository;
        _logger = logger;

        InitializeNavigationItems();
        SubscribeToEvents();
        _ = LoadSessionStateAsync();
    }

    private void InitializeNavigationItems()
    {
        NavigationItems.Add(new NavigationItemViewModel("Home", "Home", "🏠", 0));
        NavigationItems.Add(new NavigationItemViewModel("Focus", "Focus", "🎯", 1));
        NavigationItems.Add(new NavigationItemViewModel("Tasks", "Tasks", "✅", 2));
        NavigationItems.Add(new NavigationItemViewModel("Calendar", "Calendar", "📅", 3));
        NavigationItems.Add(new NavigationItemViewModel("Subjects", "Subjects", "📚", 4));
        NavigationItems.Add(new NavigationItemViewModel("Statistics", "Statistics", "📊", 5));
        NavigationItems.Add(new NavigationItemViewModel("History", "History", "📜", 6));
        NavigationItems.Add(new NavigationItemViewModel("Widgets", "Widgets", "🧩", 7));
        NavigationItems.Add(new NavigationItemViewModel("Settings", "Settings", "⚙️", 8));
    }

    private void SubscribeToEvents()
    {
        _navigationService.NavigationChanged += OnNavigationChanged;
        _systemTrayService.StartSessionRequested += OnStartSessionRequested;
        _systemTrayService.PauseSessionRequested += OnPauseSessionRequested;
        _systemTrayService.StopSessionRequested += OnStopSessionRequested;
        _systemTrayService.TakeBreakRequested += OnTakeBreakRequested;
        _systemTrayService.QuitRequested += OnQuitRequested;

        // Subscribe to floating timer updates
        _floatingWindowService.DragStarted += () => _logger.LogDebug("Floating window drag started");
        _floatingWindowService.DragCompleted += () => _logger.LogDebug("Floating window drag completed");
    }

    private void OnNavigationChanged(string viewName)
    {
        CurrentView = viewName;
        var item = NavigationItems.FirstOrDefault(i => i.ViewName == viewName);
        if (item != null)
        {
            SelectedNavigationItem = item;
        }
    }

    private async Task LoadSessionStateAsync()
    {
        try
        {
            var activeSession = await _sessionRepository.GetActiveSessionAsync();
            if (activeSession != null)
            {
                IsSessionActive = true;
                SessionStatus = "Active";
                // Start listening for timer updates
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load session state");
        }
    }

    [RelayCommand]
    private void Navigate(string viewName)
    {
        _navigationService.NavigateTo(viewName);
    }

    [RelayCommand]
    private void ToggleSidebar()
    {
        IsSidebarOpen = !IsSidebarOpen;
    }

    [RelayCommand]
    private async Task StartFocusSession()
    {
        await ExecuteAsync(async () =>
        {
            _navigationService.NavigateTo("Focus");
            // The FocusViewModel will handle starting the session
            await Task.CompletedTask;
        }, "Starting session...");
    }

    [RelayCommand]
    private async Task PauseSession()
    {
        await ExecuteAsync(async () =>
        {
            // Implementation would call session service
            SessionStatus = "Paused";
            await Task.CompletedTask;
        });
    }

    [RelayCommand]
    private async Task StopSession()
    {
        await ExecuteAsync(async () =>
        {
            IsSessionActive = false;
            SessionStatus = "Stopped";
            TimeRemaining = "00:00";
            await Task.CompletedTask;
        });
    }

    [RelayCommand]
    private async Task TakeBreak()
    {
        await ExecuteAsync(async () =>
        {
            SessionStatus = "On Break";
            await Task.CompletedTask;
        });
    }

    [RelayCommand]
    private void ToggleFloatingTimer()
    {
        if (_floatingWindowService.IsVisible)
        {
            _floatingWindowService.Hide();
        }
        else
        {
            _floatingWindowService.Show();
        }
    }

    [RelayCommand]
    private async Task ToggleTheme()
    {
        await ExecuteAsync(async () =>
        {
            var current = _themeService.CurrentTheme;
            var next = current switch
            {
                ThemeMode.Light => ThemeMode.Dark,
                ThemeMode.Dark => ThemeMode.System,
                _ => ThemeMode.Light
            };
            await _themeService.SetThemeAsync(next);
        });
    }

    [RelayCommand]
    private void ShowSettings()
    {
        _navigationService.NavigateTo("Settings");
    }

    private void OnStartSessionRequested() => StartFocusSessionCommand.Execute(null);
    private void OnPauseSessionRequested() => PauseSessionCommand.Execute(null);
    private void OnStopSessionRequested() => StopSessionCommand.Execute(null);
    private void OnTakeBreakRequested() => TakeBreakCommand.Execute(null);
    private void OnQuitRequested() => Application.Current.Shutdown();

    public void InitializeWindow(Window window)
    {
        // Window initialization logic if needed
    }

    public void OnMinimized()
    {
        // Handle window minimized event
    }

    public override void Dispose()
    {
        _navigationService.NavigationChanged -= OnNavigationChanged;
        _systemTrayService.StartSessionRequested -= OnStartSessionRequested;
        _systemTrayService.PauseSessionRequested -= OnPauseSessionRequested;
        _systemTrayService.StopSessionRequested -= OnStopSessionRequested;
        _systemTrayService.TakeBreakRequested -= OnTakeBreakRequested;
        _systemTrayService.QuitRequested -= OnQuitRequested;
        base.Dispose();
    }
}

public partial class NavigationItemViewModel : ObservableObject
{
    public NavigationItemViewModel(string displayName, string viewName, string icon, int order)
    {
        DisplayName = displayName;
        ViewName = viewName;
        Icon = icon;
        Order = order;
    }

    public string DisplayName { get; }
    public string ViewName { get; }
    public string Icon { get; }
    public int Order { get; }

    [ObservableProperty]
    private bool _isSelected;
}