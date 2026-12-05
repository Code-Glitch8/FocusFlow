namespace FocusFlow.Desktop.Services;

using CoreModels = FocusFlow.Core.Domain.Models;
using Entities = FocusFlow.Core.Domain.Models;
using FocusFlow.Core.AI;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Net.Http.Headers;
using FocusFlow.Desktop.ViewModels;
using FocusFlow.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Hardcodet.Wpf.TaskbarNotification;
using MaterialDesignThemes.Wpf;

public class NavigationService : INavigationService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<NavigationService> _logger;
    private readonly Stack<string> _navigationStack = new();
    private string? _currentView;
    private MainWindowViewModel? _mainWindowViewModel;

    public bool CanGoBack => _navigationStack.Count > 0;
    public event Action<string>? NavigationChanged;

    public NavigationService(IServiceProvider serviceProvider, ILogger<NavigationService> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public void SetMainWindowViewModel(MainWindowViewModel mainWindowViewModel)
    {
        _mainWindowViewModel = mainWindowViewModel;
    }

    public void NavigateTo<TViewModel>() where TViewModel : class
    {
        var viewName = typeof(TViewModel).Name.Replace("ViewModel", "");
        NavigateTo(viewName);
    }

    public void NavigateTo(string viewName, object? parameter = null)
    {
        if (_currentView != null && _currentView != viewName)
        {
            _navigationStack.Push(_currentView);
        }

        _currentView = viewName;
        _logger.LogInformation("Navigated to {ViewName}", viewName);

        // Create ViewModel and set on MainWindow
        if (_mainWindowViewModel != null)
        {
            var viewModelType = Type.GetType($"FocusFlow.Desktop.ViewModels.{viewName}ViewModel");
            if (viewModelType != null)
            {
                var viewModel = _serviceProvider.GetService(viewModelType);
                if (viewModel != null)
                {
                    _mainWindowViewModel.CurrentViewModel = viewModel;
                    _mainWindowViewModel.CurrentView = viewName;
                    _mainWindowViewModel.CurrentPageTitle = viewName;
                }
            }
        }

        NavigationChanged?.Invoke(viewName);
    }

    public void GoBack()
    {
        if (_navigationStack.Count > 0)
        {
            var previousView = _navigationStack.Pop();
            _currentView = previousView;
            _logger.LogInformation("Navigated back to {ViewName}", previousView);

            if (_mainWindowViewModel != null)
            {
                var viewModelType = Type.GetType($"FocusFlow.Desktop.ViewModels.{previousView}ViewModel");
                if (viewModelType != null)
                {
                    var viewModel = _serviceProvider.GetService(viewModelType);
                    if (viewModel != null)
                    {
                        _mainWindowViewModel.CurrentViewModel = viewModel;
                        _mainWindowViewModel.CurrentView = previousView;
                        _mainWindowViewModel.CurrentPageTitle = previousView;
                    }
                }
            }

            NavigationChanged?.Invoke(previousView);
        }
    }
}

public class DialogService : IDialogService
{
    public Task<bool> ShowConfirmationAsync(string title, string message, string confirmText = "Yes", string cancelText = "No")
    {
        var result = MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question);
        return Task.FromResult(result == MessageBoxResult.Yes);
    }

    public Task<string?> ShowInputAsync(string title, string message, string placeholder = "", string defaultValue = "")
    {
        var dialog = new InputDialog
        {
            Title = title,
            Message = message,
            Placeholder = placeholder,
            DefaultValue = defaultValue
        };

        var result = dialog.ShowDialog();
        return Task.FromResult(result == true ? dialog.ResponseText : null);
    }

    public Task<T?> ShowSelectionAsync<T>(string title, IEnumerable<T> items, Func<T, string> displaySelector)
    {
        var dialog = new SelectionDialog<T>
        {
            Title = title,
            Items = items.ToList(),
            DisplaySelector = displaySelector
        };

        var result = dialog.ShowDialog();
        return Task.FromResult(result == true ? dialog.SelectedItem : default);
    }

    public Task ShowMessageAsync(string title, string message, MessageType type = MessageType.Info)
    {
        var image = type switch
        {
            MessageType.Success => MessageBoxImage.Information,
            MessageType.Warning => MessageBoxImage.Warning,
            MessageType.Error => MessageBoxImage.Error,
            _ => MessageBoxImage.Information
        };

        MessageBox.Show(message, title, MessageBoxButton.OK, image);
        return Task.CompletedTask;
    }

    public Task<FileDialogResult?> ShowFileDialogAsync(FileDialogOptions options)
    {
        FileDialog dialog = options.SaveMode ? new SaveFileDialog() : new OpenFileDialog();

        dialog.Title = options.Title;
        dialog.Filter = options.Filter;
        dialog.InitialDirectory = options.InitialDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        dialog.DefaultExt = options.DefaultFileName;

        if (dialog is OpenFileDialog openDialog)
        {
            openDialog.Multiselect = options.Multiselect;
        }

        var result = dialog.ShowDialog();
        if (result == true)
        {
            var fileResult = new FileDialogResult
            {
                Success = true,
                FilePath = dialog.FileName
            };

            if (dialog is OpenFileDialog open && open.FileNames.Length > 0)
            {
                fileResult.FilePaths = open.FileNames;
            }

            return Task.FromResult<FileDialogResult?>(fileResult);
        }

        return Task.FromResult<FileDialogResult?>(null);
    }

    public Task<FolderDialogResult?> ShowFolderDialogAsync(FolderDialogOptions options)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = options.Title,
            SelectedPath = options.InitialDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            UseDescriptionForTitle = true
        };

        var result = dialog.ShowDialog();
        if (result == System.Windows.Forms.DialogResult.OK)
        {
            return Task.FromResult<FolderDialogResult?>(new FolderDialogResult
            {
                Success = true,
                FolderPath = dialog.SelectedPath
            });
        }

        return Task.FromResult<FolderDialogResult?>(null);
    }
}

public class ThemeService : IThemeService
{
    private readonly ILogger<ThemeService> _logger;
    private readonly ISettingsRepository _settingsRepository;
    private CoreModels.ThemeMode _currentTheme = CoreModels.ThemeMode.System;

    public CoreModels.ThemeMode CurrentTheme => _currentTheme;
    public event Action<CoreModels.ThemeMode>? ThemeChanged;

    public ThemeService(ILogger<ThemeService> logger, ISettingsRepository settingsRepository)
    {
        _logger = logger;
        _settingsRepository = settingsRepository;
    }

    public async Task InitializeAsync()
    {
        var savedTheme = await _settingsRepository.GetAsync<CoreModels.ThemeMode>("theme_mode");
        _currentTheme = savedTheme ?? CoreModels.ThemeMode.System;
        ApplyTheme(_currentTheme);
    }

    public async Task SetThemeAsync(CoreModels.ThemeMode theme)
    {
        _currentTheme = theme;
        await _settingsRepository.SetAsync("theme_mode", theme);
        ApplyTheme(theme);
        ThemeChanged?.Invoke(theme);
    }

    private void ApplyTheme(CoreModels.ThemeMode theme)
    {
        var actualTheme = theme == CoreModels.ThemeMode.System ? GetSystemTheme() : theme;

        var resourceDict = Application.Current.Resources.MergedDictionaries
            .FirstOrDefault(d => d.Source?.OriginalString.Contains("BundledTheme") == true);

        if (resourceDict is MaterialDesignThemes.Wpf.BundledTheme bundledTheme)
        {
            bundledTheme.BaseTheme = actualTheme == CoreModels.ThemeMode.Dark ? BaseTheme.Dark : BaseTheme.Light;
        }

        // Update semantic colors
        UpdateSemanticColors(actualTheme);

        _logger.LogInformation("Theme applied: {Theme} (Actual: {Actual})", theme, actualTheme);
    }

    private void ApplySystemTheme()
    {
        var systemTheme = GetSystemTheme();
        ApplyTheme(systemTheme);

        // Listen for system theme changes
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    private CoreModels.ThemeMode GetSystemTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            return value is int intValue && intValue == 0 ? CoreModels.ThemeMode.Dark : CoreModels.ThemeMode.Light;
        }
        catch
        {
            return CoreModels.ThemeMode.Light;
        }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && _currentTheme == CoreModels.ThemeMode.System)
        {
            var newTheme = GetSystemTheme();
            ApplyTheme(newTheme);
            ThemeChanged?.Invoke(newTheme);
        }
    }

    private void UpdateSemanticColors(CoreModels.ThemeMode actualTheme)
    {
        var isDark = actualTheme == CoreModels.ThemeMode.Dark;

        // Update dynamic resources
        var colors = new Dictionary<string, Color>
        {
            ["PrimaryBrush"] = isDark ? (Color)Application.Current.Resources["PrimaryDark"] : (Color)Application.Current.Resources["PrimaryLight"],
            ["BackgroundBrush"] = isDark ? (Color)Application.Current.Resources["BackgroundDark"] : (Color)Application.Current.Resources["BackgroundLight"],
            ["SurfaceBrush"] = isDark ? (Color)Application.Current.Resources["SurfaceDark"] : (Color)Application.Current.Resources["SurfaceLight"],
            ["OnSurfaceBrush"] = isDark ? (Color)Application.Current.Resources["OnSurfaceDark"] : (Color)Application.Current.Resources["OnSurfaceLight"],
            ["OutlineBrush"] = isDark ? (Color)Application.Current.Resources["OutlineDark"] : (Color)Application.Current.Resources["OutlineLight"],
        };

        foreach (var (key, color) in colors)
        {
            if (Application.Current.Resources.Contains(key))
            {
                Application.Current.Resources[key] = new SolidColorBrush(color);
            }
        }
    }
}

public class SystemTrayService : ISystemTrayService
{
    private readonly ILogger<SystemTrayService> _logger;
    private readonly IServiceProvider _serviceProvider;
    private TaskbarIcon? _taskbarIcon;
    private ContextMenu? _contextMenu;

    public event Action? ShowMainWindowRequested;
    public event Action? StartSessionRequested;
    public event Action? PauseSessionRequested;
    public event Action? StopSessionRequested;
    public event Action? TakeBreakRequested;
    public event Action? QuitRequested;

    public SystemTrayService(ILogger<SystemTrayService> logger, IServiceProvider serviceProvider)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
    }

    public void Initialize()
    {
        _taskbarIcon = new TaskbarIcon
        {
            Icon = LoadFocusFlowIcon(),
            ToolTipText = "FocusFlow - Ready to focus",
            Visibility = Visibility.Visible
        };

        CreateContextMenu();
        _taskbarIcon.ContextMenu = _contextMenu;

        _taskbarIcon.TrayLeftMouseUp += (s, e) => ShowMainWindowRequested?.Invoke();
        _taskbarIcon.TrayRightMouseUp += (s, e) => _contextMenu?.IsOpen = true;
    }

    private System.Drawing.Icon LoadFocusFlowIcon()
    {
        try
        {
            var resource = Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/focusflow.ico", UriKind.Absolute));

            if (resource != null)
            {
                using (resource.Stream)
                using (var icon = new System.Drawing.Icon(resource.Stream))
                {
                    return (System.Drawing.Icon)icon.Clone();
                }
            }

            _logger.LogWarning("FocusFlow icon resource was not found; using generated fallback icon.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load the FocusFlow icon resource; using generated fallback icon.");
        }

        return CreateDefaultIcon();
    }

    private System.Drawing.Icon CreateDefaultIcon()
    {
        // Create a simple icon programmatically or load from resources
        var bitmap = new System.Drawing.Bitmap(32, 32);
        using (var g = System.Drawing.Graphics.FromImage(bitmap))
        {
            g.Clear(System.Drawing.Color.Transparent);
            using var brush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(63, 81, 181));
            g.FillEllipse(brush, 4, 4, 24, 24);
        }
        return System.Drawing.Icon.FromHandle(bitmap.GetHicon());
    }

    private void CreateContextMenu()
    {
        _contextMenu = new ContextMenu();

        var showItem = new MenuItem { Header = "Show FocusFlow" };
        showItem.Click += (s, e) => ShowMainWindowRequested?.Invoke();

        var startItem = new MenuItem { Header = "Start Focus Session" };
        startItem.Click += (s, e) => StartSessionRequested?.Invoke();

        var pauseItem = new MenuItem { Header = "Pause Session" };
        pauseItem.Click += (s, e) => PauseSessionRequested?.Invoke();

        var stopItem = new MenuItem { Header = "Stop Session" };
        stopItem.Click += (s, e) => StopSessionRequested?.Invoke();

        var breakItem = new MenuItem { Header = "Take Break" };
        breakItem.Click += (s, e) => TakeBreakRequested?.Invoke();

        var separator = new Separator();

        var quitItem = new MenuItem { Header = "Quit" };
        quitItem.Click += (s, e) => QuitRequested?.Invoke();

        _contextMenu.Items.Add(showItem);
        _contextMenu.Items.Add(new Separator());
        _contextMenu.Items.Add(startItem);
        _contextMenu.Items.Add(pauseItem);
        _contextMenu.Items.Add(stopItem);
        _contextMenu.Items.Add(breakItem);
        _contextMenu.Items.Add(new Separator());
        _contextMenu.Items.Add(quitItem);
    }

    public void ShowMainWindow() => ShowMainWindowRequested?.Invoke();
    public void HideMainWindow() { }
    public void ShowFloatingTimer() { }
    public void HideFloatingTimer() { }
    public void ShowSessionMenu() { }
    public void UpdateSessionStatus(string status, string? timeRemaining = null)
    {
        if (_taskbarIcon != null)
        {
            _taskbarIcon.ToolTipText = $"FocusFlow - {status}" + (timeRemaining != null ? $" ({timeRemaining})" : "");
        }
    }
}

public class FloatingWindowService : IFloatingWindowService
{
    private readonly ILogger<FloatingWindowService> _logger;
    private FloatingTimerWindow? _floatingWindow;

    public bool IsVisible => _floatingWindow?.IsVisible == true;
    public event Action? CloseRequested;
    public event Action? DragStarted;
    public event Action? DragCompleted;

    public FloatingWindowService(ILogger<FloatingWindowService> logger)
    {
        _logger = logger;
    }

    public void Show()
    {
        if (_floatingWindow == null)
        {
            _floatingWindow = new FloatingTimerWindow();
            _floatingWindow.Closed += (s, e) => _floatingWindow = null;
            _floatingWindow.DragStarted += () => DragStarted?.Invoke();
            _floatingWindow.DragCompleted += () => DragCompleted?.Invoke();
        }

        if (!_floatingWindow.IsVisible)
        {
            _floatingWindow.Show();
            AnimateShow(_floatingWindow);
        }
    }

    public void Hide()
    {
        if (_floatingWindow != null && _floatingWindow.IsVisible)
        {
            AnimateHide(_floatingWindow);
        }
    }

    public void UpdateTimer(CoreModels.SessionTimeSnapshot snapshot)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            _floatingWindow?.UpdateDisplay(snapshot);
        });
    }

    private void AnimateShow(Window window)
    {
        window.Opacity = 0;
        window.RenderTransform = new ScaleTransform(0.9, 0.9);
        window.RenderTransformOrigin = new Point(0.5, 0.5);

        var storyboard = new Storyboard();
        var opacityAnim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var scaleXAnim = new DoubleAnimation(0.9, 1.0, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var scaleYAnim = new DoubleAnimation(0.9, 1.0, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };

        Storyboard.SetTarget(opacityAnim, window);
        Storyboard.SetTargetProperty(opacityAnim, new PropertyPath("Opacity"));
        Storyboard.SetTarget(scaleXAnim, window);
        Storyboard.SetTargetProperty(scaleXAnim, new PropertyPath("RenderTransform.ScaleX"));
        Storyboard.SetTarget(scaleYAnim, window);
        Storyboard.SetTargetProperty(scaleYAnim, new PropertyPath("RenderTransform.ScaleY"));

        storyboard.Children.Add(opacityAnim);
        storyboard.Children.Add(scaleXAnim);
        storyboard.Children.Add(scaleYAnim);
        storyboard.Begin();
    }

    private void AnimateHide(Window window)
    {
        var storyboard = new Storyboard();
        var opacityAnim = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        var scaleXAnim = new DoubleAnimation(1.0, 0.9, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        var scaleYAnim = new DoubleAnimation(1.0, 0.9, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };

        Storyboard.SetTarget(opacityAnim, window);
        Storyboard.SetTargetProperty(opacityAnim, new PropertyPath("Opacity"));
        Storyboard.SetTarget(scaleXAnim, window);
        Storyboard.SetTargetProperty(scaleXAnim, new PropertyPath("RenderTransform.ScaleX"));
        Storyboard.SetTarget(scaleYAnim, window);
        Storyboard.SetTargetProperty(scaleYAnim, new PropertyPath("RenderTransform.ScaleY"));

        storyboard.Completed += (s, e) => window.Hide();
        storyboard.Begin();
    }
}

public class NotificationService : INotificationService
{
    private readonly ILogger<NotificationService> _logger;
    private readonly ISystemTrayService _systemTray;

    public NotificationService(ILogger<NotificationService> logger, ISystemTrayService systemTray)
    {
        _logger = logger;
        _systemTray = systemTray;
    }

    public void ShowToast(string title, string message, NotificationType type = NotificationType.Info, TimeSpan? duration = null)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var toast = new ToastNotification
            {
                Title = title,
                Message = message,
                Type = type,
                Duration = duration ?? TimeSpan.FromSeconds(5)
            };
            toast.Show();
        });
    }

    public void ShowBreakStarted(string sessionId)
    {
        ShowToast("Break Time! ☕", "Your earned break has started. Relax and recharge.", NotificationType.Success);
    }

    public void ShowBreakEnded(string sessionId)
    {
        ShowToast("Break Over", "Time to get back to focus!", NotificationType.Info);
    }

    public void ShowSessionCompleted(string sessionId, TimeSpan duration)
    {
        ShowToast("Session Complete! 🎉", $"You focused for {duration:mm\\:ss}. Great work!", NotificationType.Success);
    }

    public void ShowBackupCompleted(string filePath)
    {
        ShowToast("Backup Complete", $"Saved to {Path.GetFileName(filePath)}", NotificationType.Success);
    }

    public void ShowBackupFailed(string error)
    {
        ShowToast("Backup Failed", error, NotificationType.Error);
    }

    public void ShowSyncCompleted(int itemsSynced)
    {
        ShowToast("Sync Complete", $"{itemsSynced} items synchronized", NotificationType.Success);
    }

    public void ShowSyncFailed(string error)
    {
        ShowToast("Sync Failed", error, NotificationType.Error);
    }

    public void ShowBlockingActivated(string appName)
    {
        ShowToast("Distraction Blocked", $"{appName} was blocked during your focus session", NotificationType.Warning);
    }

    public void ShowGoalAchieved(string goalName)
    {
        ShowToast("Goal Achieved! 🏆", $"Congratulations! You've reached your goal: {goalName}", NotificationType.Success);
    }
}

public class ClipboardService : IClipboardService
{
    public Task<string?> GetTextAsync()
    {
        return Task.Run(() =>
        {
            if (Clipboard.ContainsText())
                return Clipboard.GetText();
            return null;
        });
    }

    public Task SetTextAsync(string text)
    {
        return Task.Run(() => Clipboard.SetText(text));
    }

    public Task<bool> ContainsTextAsync()
    {
        return Task.Run(() => Clipboard.ContainsText());
    }
}

public class FilePickerService : IFilePickerService
{
    private readonly IDialogService _dialogService;

    public FilePickerService(IDialogService dialogService)
    {
        _dialogService = dialogService;
    }

    public async Task<string?> PickFileAsync(string filter = "All Files|*.*")
    {
        var result = await _dialogService.ShowFileDialogAsync(new FileDialogOptions
        {
            Filter = filter,
            Title = "Select File"
        });
        return result?.FilePath;
    }

    public async Task<string[]> PickFilesAsync(string filter = "All Files|*.*")
    {
        var result = await _dialogService.ShowFileDialogAsync(new FileDialogOptions
        {
            Filter = filter,
            Title = "Select Files",
            Multiselect = true
        });
        return result?.FilePaths ?? Array.Empty<string>();
    }

    public async Task<string?> PickFolderAsync()
    {
        var result = await _dialogService.ShowFolderDialogAsync(new FolderDialogOptions
        {
            Title = "Select Folder"
        });
        return result?.FolderPath;
    }

    public async Task<string?> SaveFileAsync(string filter = "All Files|*.*", string? defaultName = null)
    {
        var result = await _dialogService.ShowFileDialogAsync(new FileDialogOptions
        {
            Filter = filter,
            Title = "Save File",
            SaveMode = true,
            DefaultFileName = defaultName
        });
        return result?.FilePath;
    }
}

public class AppInfoService : IAppInfoService
{
    public string AppName => "FocusFlow";
    public string Version => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
    public string BuildDate => GetBuildDate();
    public string DataDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusFlow");
    public string LogsDirectory => Path.Combine(DataDirectory, "Logs");

    public Task OpenFolderAsync(string path)
    {
        if (Directory.Exists(path))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true });
        }
        return Task.CompletedTask;
    }

    public Task OpenUrlAsync(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        return Task.CompletedTask;
    }

    public Task RestartAppAsync()
    {
        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            throw new InvalidOperationException("Could not determine the FocusFlow executable path.");
        }

        Process.Start(new ProcessStartInfo(executablePath) { UseShellExecute = true });
        Application.Current.Shutdown();
        return Task.CompletedTask;
    }

    private string GetBuildDate()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            var location = string.IsNullOrWhiteSpace(assembly.Location)
                ? Environment.ProcessPath
                : assembly.Location;
            if (string.IsNullOrWhiteSpace(location))
            {
                return "Unknown";
            }
            var fileInfo = new FileInfo(location);
            return fileInfo.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
        }
        catch
        {
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        }
    }
}

public class KeyboardShortcutService : IKeyboardShortcutService
{
    private readonly Dictionary<string, (KeyCombination Combination, Action Callback)> _hotkeys = new();
    private readonly ILogger<KeyboardShortcutService> _logger;

    public KeyboardShortcutService(ILogger<KeyboardShortcutService> logger)
    {
        _logger = logger;
    }

    public void RegisterGlobalHotkey(string name, KeyCombination combination, Action callback)
    {
        // Implementation would use RegisterHotKey Windows API
        // For now, store for reference
        _hotkeys[name] = (combination, callback);
        _logger.LogInformation("Registered hotkey: {Name} = {Combination}", name, combination);
    }

    public void UnregisterGlobalHotkey(string name)
    {
        _hotkeys.Remove(name);
    }

    public void UnregisterAll()
    {
        _hotkeys.Clear();
    }
}

public class VoiceInputService : IVoiceInputService
{
    private readonly ILogger<VoiceInputService> _logger;
    private SpeechRecognitionEngine? _recognizer;
    private CancellationTokenSource? _cts;

    public bool IsListening => _recognizer != null && _cts != null && !_cts.Token.IsCancellationRequested;
    public event Action<string>? SpeechRecognized;
    public event Action<string>? SpeechError;

    public VoiceInputService(ILogger<VoiceInputService> logger)
    {
        _logger = logger;
    }

    public async Task<string?> StartListeningAsync(CancellationToken cancellationToken)
    {
        try
        {
            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _recognizer = new SpeechRecognitionEngine(new System.Globalization.CultureInfo("en-US"));

            var grammar = new DictationGrammar();
            _recognizer.LoadGrammar(grammar);

            _recognizer.SetInputToDefaultAudioDevice();
            _recognizer.SpeechRecognized += OnSpeechRecognized;
            _recognizer.RecognizeCompleted += OnRecognizeCompleted;
            _recognizer.RecognizeAsync(RecognizeMode.Multiple);

            _logger.LogInformation("Voice input started");

            // Wait for cancellation
            await Task.Run(() => _cts.Token.WaitHandle.WaitOne(), cancellationToken);

            return null; // Continuous recognition, results come via event
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Voice input error");
            SpeechError?.Invoke(ex.Message);
            return null;
        }
    }

    public void StopListening()
    {
        _cts?.Cancel();
        _recognizer?.Dispose();
        _recognizer = null;
        _logger.LogInformation("Voice input stopped");
    }

    private void OnSpeechRecognized(object? sender, SpeechRecognizedEventArgs e)
    {
        if (e.Result.Confidence > 0.7)
        {
            SpeechRecognized?.Invoke(e.Result.Text);
        }
    }

    private void OnRecognizeCompleted(object? sender, RecognizeCompletedEventArgs e)
    {
        if (e.Error != null)
        {
            SpeechError?.Invoke(e.Error.Message);
        }
    }
}

public class UpdateService : IUpdateService
{
    private readonly ILogger<UpdateService> _logger;
    private readonly HttpClient _httpClient;

    public event Action<UpdateInfo>? UpdateAvailable;

    public UpdateService(ILogger<UpdateService> logger, HttpClient httpClient)
    {
        _logger = logger;
        _httpClient = httpClient;
    }

    public async Task<UpdateInfo?> CheckForUpdatesAsync()
    {
        try
        {
            // Check GitHub releases or custom update endpoint
            var response = await _httpClient.GetStringAsync("https://api.github.com/repos/focusflow/focusflow/releases/latest");
            // Parse and return update info
            return null; // Placeholder
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to check for updates");
            return null;
        }
    }

    public async Task DownloadAndInstallAsync(UpdateInfo update, IProgress<double> progress)
    {
        // Download installer and run it
        await Task.CompletedTask;
    }
}

public class AnalyticsService : IAnalyticsService
{
    private readonly ILogger<AnalyticsService> _logger;
    private readonly Queue<(string Event, Dictionary<string, object>? Properties)> _eventQueue = new();
    private readonly Timer _flushTimer;

    public AnalyticsService(ILogger<AnalyticsService> logger)
    {
        _logger = logger;
        _flushTimer = new Timer(FlushQueue, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public void TrackEvent(string eventName, Dictionary<string, object>? properties = null)
    {
        lock (_eventQueue)
        {
            _eventQueue.Enqueue((eventName, properties));
        }
    }

    public void TrackScreenView(string screenName)
    {
        TrackEvent("screen_view", new Dictionary<string, object> { ["screen"] = screenName });
    }

    public void SetUserProperty(string name, object value)
    {
        TrackEvent("user_property", new Dictionary<string, object> { ["name"] = name, ["value"] = value });
    }

    public Task FlushAsync()
    {
        FlushQueue(null);
        return Task.CompletedTask;
    }

    private void FlushQueue(object? state)
    {
        List<(string, Dictionary<string, object>?)> events;
        lock (_eventQueue)
        {
            events = _eventQueue.ToList();
            _eventQueue.Clear();
        }

        if (events.Count > 0)
        {
            // Send to analytics endpoint
            _logger.LogDebug("Flushing {Count} analytics events", events.Count);
        }
    }
}

// Helper dialog classes
public class InputDialog : Window
{
    public string Message { get; set; } = "";
    public string Placeholder { get; set; } = "";
    public string DefaultValue { get; set; } = "";
    public string ResponseText { get; private set; } = "";

    public InputDialog()
    {
        Width = 400;
        Height = 200;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.SingleBorderWindow;
        ResizeMode = ResizeMode.NoResize;

        var stack = new StackPanel { Margin = new Thickness(20) };
        stack.Children.Add(new TextBlock { Text = Message, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap });

        var textBox = new TextBox
        {
            Text = DefaultValue,
            Margin = new Thickness(0, 0, 0, 20),
            Padding = new Thickness(10)
        };
        stack.Children.Add(textBox);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var okBtn = new Button { Content = "OK", Width = 80, Margin = new Thickness(0, 0, 10, 0) };
        var cancelBtn = new Button { Content = "Cancel", Width = 80 };

        okBtn.Click += (s, e) => { ResponseText = textBox.Text; DialogResult = true; Close(); };
        cancelBtn.Click += (s, e) => { DialogResult = false; Close(); };

        buttons.Children.Add(okBtn);
        buttons.Children.Add(cancelBtn);
        stack.Children.Add(buttons);

        Content = stack;
        Loaded += (s, e) => textBox.Focus();
    }
}

public class SelectionDialog<T> : Window
{
    public string Title { get; set; } = "";
    public List<T> Items { get; set; } = new();
    public Func<T, string> DisplaySelector { get; set; } = x => x?.ToString() ?? "";
    public T? SelectedItem { get; private set; }

    public SelectionDialog()
    {
        Width = 400;
        Height = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var listView = new ListView
        {
            ItemsSource = Items,
            ItemTemplate = CreateItemTemplate()
        };

        listView.MouseDoubleClick += (s, e) =>
        {
            if (listView.SelectedItem is T item)
            {
                SelectedItem = item;
                DialogResult = true;
                Close();
            }
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var okBtn = new Button { Content = "Select", Width = 80, Margin = new Thickness(0, 0, 10, 0) };
        var cancelBtn = new Button { Content = "Cancel", Width = 80 };

        okBtn.Click += (s, e) =>
        {
            if (listView.SelectedItem is T item)
            {
                SelectedItem = item;
                DialogResult = true;
            }
            Close();
        };
        cancelBtn.Click += (s, e) => { DialogResult = false; Close(); };

        buttons.Children.Add(okBtn);
        buttons.Children.Add(cancelBtn);

        var stack = new StackPanel { Margin = new Thickness(20) };
        stack.Children.Add(new TextBlock { Text = Title, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
        stack.Children.Add(listView);
        stack.Children.Add(buttons);

        Content = stack;
    }

    private DataTemplate CreateItemTemplate()
    {
        var template = new DataTemplate();
        var textBlock = new FrameworkElementFactory(typeof(TextBlock));
        textBlock.SetBinding(TextBlock.TextProperty, new Binding(".") { Converter = new FuncConverter<T, string>(DisplaySelector) });
        textBlock.SetValue(TextBlock.MarginProperty, new Thickness(10));
        template.VisualTree = textBlock;
        return template;
    }
}

public class FuncConverter<TFrom, TTo> : System.Windows.Data.IValueConverter
{
    private readonly Func<TFrom, TTo> _func;
    public FuncConverter(Func<TFrom, TTo> func) => _func = func;
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value is TFrom from ? _func(from) : default(TTo)!;
    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => throw new NotImplementedException();
}

public class ToastNotification : Window
{
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public NotificationType Type { get; set; } = NotificationType.Info;
    public TimeSpan Duration { get; set; } = TimeSpan.FromSeconds(5);

    public ToastNotification()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        Width = 350;
        SizeToContent = SizeToContent.Height;

        var border = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16),
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Opacity = 0.2 }
        };

        var brush = Type switch
        {
            NotificationType.Success => new SolidColorBrush((Color)Application.Current.Resources["SuccessBrush"]),
            NotificationType.Warning => new SolidColorBrush((Color)Application.Current.Resources["WarningBrush"]),
            NotificationType.Error => new SolidColorBrush((Color)Application.Current.Resources["ErrorBrush"]),
            _ => new SolidColorBrush((Color)Application.Current.Resources["PrimaryBrush"])
        };
        border.Background = brush;

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = Title, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 14 });
        stack.Children.Add(new TextBlock { Text = Message, Foreground = Brushes.White, FontSize = 13, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });

        border.Child = stack;
        Content = border;

        Loaded += async (s, e) =>
        {
            // Position at bottom right
            var screenWidth = SystemParameters.PrimaryScreenWidth;
            var screenHeight = SystemParameters.PrimaryScreenHeight;
            Left = screenWidth - Width - 20;
            Top = screenHeight - Height - 20;

            // Animate in
            Opacity = 0;
            var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300));
            BeginAnimation(OpacityProperty, anim);

            await Task.Delay(Duration);

            // Animate out
            var animOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200));
            animOut.Completed += (s2, e2) => Close();
            BeginAnimation(OpacityProperty, animOut);
        };
    }
}

public class FloatingTimerWindow : Window
{
    public event Action? DragStarted;
    public event Action? DragCompleted;

    private TextBlock _timeText = null!;
    private TextBlock _statusText = null!;
    private Border _progressRing = null!;

    public FloatingTimerWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        Width = 220;
        Height = 140;
        ResizeMode = ResizeMode.NoResize;

        var border = new Border
        {
            CornerRadius = new CornerRadius(16),
            Background = (Brush)Application.Current.Resources["SurfaceBrush"],
            BorderBrush = (Brush)Application.Current.Resources["OutlineVariantBrush"],
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.15 },
            Padding = new Thickness(16)
        };

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _timeText = new TextBlock
        {
            Text = "00:00",
            FontFamily = new FontFamily("JetBrains Mono"),
            FontSize = 48,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)Application.Current.Resources["OnSurfaceBrush"],
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Grid.SetRow(_timeText, 0);
        grid.Children.Add(_timeText);

        _statusText = new TextBlock
        {
            Text = "Ready",
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["OnSurfaceVariantBrush"],
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 8)
        };
        Grid.SetRow(_statusText, 1);
        grid.Children.Add(_statusText);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var playBtn = new Button { Content = "▶", Width = 40, Height = 40, Margin = new Thickness(4) };
        var pauseBtn = new Button { Content = "⏸", Width = 40, Height = 40, Margin = new Thickness(4) };
        var stopBtn = new Button { Content = "⏹", Width = 40, Height = 40, Margin = new Thickness(4) };
        buttons.Children.Add(playBtn);
        buttons.Children.Add(pauseBtn);
        buttons.Children.Add(stopBtn);
        Grid.SetRow(buttons, 2);
        grid.Children.Add(buttons);

        border.Child = grid;
        Content = border;

        MouseLeftButtonDown += (s, e) => { DragStarted?.Invoke(); DragMove(); DragCompleted?.Invoke(); };
    }

    public void UpdateDisplay(CoreModels.SessionTimeSnapshot snapshot)
    {
        _timeText.Text = snapshot.RemainingTimeFormatted;
        _statusText.Text = snapshot.Status switch
        {
            CoreModels.SessionStatus.Active => "Focusing",
            CoreModels.SessionStatus.OnBreak => "On Break",
            CoreModels.SessionStatus.Paused => "Paused",
            _ => "Ready"
        };
    }
}

// ============================================================
// NEW SERVICE IMPLEMENTATIONS
// ============================================================

public class SettingsService : ISettingsService
{
    private readonly ILogger<SettingsService> _logger;
    private readonly ISettingsRepository _settingsRepository;
    private Dictionary<string, object> _cache = new();
    private bool _cacheLoaded = false;

    public SettingsService(ILogger<SettingsService> logger, ISettingsRepository settingsRepository)
    {
        _logger = logger;
        _settingsRepository = settingsRepository;
    }

    private async Task EnsureCacheLoadedAsync()
    {
        if (!_cacheLoaded)
        {
            _cache = await _settingsRepository.GetAllAsync();
            _cacheLoaded = true;
        }
    }

    public async Task<Dictionary<string, object>> GetAllAsync()
    {
        await EnsureCacheLoadedAsync();
        return new Dictionary<string, object>(_cache);
    }

    public T GetValue<T>(string key, T defaultValue = default!)
    {
        if (_cache.TryGetValue(key, out var value) && value is T typedValue)
            return typedValue;
        return defaultValue;
    }

    public async Task<T> GetAsync<T>(string key) where T : struct
    {
        await EnsureCacheLoadedAsync();
        if (_cache.TryGetValue(key, out var value) && value is T typedValue)
            return typedValue;
        var result = await _settingsRepository.GetAsync<T>(key);
        return result ?? default;
    }

    public async Task SetAsync<T>(string key, T value) where T : struct
    {
        await EnsureCacheLoadedAsync();
        _cache[key] = value!;
        await _settingsRepository.SetAsync(key, value);
    }

    public async Task SaveAllAsync(Dictionary<string, object> settings)
    {
        await EnsureCacheLoadedAsync();
        foreach (var kvp in settings)
        {
            _cache[kvp.Key] = kvp.Value;
        }
        await _settingsRepository.SaveAllAsync(settings);
    }

    public async Task ResetAsync()
    {
        _cache.Clear();
        _cacheLoaded = false;
        await _settingsRepository.ClearAsync();
    }

    public async Task ClearCacheAsync()
    {
        _cache.Clear();
        _cacheLoaded = false;
    }

    public void SetValue<T>(string key, T value)
    {
        _cache[key] = value!;
    }

    public string GetDataFolderPath()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusFlow");
    }

    public async Task<long> GetDatabaseSizeAsync()
    {
        var dbPath = Path.Combine(GetDataFolderPath(), "focusflow.db");
        if (File.Exists(dbPath))
        {
            return new FileInfo(dbPath).Length;
        }
        return 0;
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync()
    {
        // Placeholder implementation
        return new UpdateCheckResult
        {
            HasUpdate = false,
            Version = "",
            ReleaseNotes = "",
            DownloadUrl = "",
            IsMandatory = false
        };
    }
}

public class SubjectService : ISubjectService
{
    private readonly ILogger<SubjectService> _logger;
    private readonly ISubjectRepository _repository;

    public SubjectService(ILogger<SubjectService> logger, ISubjectRepository repository)
    {
        _logger = logger;
        _repository = repository;
    }

    public async Task<List<CoreModels.Subject>> GetAllAsync()
    {
        return await _repository.GetAllAsync();
    }

    public async Task<CoreModels.Subject?> GetByIdAsync(Guid id)
    {
        // Repository expects long id, convert from Guid hash
        return await _repository.GetByIdAsync(id.GetHashCode());
    }

    public async Task<CoreModels.Subject> CreateAsync(CoreModels.Subject subject)
    {
        subject.Id = new Random().NextInt64(); // Generate a long ID for the entity
        subject.CreatedAt = new DateTimeOffset(DateTime.UtcNow).ToUnixTimeMilliseconds();
        subject.UpdatedAt = new DateTimeOffset(DateTime.UtcNow).ToUnixTimeMilliseconds();
        return await _repository.CreateAsync(subject);
    }

    public async Task<CoreModels.Subject> UpdateAsync(CoreModels.Subject subject)
    {
        subject.UpdatedAt = new DateTimeOffset(DateTime.UtcNow).ToUnixTimeMilliseconds();
        return await _repository.UpdateAsync(subject);
    }

    public async Task DeleteAsync(Guid id)
    {
        await _repository.DeleteAsync(id.GetHashCode());
    }

    public async Task<List<CoreModels.Subject>> GetActiveAsync()
    {
        return await _repository.GetActiveAsync();
    }
}

public class TaskService : ITaskService
{
    private readonly ILogger<TaskService> _logger;
    private readonly ITaskRepository _repository;

    public TaskService(ILogger<TaskService> logger, ITaskRepository repository)
    {
        _logger = logger;
        _repository = repository;
    }

    public async Task<List<CoreModels.StudyTaskEntity>> GetAllAsync()
    {
        var result = await _repository.GetAllAsync();
        return result.ToList();
    }

    public async Task<CoreModels.StudyTaskEntity?> GetByIdAsync(string id)
    {
        return await _repository.GetByIdAsync(id);
    }

    public async Task<List<CoreModels.StudyTaskEntity>> GetBySubjectAsync(long subjectId)
    {
        var result = await _repository.GetBySubjectIdAsync(subjectId);
        return result.ToList();
    }

    public async Task<List<CoreModels.StudyTaskEntity>> GetByStatusAsync(CoreModels.TaskStatus status)
    {
        var allTasks = await _repository.GetAllAsync();
        return allTasks.Where(t => t.Status == status).ToList();
    }

    public async Task<CoreModels.StudyTaskEntity> CreateAsync(CoreModels.StudyTaskEntity task)
    {
        task.Id = Guid.NewGuid().ToString();
        task.CreatedAt = new DateTimeOffset(DateTime.UtcNow).ToUnixTimeMilliseconds();
        task.UpdatedAt = new DateTimeOffset(DateTime.UtcNow).ToUnixTimeMilliseconds();
        return await _repository.AddAsync(task);
    }

    public async Task<CoreModels.StudyTaskEntity> UpdateAsync(CoreModels.StudyTaskEntity task)
    {
        task.UpdatedAt = new DateTimeOffset(DateTime.UtcNow).ToUnixTimeMilliseconds();
        await _repository.UpdateAsync(task);
        return task;
    }

    public async Task DeleteAsync(string id)
    {
        await _repository.DeleteAsync(id);
    }

    public async Task<int> GetCompletedCountAsync(long subjectId)
    {
        var allTasks = await _repository.GetBySubjectIdAsync(subjectId);
        return allTasks.Count(t => t.Status == CoreModels.TaskStatus.Completed);
    }

    public async Task<int> GetPendingCountAsync(long subjectId)
    {
        var allTasks = await _repository.GetBySubjectIdAsync(subjectId);
        return allTasks.Count(t => t.Status == CoreModels.TaskStatus.Pending);
    }
}

public class FocusSessionService : IFocusSessionService
{
    private readonly ILogger<FocusSessionService> _logger;
    private readonly IFocusSessionRepository _repository;

    public FocusSessionService(ILogger<FocusSessionService> logger, IFocusSessionRepository repository)
    {
        _logger = logger;
        _repository = repository;
    }

    public async Task<CoreModels.FocusSession?> GetSessionAsync(string id)
    {
        var entity = await _repository.GetByIdAsync(id);
        return entity != null ? ToModel(entity) : null;
    }

    public async Task<List<CoreModels.FocusSession>> GetSessionsAsync(DateTime startDate, DateTime endDate)
    {
        // Repository internally converts DateTime to long timestamps
        var entities = await _repository.GetSessionsAsync(startDate, endDate);
        return entities.Select(ToModel).ToList();
    }

    public async Task<List<CoreModels.FocusSession>> GetRecentSessionsAsync(long? subjectId, int count)
    {
        // Note: repository expects long timestamps, but this method signature uses int count
        // Handle conversion as needed
        var entities = await _repository.GetRecentSessionsAsync(subjectId, count);
        return entities.Select(ToModel).ToList();
    }

    public async Task<CoreModels.FocusSession> CreateAsync(CoreModels.FocusSession session)
    {
        session.Id = Guid.NewGuid();
        var entity = ToEntity(session);
        var createdEntity = await _repository.AddAsync(entity);
        return ToModel(createdEntity);
    }

    public async Task<CoreModels.FocusSession> UpdateAsync(CoreModels.FocusSession session)
    {
        // Convert service model to entity for repository
        var entity = ToEntity(session);
        await _repository.UpdateAsync(entity);
        return session;
    }

    public async Task DeleteAsync(string id)
    {
        await _repository.DeleteAsync(id);
    }

    public async Task<CoreModels.FocusSession?> GetActiveSessionAsync()
    {
        var entity = await _repository.GetActiveSessionAsync();
        return entity != null ? ToModel(entity) : null;
    }

    public async Task<CoreModels.FocusSession> StartSessionAsync(CoreModels.FocusSession session)
    {
        session.Status = CoreModels.SessionStatus.Active;
        session.StartedAt = DateTime.UtcNow;
        session.EndedAt = null;
        session.BreakMsCompleted = 0;
        session.BreakStartedAt = null;
        session.BreakEndsAt = null;
        session.TotalBreakMinutes = 0;
        session.TotalFocusMinutes = 0;
        return await CreateAsync(session);
    }

    public async Task<CoreModels.FocusSession> PauseSessionAsync(string sessionId)
    {
        var session = await GetSessionAsync(sessionId)
            ?? throw new InvalidOperationException("Session not found.");

        if (session.Status is not (CoreModels.SessionStatus.Active or CoreModels.SessionStatus.OnBreak))
            throw new InvalidOperationException("Only an active focus session or break can be paused.");

        session.EndedAt = DateTime.UtcNow;
        session.Status = CoreModels.SessionStatus.Paused;
        return await UpdateAsync(session);
    }

    public async Task<CoreModels.FocusSession> ResumeSessionAsync(string sessionId)
    {
        var session = await GetSessionAsync(sessionId)
            ?? throw new InvalidOperationException("Session not found.");

        if (session.Status != CoreModels.SessionStatus.Paused)
            throw new InvalidOperationException("Only a paused session can be resumed.");

        var now = DateTime.UtcNow;
        if (session.EndedAt.HasValue)
        {
            var pauseMs = Math.Max(0L, (long)(now - session.EndedAt.Value).TotalMilliseconds);
            session.StartedAt = session.StartedAt.AddMilliseconds(pauseMs);
            if (session.BreakStartedAt.HasValue)
                session.BreakStartedAt += pauseMs;
            if (session.BreakEndsAt.HasValue)
                session.BreakEndsAt += pauseMs;
        }

        session.EndedAt = null;
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        session.Status = session.BreakStartedAt.HasValue &&
                         session.BreakEndsAt.HasValue &&
                         nowMs < session.BreakEndsAt.Value
            ? CoreModels.SessionStatus.OnBreak
            : CoreModels.SessionStatus.Active;
        return await UpdateAsync(session);
    }

    public async Task<CoreModels.FocusSession> StartBreakAsync(string sessionId, int minutes)
    {
        if (minutes < 1 || minutes > 240)
            throw new ArgumentOutOfRangeException(nameof(minutes), "Break duration must be between 1 and 240 minutes.");

        var session = await GetSessionAsync(sessionId)
            ?? throw new InvalidOperationException("Session not found.");
        if (session.Status != CoreModels.SessionStatus.Active)
            throw new InvalidOperationException("A break can only start during an active focus session.");

        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        session.BreakStartedAt = nowMs;
        session.BreakEndsAt = nowMs + minutes * 60_000L;
        session.Status = CoreModels.SessionStatus.OnBreak;
        return await UpdateAsync(session);
    }

    public async Task<CoreModels.FocusSession> EndBreakAsync(string sessionId)
    {
        var session = await GetSessionAsync(sessionId)
            ?? throw new InvalidOperationException("Session not found.");
        if (session.Status != CoreModels.SessionStatus.OnBreak ||
            !session.BreakStartedAt.HasValue ||
            !session.BreakEndsAt.HasValue)
            return session;

        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var breakEndMs = Math.Min(nowMs, session.BreakEndsAt.Value);
        var completedBreakMs = Math.Max(0L, breakEndMs - session.BreakStartedAt.Value);
        session.BreakMsCompleted += completedBreakMs;
        session.TotalBreakMinutes = (int)Math.Round(session.BreakMsCompleted / 60_000d, MidpointRounding.AwayFromZero);
        session.BreakStartedAt = null;
        session.BreakEndsAt = null;
        session.Status = CoreModels.SessionStatus.Active;
        return await UpdateAsync(session);
    }

    public async Task<CoreModels.FocusSession> EndSessionAsync(string sessionId)
    {
        var session = await GetSessionAsync(sessionId)
            ?? throw new InvalidOperationException("Session not found.");

        var entity = ToEntity(session);
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var snapshot = FocusFlow.Core.Domain.Services.SessionClock.ComputeSnapshot(entity, nowMs);
        var endMs = session.Status == CoreModels.SessionStatus.Paused && entity.EndedAt.HasValue
            ? entity.EndedAt.Value
            : snapshot.IsTimedFinished
                ? FocusFlow.Core.Domain.Services.SessionClock.ComputeExactEndedAt(entity, nowMs)
                : nowMs;

        session.BreakMsCompleted = snapshot.BreakElapsedMs;
        session.TotalBreakMinutes = (int)Math.Round(snapshot.BreakElapsedMs / 60_000d, MidpointRounding.AwayFromZero);
        session.TotalFocusMinutes = (int)(snapshot.FocusElapsedMs / 60_000L);
        session.BreakStartedAt = null;
        session.BreakEndsAt = null;
        session.Status = CoreModels.SessionStatus.Completed;
        session.EndedAt = DateTimeOffset.FromUnixTimeMilliseconds(endMs).UtcDateTime;
        return await UpdateAsync(session);
    }

    public async Task<CoreModels.FocusSession> CancelSessionAsync(string sessionId)
    {
        var session = await GetSessionAsync(sessionId)
            ?? throw new InvalidOperationException("Session not found.");

        var entity = ToEntity(session);
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var snapshot = FocusFlow.Core.Domain.Services.SessionClock.ComputeSnapshot(entity, nowMs);
        var endMs = session.Status == CoreModels.SessionStatus.Paused && entity.EndedAt.HasValue
            ? entity.EndedAt.Value
            : nowMs;

        session.BreakMsCompleted = snapshot.BreakElapsedMs;
        session.TotalBreakMinutes = (int)Math.Round(snapshot.BreakElapsedMs / 60_000d, MidpointRounding.AwayFromZero);
        session.TotalFocusMinutes = (int)(snapshot.FocusElapsedMs / 60_000L);
        session.BreakStartedAt = null;
        session.BreakEndsAt = null;
        session.Status = CoreModels.SessionStatus.Cancelled;
        session.EndedAt = DateTimeOffset.FromUnixTimeMilliseconds(endMs).UtcDateTime;
        return await UpdateAsync(session);
    }

    public async Task AddPhaseAsync(string sessionId, CoreModels.FocusSessionPhase phase)
    {
        var session = await GetSessionAsync(sessionId);
        if (session != null)
        {
            session.Phases ??= new List<CoreModels.FocusSessionPhase>();
            session.Phases.Add(phase);
            await UpdateAsync(session);
        }
    }

    public async Task UpdatePhaseAsync(string sessionId, CoreModels.FocusSessionPhase phase)
    {
        var session = await GetSessionAsync(sessionId);
        if (session != null && session.Phases != null)
        {
            var existing = session.Phases.FirstOrDefault(p => p.PhaseNumber == phase.PhaseNumber);
            if (existing != null)
            {
                session.Phases.Remove(existing);
                session.Phases.Add(phase);
                await UpdateAsync(session);
            }
        }
    }

    public async Task AddTaskAsync(string sessionId, CoreModels.FocusSessionTask task)
    {
        var session = await GetSessionAsync(sessionId);
        if (session != null)
        {
            session.Tasks ??= new List<CoreModels.FocusSessionTask>();
            session.Tasks.Add(task);
            await UpdateAsync(session);
        }
    }

    public async Task UpdateTaskAsync(string sessionId, CoreModels.FocusSessionTask task)
    {
        var session = await GetSessionAsync(sessionId);
        if (session != null && session.Tasks != null)
        {
            var existing = session.Tasks.FirstOrDefault(t => t.Id == task.Id);
            if (existing != null)
            {
                existing.Title = task.Title;
                existing.Description = task.Description;
                existing.EstimatedMinutes = task.EstimatedMinutes;
                existing.Priority = task.Priority;
                existing.IsCompleted = task.IsCompleted;
                existing.CompletedAt = task.CompletedAt;
                await UpdateAsync(session);
            }
        }
    }

    public async Task<List<CoreModels.FocusSession>> GetSessionsBySubjectAsync(long subjectId, DateTime startDate, DateTime endDate)
    {
        var entities = await _repository.GetSessionsBySubjectAsync(subjectId, startDate, endDate);
        return entities.Select(ToModel).ToList();
    }

    public async Task<TimeSpan> GetTotalFocusTimeAsync(DateTime startDate, DateTime endDate)
    {
        var entities = await _repository.GetSessionsAsync(startDate, endDate);
        var totalMs = entities
            .Where(e => e.Status == Entities.SessionStatus.Completed)
            .Sum(entity => FocusFlow.Core.Domain.Services.SessionClock
                .ComputeSnapshot(entity, entity.EndedAt ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                .FocusElapsedMs);
        return TimeSpan.FromMilliseconds(totalMs);
    }

    public TimeSpan GetTotalFocusTime()
    {
        // Return a default/cached value or compute from recent sessions
        // For now return zero as synchronous method
        return TimeSpan.Zero;
    }

    // Helper to convert ViewModel to Entity for repository
    private Entities.FocusSessionEntity ToEntity(CoreModels.FocusSession session)
    {
        return new Entities.FocusSessionEntity
        {
            Id = session.Id.ToString(),
            Title = session.Title,
            Notes = session.Notes,
            StartedAt = new DateTimeOffset(session.StartedAt.ToUniversalTime()).ToUnixTimeMilliseconds(),
            EndedAt = session.EndedAt.HasValue ? new DateTimeOffset(session.EndedAt.Value.ToUniversalTime()).ToUnixTimeMilliseconds() : null,
            PlannedDurationMinutes = session.PlannedDurationMinutes,
            Status = (Entities.SessionStatus)session.Status,
            SessionMode = (Entities.SessionMode)session.Mode,
            BreakMsCompleted = session.BreakMsCompleted,
            BreakStartedAt = session.BreakStartedAt,
            BreakEndsAt = session.BreakEndsAt,
            TotalBreakMinutes = session.TotalBreakMinutes,
            TotalFocusMinutes = session.TotalFocusMinutes,
            CompletedPomodoros = session.CompletedPomodoros,
            InterruptionCount = session.InterruptionCount,
            Mood = session.Mood,
            BreakConfigJson = session.BreakConfigJson,
            SessionType = (Entities.SessionType)session.Mode,
            IsOpenEnded = session.IsOpenEnded,
            SubjectId = session.SubjectId,
            SessionChapters = session.Phases?.Select((p, i) => new Entities.SessionChapterEntity
            {
                Id = Guid.NewGuid().ToString(),
                SessionId = session.Id.ToString(),
                SubjectId = session.SubjectId ?? 0,
                ChapterId = null
            }).ToList() ?? new(),
            SessionTasks = session.Tasks?.Select(t => new Entities.SessionTaskEntity
            {
                Id = t.Id ?? Guid.NewGuid().ToString(),
                SessionId = session.Id.ToString(),
                TaskId = t.Id ?? Guid.NewGuid().ToString(),
                ChapterId = t.ChapterId,
                Completed = t.IsCompleted,
                CompletedAt = t.CompletedAt
            }).ToList() ?? new()
        };
    }

    // Helper to convert Entity to ViewModel
    private CoreModels.FocusSession ToModel(Entities.FocusSessionEntity entity)
    {
        return new CoreModels.FocusSession
        {
            Id = Guid.Parse(entity.Id),
            Title = entity.Title,
            Notes = entity.Notes,
            SubjectId = entity.SubjectId,
            Mode = (CoreModels.SessionMode)entity.SessionMode,
            StartedAt = DateTimeOffset.FromUnixTimeMilliseconds(entity.StartedAt).UtcDateTime,
            EndedAt = entity.EndedAt.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(entity.EndedAt.Value).UtcDateTime : null,
            TotalFocusMinutes = entity.TotalFocusMinutes,
            TotalBreakMinutes = entity.TotalBreakMinutes,
            CompletedPomodoros = entity.CompletedPomodoros,
            InterruptionCount = entity.InterruptionCount,
            Mood = entity.Mood,
            Status = (CoreModels.SessionStatus)entity.Status,
            IsOpenEnded = entity.IsOpenEnded,
            PlannedDurationMinutes = entity.PlannedDurationMinutes,
            BreakMsCompleted = entity.BreakMsCompleted,
            BreakStartedAt = entity.BreakStartedAt,
            BreakEndsAt = entity.BreakEndsAt,
            BreakConfigJson = entity.BreakConfigJson,
            Tasks = entity.SessionTasks?.Select(t => new CoreModels.FocusSessionTask
            {
                Id = t.Id,
                Title = string.Empty,
                IsCompleted = t.Completed,
                CompletedAt = t.CompletedAt,
                ChapterId = t.ChapterId
            }).ToList() ?? new(),
            Phases = entity.SessionChapters?.Select((c, i) => new CoreModels.FocusSessionPhase
            {
                PhaseNumber = i + 1,
                Type = CoreModels.SessionPhaseType.Focus,
                StartedAt = DateTimeOffset.FromUnixTimeMilliseconds(entity.StartedAt).DateTime,
                EndedAt = entity.EndedAt.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(entity.EndedAt.Value).DateTime : DateTime.Now,
                PlannedMinutes = entity.PlannedDurationMinutes ?? 25,
                IsCompleted = entity.Status == Entities.SessionStatus.Completed,
                Interruptions = 0
            }).ToList() ?? new()
        };
    }
}

public class AIProviderService : IAIProviderService
{
    private readonly ILogger<AIProviderService> _logger;
    private readonly IAIProviderRepository _repository;
    private readonly IHttpClientFactory _httpClientFactory;

    public AIProviderService(ILogger<AIProviderService> logger, IAIProviderRepository repository, IHttpClientFactory httpClientFactory)
    {
        _logger = logger;
        _repository = repository;
        _httpClientFactory = httpClientFactory;
    }

    public async Task<List<CoreModels.AIProvider>> GetAllAsync()
    {
        return await _repository.GetAllAsync();
    }

    public async Task<CoreModels.AIProvider?> GetByIdAsync(Guid id)
    {
        return await _repository.GetByIdAsync(id);
    }

    public async Task<CoreModels.AIProvider?> GetDefaultAsync()
    {
        return await _repository.GetDefaultAsync();
    }

    public async Task<CoreModels.AIProvider> CreateAsync(CoreModels.AIProvider provider)
    {
        provider.Id = Guid.NewGuid();
        provider.CreatedAt = DateTime.UtcNow;
        provider.UpdatedAt = DateTime.UtcNow;
        return await _repository.AddAsync(provider);
    }

    public async Task<CoreModels.AIProvider> UpdateAsync(CoreModels.AIProvider provider)
    {
        provider.UpdatedAt = DateTime.UtcNow;
        return await _repository.UpdateAsync(provider);
    }

    public async Task<CoreModels.AIProvider> SaveAsync(CoreModels.AIProvider provider)
    {
        provider.UpdatedAt = DateTime.UtcNow;
        if (provider.Id == Guid.Empty)
        {
            provider.Id = Guid.NewGuid();
            provider.CreatedAt = DateTime.UtcNow;
            return await _repository.AddAsync(provider);
        }
        return await _repository.UpdateAsync(provider);
    }

    public async Task DeleteAsync(Guid id)
    {
        await _repository.DeleteAsync(id);
    }

    public async Task SetDefaultAsync(Guid id)
    {
        await _repository.SetDefaultAsync(id);
    }

    public async Task<CoreModels.AIProviderTestResult> TestAsync(Guid providerId, string prompt)
    {
        var provider = await GetByIdAsync(providerId);
        if (provider == null)
        {
            return new CoreModels.AIProviderTestResult { Success = false, Error = "Provider not found" };
        }

        try
        {
            // Implementation would call the actual AI provider API
            var response = await CallProviderAsync(provider, new List<CoreModels.ChatMessage>
            {
                new() { Role = "user", Content = prompt }
            });
            return new CoreModels.AIProviderTestResult { Success = true, Response = response };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to test AI provider {ProviderId}", providerId);
            return new CoreModels.AIProviderTestResult { Success = false, Error = ex.Message };
        }
    }

    public async Task<string> GenerateStudyPlanAsync(string prompt, Guid? providerId = null)
    {
        var provider = providerId.HasValue ? await GetByIdAsync(providerId.Value) : await GetDefaultAsync();
        if (provider == null)
            throw new InvalidOperationException("No AI provider configured");

        return await CallProviderAsync(provider, new List<CoreModels.ChatMessage>
        {
            new() { Role = "user", Content = prompt }
        });
    }

    public async Task<string> GenerateSubjectPlanAsync(string subjectName, List<string> chapters, int days, Guid? providerId = null)
    {
        var prompt = $"Create a {days}-day study plan for {subjectName} covering chapters: {string.Join(", ", chapters)}. Include daily goals, time estimates, and review sessions.";
        return await GenerateStudyPlanAsync(prompt, providerId);
    }

    public async Task<string> ChatAsync(List<CoreModels.ChatMessage> messages, Guid? providerId = null)
    {
        var provider = providerId.HasValue ? await GetByIdAsync(providerId.Value) : await GetDefaultAsync();
        if (provider == null)
            throw new InvalidOperationException("No AI provider configured");

        return await CallProviderAsync(provider, messages);
    }

    private async Task<string> CallProviderAsync(CoreModels.AIProvider provider, List<CoreModels.ChatMessage> messages)
    {
        if (messages == null || messages.Count == 0)
            throw new ArgumentException("At least one chat message is required.", nameof(messages));

        var apiKey = ResolveProviderApiKey(provider);
        var baseUrl = string.IsNullOrWhiteSpace(provider.BaseUrl)
            ? DefaultProviderBaseUrl(provider.ProviderType)
            : provider.BaseUrl.Trim().TrimEnd('/');
        var model = string.IsNullOrWhiteSpace(provider.Model)
            ? DefaultProviderModel(provider.ProviderType)
            : provider.Model.Trim();

        if (provider.ProviderType is CoreModels.AiProviderType.GEMINI or CoreModels.AiProviderType.FIREBASE_AI)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
                throw new InvalidOperationException("A Gemini API key is required. Add it to this provider or set GEMINI_API_KEY.");
            return await CallGeminiProviderAsync(baseUrl, apiKey, model, messages);
        }

        if (baseUrl.Contains("api.anthropic.com", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(apiKey))
                throw new InvalidOperationException("An Anthropic API key is required.");
            return await CallAnthropicProviderAsync(baseUrl, apiKey, model, provider.MaxTokens, messages);
        }

        if (OpenAiCompatHelper.RequiresApiKey(provider.ProviderType) && string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException($"An API key is required for {provider.Name}.");

        var normalizedBaseUrl = ResolveOpenAiBaseUrl(baseUrl);
        var messageArray = new JsonArray();
        foreach (var message in messages)
        {
            messageArray.Add(new JsonObject
            {
                ["role"] = NormalizeProviderRole(message.Role),
                ["content"] = message.Content
            });
        }

        var payload = new JsonObject
        {
            ["model"] = model,
            ["messages"] = messageArray,
            ["temperature"] = Math.Clamp(provider.Temperature, 0d, 2d),
            ["max_tokens"] = Math.Clamp(provider.MaxTokens <= 0 ? 2048 : provider.MaxTokens, 1, 32768)
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, normalizedBaseUrl)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(apiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        if (provider.ProviderType == CoreModels.AiProviderType.FREE_LLM_API)
            request.Headers.TryAddWithoutValidation("x-freellmapi-model", model);

        using var response = await _httpClientFactory.CreateClient("FocusFlow.AI").SendAsync(request);
        var responseBody = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"AI provider returned HTTP {(int)response.StatusCode}: {TruncateAiError(responseBody)}");

        var (text, _) = OpenAiCompatHelper.ExtractContentFromChatResponse(responseBody);
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("AI provider returned an empty response.");
        return text;
    }

    private async Task<string> CallGeminiProviderAsync(
        string baseUrl,
        string apiKey,
        string model,
        List<CoreModels.ChatMessage> messages)
    {
        if (!baseUrl.Contains("/v1beta", StringComparison.OrdinalIgnoreCase) &&
            !baseUrl.Contains("/v1", StringComparison.OrdinalIgnoreCase))
            baseUrl += "/v1beta";

        var contents = new JsonArray();
        var systemMessages = new List<string>();
        foreach (var message in messages)
        {
            if (message.Role.Equals("system", StringComparison.OrdinalIgnoreCase))
            {
                systemMessages.Add(message.Content);
                continue;
            }

            contents.Add(new JsonObject
            {
                ["role"] = message.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "model" : "user",
                ["parts"] = new JsonArray(new JsonObject { ["text"] = message.Content })
            });
        }

        var payload = new JsonObject { ["contents"] = contents };
        var systemText = string.Join("\n\n", systemMessages);
        if (!string.IsNullOrWhiteSpace(systemText))
            payload["systemInstruction"] = new JsonObject
            {
                ["parts"] = new JsonArray(new JsonObject { ["text"] = systemText })
            };

        var url = $"{baseUrl.TrimEnd('/')}/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(apiKey)}";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
        using var response = await _httpClientFactory.CreateClient("FocusFlow.AI").SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Gemini returned HTTP {(int)response.StatusCode}: {TruncateAiError(body)}");

        using var doc = JsonDocument.Parse(body);
        var parts = doc.RootElement.GetProperty("candidates")[0]
            .GetProperty("content").GetProperty("parts");
        var result = string.Concat(parts.EnumerateArray()
            .Where(p => p.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
            .Select(p => p.GetProperty("text").GetString()));
        return string.IsNullOrWhiteSpace(result)
            ? throw new InvalidOperationException("Gemini returned an empty response.")
            : result;
    }

    private async Task<string> CallAnthropicProviderAsync(
        string baseUrl,
        string apiKey,
        string model,
        int maxTokens,
        List<CoreModels.ChatMessage> messages)
    {
        var endpointBase = baseUrl.TrimEnd('/');
        if (endpointBase.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            endpointBase = endpointBase[..^3];

        var systemText = string.Join("\n\n", messages
            .Where(m => m.Role.Equals("system", StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Content));
        var contentMessages = new JsonArray();
        foreach (var message in messages.Where(m => !m.Role.Equals("system", StringComparison.OrdinalIgnoreCase)))
        {
            contentMessages.Add(new JsonObject
            {
                ["role"] = message.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user",
                ["content"] = message.Content
            });
        }

        var payload = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = Math.Clamp(maxTokens <= 0 ? 2048 : maxTokens, 1, 32768),
            ["messages"] = contentMessages
        };
        if (!string.IsNullOrWhiteSpace(systemText)) payload["system"] = systemText;

        using var request = new HttpRequestMessage(HttpMethod.Post, endpointBase + "/v1/messages")
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
        request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");

        using var response = await _httpClientFactory.CreateClient("FocusFlow.AI").SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Anthropic returned HTTP {(int)response.StatusCode}: {TruncateAiError(body)}");

        using var doc = JsonDocument.Parse(body);
        var content = doc.RootElement.GetProperty("content");
        var result = string.Concat(content.EnumerateArray()
            .Where(part => part.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
            .Select(part => part.GetProperty("text").GetString()));
        return string.IsNullOrWhiteSpace(result)
            ? throw new InvalidOperationException("Anthropic returned an empty response.")
            : result;
    }

    private static string ResolveProviderApiKey(CoreModels.AIProvider provider)
    {
        if (!string.IsNullOrWhiteSpace(provider.ApiKey))
            return provider.ApiKey.Trim();

        var name = provider.ProviderType switch
        {
            CoreModels.AiProviderType.OPENAI => "OPENAI_API_KEY",
            CoreModels.AiProviderType.GEMINI => "GEMINI_API_KEY",
            CoreModels.AiProviderType.OPENROUTER => "OPENROUTER_API_KEY",
            CoreModels.AiProviderType.FIREBASE_AI => "FOCUSFLOW_GEMINI_API_KEY",
            _ => "FOCUSFLOW_AI_API_KEY"
        };
        return Environment.GetEnvironmentVariable(name)?.Trim() ?? "";
    }

    private static string DefaultProviderBaseUrl(CoreModels.AiProviderType type) => type switch
    {
        CoreModels.AiProviderType.FREE_LLM_API => FreeLlmApiDefaults.DefaultBaseUrl,
        CoreModels.AiProviderType.OPENAI => "https://api.openai.com/v1",
        CoreModels.AiProviderType.GEMINI or CoreModels.AiProviderType.FIREBASE_AI => "https://generativelanguage.googleapis.com/v1beta",
        CoreModels.AiProviderType.OPENROUTER => "https://openrouter.ai/api/v1",
        _ => ""
    };

    private static string DefaultProviderModel(CoreModels.AiProviderType type) => type switch
    {
        CoreModels.AiProviderType.FREE_LLM_API => FreeLlmApiDefaults.DefaultModel,
        CoreModels.AiProviderType.OPENAI => "gpt-4o-mini",
        CoreModels.AiProviderType.GEMINI or CoreModels.AiProviderType.FIREBASE_AI => "gemini-2.0-flash",
        CoreModels.AiProviderType.OPENROUTER => "openai/gpt-4o-mini",
        _ => "gpt-4o-mini"
    };

    private static string ResolveOpenAiBaseUrl(string baseUrl)
    {
        var clean = baseUrl.TrimEnd('/');
        if (clean.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            return clean;
        return clean.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
            ? clean + "/chat/completions"
            : clean + "/v1/chat/completions";
    }

    private static string NormalizeProviderRole(string role) =>
        role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" :
        role.Equals("system", StringComparison.OrdinalIgnoreCase) ? "system" : "user";

    private static string TruncateAiError(string value) =>
        value.Length <= 500 ? value : value[..500] + "…";
}

public class BlockingService : IBlockingService
{
    private readonly ILogger<BlockingService> _logger;
    private readonly IBlockRuleRepository _blockRuleRepository;
    private readonly IBlockedAppRepository _blockedAppRepository;
    private readonly IBlockedWebsiteRepository _blockedWebsiteRepository;
    private readonly INativeMessagingHost _nativeMessagingHost;
    private readonly IFocusSessionService _focusSessionService;
    private readonly FocusFlow.WindowsServices.Services.ProcessMonitorService _processMonitorService;
    private bool _isBlockingActive = false;
    private List<string> _blockedApps = new();
    private List<string> _blockedSites = new();

    public BlockingService(
        ILogger<BlockingService> logger,
        IBlockRuleRepository blockRuleRepository,
        IBlockedAppRepository blockedAppRepository,
        IBlockedWebsiteRepository blockedWebsiteRepository,
        INativeMessagingHost nativeMessagingHost,
        IFocusSessionService focusSessionService,
        FocusFlow.WindowsServices.Services.ProcessMonitorService processMonitorService)
    {
        _logger = logger;
        _blockRuleRepository = blockRuleRepository;
        _blockedAppRepository = blockedAppRepository;
        _blockedWebsiteRepository = blockedWebsiteRepository;
        _nativeMessagingHost = nativeMessagingHost;
        _focusSessionService = focusSessionService;
        _processMonitorService = processMonitorService;
    }

    public async Task<List<CoreModels.BlockedApp>> GetBlockedAppsAsync()
    {
        var entities = await _blockedAppRepository.GetAllAsync();
        return entities.ToList();
    }

    public async Task<CoreModels.BlockedApp?> GetBlockedAppAsync(Guid id)
    {
        return await _blockedAppRepository.GetByIdAsync(id);
    }

    public async Task<CoreModels.BlockedApp> SaveBlockedAppAsync(CoreModels.BlockedApp app)
    {
        if (app.Id == Guid.Empty) app.Id = Guid.NewGuid();
        app.AddedAt = DateTime.UtcNow;
        return await _blockedAppRepository.AddAsync(app);
    }

    public async Task DeleteBlockedAppAsync(Guid id)
    {
        await _blockedAppRepository.DeleteAsync(id);
    }

    public async Task<List<CoreModels.BlockedWebsite>> GetBlockedWebsitesAsync()
    {
        var entities = await _blockedWebsiteRepository.GetAllAsync();
        return entities.ToList();
    }

    public async Task<CoreModels.BlockedWebsite?> GetBlockedWebsiteAsync(Guid id)
    {
        return await _blockedWebsiteRepository.GetByIdAsync(id);
    }

    public async Task<CoreModels.BlockedWebsite> SaveBlockedWebsiteAsync(CoreModels.BlockedWebsite website)
    {
        if (website.Id == Guid.Empty) website.Id = Guid.NewGuid();
        website.AddedAt = DateTime.UtcNow;
        return await _blockedWebsiteRepository.AddAsync(website);
    }

    public async Task DeleteBlockedWebsiteAsync(Guid id)
    {
        await _blockedWebsiteRepository.DeleteAsync(id);
    }

    public async Task<List<CoreModels.BlockRule>> GetBlockRulesAsync()
    {
        var entities = await _blockRuleRepository.GetAllAsync();
        return entities.ToList();
    }

    public async Task<CoreModels.BlockRule?> GetBlockRuleAsync(Guid id)
    {
        return await _blockRuleRepository.GetByIdAsync(id);
    }

    public async Task<CoreModels.BlockRule> SaveBlockRuleAsync(CoreModels.BlockRule rule)
    {
        if (rule.Id == Guid.Empty) rule.Id = Guid.NewGuid();
        rule.CreatedAt = DateTime.UtcNow;
        rule.UpdatedAt = DateTime.UtcNow;
        return await _blockRuleRepository.CreateAsync(rule);
    }

    public async Task DeleteBlockRuleAsync(Guid id)
    {
        await _blockRuleRepository.DeleteAsync(id);
    }

    public async Task<bool> TestBrowserExtensionAsync()
    {
        return await _nativeMessagingHost.TestConnectionAsync();
    }

    public async Task<bool> StartBlockingAsync(CoreModels.BlockingConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        _blockedApps = (config.BlockedApps ?? new List<string>())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _blockedSites = (config.BlockedDomains ?? new List<string>())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // The Windows port currently has no working native-messaging executable.
        // Keep app enforcement independent; website enforcement is not reported as active.
        var processPolicy = new FocusFlow.Core.Domain.Models.BlockPolicyConfig(
            Mode: FocusFlow.Core.Domain.Models.BlockMode.SELECTED,
            BlockedApps: _blockedApps,
            AllowedApps: Array.Empty<string>(),
            YouTubeAllowlistPatterns: Array.Empty<string>(),
            EnableBrowserExtension: false);

        _processMonitorService.SetSessionActive(_blockedApps.Count > 0, processPolicy);

        var nativeHostStarted = false;
        try
        {
            nativeHostStarted = await _nativeMessagingHost.StartAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Browser native messaging is unavailable; app blocking remains enabled.");
        }

        _isBlockingActive = _blockedApps.Count > 0;
        if (_blockedSites.Count > 0 && !nativeHostStarted)
        {
            _logger.LogWarning("Website rules are saved, but browser enforcement is unavailable because the native messaging host is not implemented.");
        }

        return _isBlockingActive;
    }

    public async Task<bool> StopBlockingAsync()
    {
        _processMonitorService.SetSessionActive(false);
        _isBlockingActive = false;
        try
        {
            await _nativeMessagingHost.StopAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to stop the browser native-messaging host.");
        }
        return true;
    }

    public async Task<bool> IsBlockingActiveAsync()
    {
        return _isBlockingActive;
    }

    public async Task<CoreModels.BlockingStatus> GetStatusAsync()
    {
        return new CoreModels.BlockingStatus
        {
            IsActive = _isBlockingActive,
            BlockedCountToday = _blockedApps.Count + _blockedSites.Count,
            FocusTimeProtected = _focusSessionService.GetTotalFocusTime(),
            StatusMessage = _isBlockingActive ? "Blocking active - Protecting focus" : "Blocking inactive"
        };
    }

    public async Task<List<string>> GetActiveProcessesAsync()
    {
        return Process.GetProcesses()
            .Where(p => !string.IsNullOrEmpty(p.ProcessName))
            .Select(p => p.ProcessName)
            .Distinct()
            .OrderBy(p => p)
            .ToList();
    }

    public async Task<bool> BlockProcessAsync(string processName)
    {
        // Implementation would add process to block list
        _logger.LogInformation("Blocking process: {ProcessName}", processName);
        return true;
    }

    public async Task<bool> UnblockProcessAsync(string processName)
    {
        // Implementation would remove process from block list
        _logger.LogInformation("Unblocking process: {ProcessName}", processName);
        return true;
    }

    public async Task TestBlockingAsync()
    {
        // Test blocking by attempting to start/stop
        _logger.LogInformation("Testing blocking functionality");
        await Task.CompletedTask;
    }
}

public class SyncService : ISyncService
{
    private readonly ILogger<SyncService> _logger;
    private readonly ISyncRepository _repository;
    private readonly IFirebaseSyncClient _firebaseClient;
    private readonly ILanSyncManager _lanSyncManager;
    private bool _isSyncing = false;
    private DateTime? _lastSyncTime;

    public event Action<CoreModels.SyncProgress>? SyncProgressChanged;
    public event Action? SyncCompleted;
    public event Action<string>? SyncFailed;

    public SyncService(ILogger<SyncService> logger, ISyncRepository repository, IFirebaseSyncClient firebaseClient, ILanSyncManager lanSyncManager)
    {
        _logger = logger;
        _repository = repository;
        _firebaseClient = firebaseClient;
        _lanSyncManager = lanSyncManager;
    }

    public async Task<bool> TestFirebaseConnectionAsync(string projectId, string apiKey, string authDomain)
    {
        return await _firebaseClient.TestConnectionAsync(projectId, apiKey, authDomain);
    }

    public async Task SyncNowAsync()
    {
        if (_isSyncing) return;
        _isSyncing = true;

        try
        {
            var totalItems = await _repository.GetPendingSyncCountAsync();
            var completedItems = 0;

            SyncProgressChanged?.Invoke(new CoreModels.SyncProgress { TotalItems = totalItems, CompletedItems = 0, CurrentItem = "Starting sync..." });

            // Sync with Firebase
            await _firebaseClient.SyncAsync(
                progress =>
                {
                    completedItems = progress.CompletedItems;
                    SyncProgressChanged?.Invoke(new CoreModels.SyncProgress
                    {
                        TotalItems = totalItems,
                        CompletedItems = completedItems,
                        CurrentItem = progress.CurrentItem
                    });
                });

            // Sync with LAN
            await _lanSyncManager.SyncAsync(
                progress =>
                {
                    completedItems = progress.CompletedItems;
                    SyncProgressChanged?.Invoke(new CoreModels.SyncProgress
                    {
                        TotalItems = totalItems,
                        CompletedItems = completedItems,
                        CurrentItem = progress.CurrentItem
                    });
                });

            _lastSyncTime = DateTime.UtcNow;
            await _repository.UpdateLastSyncTimeAsync(_lastSyncTime.Value);

            SyncProgressChanged?.Invoke(new CoreModels.SyncProgress { TotalItems = totalItems, CompletedItems = totalItems, CurrentItem = "Complete" });
            SyncCompleted?.Invoke();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Sync failed");
            SyncFailed?.Invoke(ex.Message);
        }
        finally
        {
            _isSyncing = false;
        }
    }

    public async Task<bool> IsSyncingAsync()
    {
        return _isSyncing;
    }

    public async Task<CoreModels.SyncStatus> GetSyncStatusAsync()
    {
        var pendingItems = await _repository.GetPendingSyncCountAsync();
        return new CoreModels.SyncStatus
        {
            IsSyncing = _isSyncing,
            LastSyncTime = _lastSyncTime,
            PendingItems = pendingItems,
            StatusMessage = _isSyncing ? "Syncing..." : (_lastSyncTime.HasValue ? $"Last sync: {_lastSyncTime.Value:g}" : "Never synced")
        };
    }

    public async Task<List<CoreModels.SyncConflict>> GetConflictsAsync()
    {
        return await _repository.GetConflictsAsync();
    }

    public async Task ResolveConflictAsync(Guid conflictId, CoreModels.ConflictResolution resolution)
    {
        await _repository.ResolveConflictAsync(conflictId, resolution);
    }

    public async Task<List<CoreModels.LanDevice>> DiscoverLanDevicesAsync()
    {
        return await _lanSyncManager.DiscoverDevicesAsync();
    }

    public async Task<bool> StartLanSyncAsync(int port)
    {
        return await _lanSyncManager.StartAsync(port);
    }

    public async Task StopLanSyncAsync()
    {
        await _lanSyncManager.StopAsync();
    }

    public async Task<bool> IsLanSyncActiveAsync()
    {
        return await _lanSyncManager.IsActiveAsync();
    }

    public async Task<List<CoreModels.SyncDevice>> GetSyncDevicesAsync()
    {
        var devices = await _lanSyncManager.DiscoverDevicesAsync();
        return devices.Select(d => new CoreModels.SyncDevice
        {
            DeviceId = d.Id,
            DeviceName = d.Name,
            Status = d.IsConnected ? "Connected" : "Disconnected",
            LastSync = d.LastSeen,
            PendingChanges = 0,
            IsCurrentDevice = false
        }).ToList();
    }
}

public class BackupService : IBackupService
{
    private readonly ILogger<BackupService> _logger;
    private readonly IBackupRepository _repository;
    private readonly string _backupFolder;
    private Timer? _autoBackupTimer;
    private int _autoBackupIntervalHours = 24;
    private int _maxBackups = 10;

    public event Action<CoreModels.BackupProgress>? BackupProgressChanged;
    public event Action<CoreModels.BackupInfo>? BackupCompleted;
    public event Action<string>? BackupFailed;

    public BackupService(ILogger<BackupService> logger, IBackupRepository repository)
    {
        _logger = logger;
        _repository = repository;
        _backupFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusFlow", "Backups");
        Directory.CreateDirectory(_backupFolder);
    }

    public async Task<CoreModels.BackupInfo> CreateBackupAsync(string description = "")
    {
        var backupId = Guid.NewGuid();
        var fileName = $"focusflow_backup_{DateTime.UtcNow:yyyyMMdd_HHmmss}.db";
        var filePath = Path.Combine(_backupFolder, fileName);

        var progress = new CoreModels.BackupProgress { TotalItems = 1, CompletedItems = 0, CurrentItem = "Creating backup..." };
        BackupProgressChanged?.Invoke(progress);

        try
        {
            var dbPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusFlow", "focusflow.db");
            if (File.Exists(dbPath))
            {
                File.Copy(dbPath, filePath, true);
            }

            progress.CompletedItems = 1;
            progress.CurrentItem = "Finalizing...";
            BackupProgressChanged?.Invoke(progress);

            var fileInfo = new FileInfo(filePath);
            var backupInfo = new CoreModels.BackupInfo
            {
                Id = backupId,
                FileName = fileName,
                CreatedAt = DateTime.UtcNow,
                SizeBytes = fileInfo.Length,
                Type = CoreModels.BackupType.Full.ToString(),
                Description = description,
                FilePath = filePath,
                IsValid = true
            };

            await _repository.SaveBackupInfoAsync(backupInfo);
            BackupCompleted?.Invoke(backupInfo);

            return backupInfo;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Backup failed");
            BackupFailed?.Invoke(ex.Message);
            throw;
        }
    }

    public async Task<List<CoreModels.BackupInfo>> GetBackupsAsync()
    {
        return await _repository.GetBackupsAsync();
    }

    public async Task<CoreModels.BackupInfo?> GetBackupAsync(Guid id)
    {
        return await _repository.GetBackupAsync(id);
    }

    public async Task RestoreBackupAsync(Guid id)
    {
        var backup = await GetBackupAsync(id);
        if (backup == null || !File.Exists(backup.FilePath))
            throw new FileNotFoundException("Backup file not found");

        var progress = new CoreModels.BackupProgress { TotalItems = 1, CompletedItems = 0, CurrentItem = "Restoring backup..." };
        BackupProgressChanged?.Invoke(progress);

        try
        {
            var dbPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusFlow", "focusflow.db");
            File.Copy(backup.FilePath, dbPath, true);

            progress.CompletedItems = 1;
            progress.CurrentItem = "Complete";
            BackupProgressChanged?.Invoke(progress);

            _logger.LogInformation("Backup restored: {BackupId}", id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Restore failed");
            throw;
        }
    }

    public async Task DeleteBackupAsync(Guid id)
    {
        var backup = await GetBackupAsync(id);
        if (backup != null && File.Exists(backup.FilePath))
        {
            File.Delete(backup.FilePath);
        }
        await _repository.DeleteBackupAsync(id);
    }

    public async Task<bool> ValidateBackupAsync(Guid id)
    {
        var backup = await GetBackupAsync(id);
        if (backup == null || !File.Exists(backup.FilePath))
            return false;

        try
        {
            // Basic validation - check if file is a valid SQLite database
            using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={backup.FilePath};Mode=ReadOnly");
            await connection.OpenAsync();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1 FROM sqlite_master LIMIT 1";
            await command.ExecuteScalarAsync();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<string> GetBackupFolderPathAsync()
    {
        return _backupFolder;
    }

    public async Task<long> GetTotalBackupSizeAsync()
    {
        var backups = await GetBackupsAsync();
        return backups.Sum(b => b.SizeBytes);
    }

    public async Task ScheduleAutoBackupAsync(int intervalHours, int maxBackups)
    {
        _autoBackupIntervalHours = intervalHours;
        _maxBackups = maxBackups;

        _autoBackupTimer?.Dispose();
        _autoBackupTimer = new Timer(async _ => await RunAutoBackupAsync(), null,
            TimeSpan.FromHours(intervalHours), TimeSpan.FromHours(intervalHours));

        await _repository.SaveAutoBackupSettingsAsync(intervalHours, maxBackups);
    }

    public async Task CancelAutoBackupAsync()
    {
        _autoBackupTimer?.Dispose();
        _autoBackupTimer = null;
        await _repository.SaveAutoBackupSettingsAsync(0, 0);
    }

    private async Task RunAutoBackupAsync()
    {
        try
        {
            await CreateBackupAsync("Automatic backup");

            // Cleanup old backups
            var backups = await GetBackupsAsync();
            var toDelete = backups.OrderByDescending(b => b.CreatedAt).Skip(_maxBackups).ToList();
            foreach (var backup in toDelete)
            {
                await DeleteBackupAsync(backup.Id);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Auto backup failed");
            BackupFailed?.Invoke(ex.Message);
        }
    }

    public async Task ExportBackupAsync(Guid id, string filePath)
    {
        var backup = await GetBackupAsync(id);
        if (backup == null || !File.Exists(backup.FilePath))
            throw new FileNotFoundException("Backup file not found");

        var progress = new CoreModels.BackupProgress { TotalItems = 1, CompletedItems = 0, CurrentItem = "Exporting backup..." };
        BackupProgressChanged?.Invoke(progress);

        try
        {
            File.Copy(backup.FilePath, filePath, true);
            progress.CompletedItems = 1;
            progress.CurrentItem = "Complete";
            BackupProgressChanged?.Invoke(progress);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Export backup failed");
            throw;
        }
    }

    public async Task<CoreModels.BackupResult> ImportBackupAsync(string filePath, IProgress<CoreModels.BackupProgress>? progress = null)
    {
        if (!File.Exists(filePath))
            return new CoreModels.BackupResult { Success = false, ErrorMessage = "File not found" };

        var prog = new CoreModels.BackupProgress { TotalItems = 1, CompletedItems = 0, CurrentItem = "Importing backup..." };
        progress?.Report(prog);
        BackupProgressChanged?.Invoke(prog);

        try
        {
            var fileName = $"focusflow_backup_{DateTime.UtcNow:yyyyMMdd_HHmmss}.db";
            var destPath = Path.Combine(_backupFolder, fileName);
            File.Copy(filePath, destPath, true);

            var fileInfo = new FileInfo(destPath);
            var backupInfo = new CoreModels.BackupInfo
            {
                Id = Guid.NewGuid(),
                FileName = fileName,
                CreatedAt = DateTime.UtcNow,
                SizeBytes = fileInfo.Length,
                Type = CoreModels.BackupType.Full.ToString(),
                Description = $"Imported from {Path.GetFileName(filePath)}",
                FilePath = destPath,
                IsValid = true
            };

            await _repository.SaveBackupInfoAsync(backupInfo);
            prog.CompletedItems = 1;
            prog.CurrentItem = "Complete";
            progress?.Report(prog);
            BackupProgressChanged?.Invoke(prog);

            return new CoreModels.BackupResult { Success = true, BackupName = backupInfo.FileName };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Import backup failed");
            return new CoreModels.BackupResult { Success = false, ErrorMessage = ex.Message };
        }
    }

    public async Task<CoreModels.BackupVerificationResult> VerifyBackupAsync(Guid id, IProgress<CoreModels.BackupProgress>? progress = null)
    {
        var backup = await GetBackupAsync(id);
        if (backup == null || !File.Exists(backup.FilePath))
            return new CoreModels.BackupVerificationResult { IsValid = false, ErrorMessage = "Backup file not found" };

        var prog = new CoreModels.BackupProgress { TotalItems = 1, CompletedItems = 0, CurrentItem = "Verifying backup..." };
        progress?.Report(prog);
        BackupProgressChanged?.Invoke(prog);

        try
        {
            using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={backup.FilePath};Mode=ReadOnly");
            await connection.OpenAsync();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1 FROM sqlite_master LIMIT 1";
            await command.ExecuteScalarAsync();

            prog.CompletedItems = 1;
            prog.CurrentItem = "Valid";
            progress?.Report(prog);
            BackupProgressChanged?.Invoke(prog);

            return new CoreModels.BackupVerificationResult { IsValid = true };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Backup verification failed");
            prog.CompletedItems = 1;
            prog.CurrentItem = "Invalid";
            progress?.Report(prog);
            BackupProgressChanged?.Invoke(prog);
            return new CoreModels.BackupVerificationResult { IsValid = false, ErrorMessage = ex.Message };
        }
    }

    public async Task<List<CoreModels.BackupLogEntry>> GetBackupLogsAsync()
    {
        var backups = await GetBackupsAsync();
        return backups.Select(b => new CoreModels.BackupLogEntry
        {
            Timestamp = b.CreatedAt,
            Level = "Info",
            Message = $"Backup created: {b.FileName} ({b.SizeBytes} bytes)"
        }).ToList();
    }

    public async Task CancelCurrentOperationAsync()
    {
        // Currently no long-running operation to cancel
        await Task.CompletedTask;
    }

    public string GetBackupFolder()
    {
        return _backupFolder;
    }

    public async Task<CoreModels.BackupResult> ExportAllDataAsync(string filePath)
    {
        try
        {
            var dbPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusFlow", "focusflow.db");
            if (!File.Exists(dbPath))
                return new CoreModels.BackupResult { Success = false, ErrorMessage = "Database not found" };

            File.Copy(dbPath, filePath, true);
            return new CoreModels.BackupResult { Success = true, BackupName = Path.GetFileName(filePath) };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Export all data failed");
            return new CoreModels.BackupResult { Success = false, ErrorMessage = ex.Message };
        }
    }

    public async Task<CoreModels.BackupResult> ImportAllDataAsync(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
                return new CoreModels.BackupResult { Success = false, ErrorMessage = "File not found" };

            var dbPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusFlow", "focusflow.db");
            File.Copy(filePath, dbPath, true);
            return new CoreModels.BackupResult { Success = true, BackupName = Path.GetFileName(filePath) };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Import all data failed");
            return new CoreModels.BackupResult { Success = false, ErrorMessage = ex.Message };
        }
    }
}

public class StudyCalendarEngine : IStudyCalendarEngine
{
    private readonly ILogger<StudyCalendarEngine> _logger;
    private readonly IRecurringScheduleRepository _scheduleRepository;
    private readonly IHolidayRepository _holidayRepository;

    public StudyCalendarEngine(ILogger<StudyCalendarEngine> logger, IRecurringScheduleRepository scheduleRepository, IHolidayRepository holidayRepository)
    {
        _logger = logger;
        _scheduleRepository = scheduleRepository;
        _holidayRepository = holidayRepository;
    }

    public async Task<List<CoreModels.RecurringSchedule>> GetRecurringSchedulesAsync()
    {
        return await _scheduleRepository.GetAllAsync();
    }

    public async Task<List<CoreModels.Holiday>> GetIndianHolidaysAsync(int year)
    {
        return await _holidayRepository.GetByYearAsync(year);
    }

    public async Task<CoreModels.RecurringSchedule> CreateRecurringScheduleAsync(CoreModels.RecurringSchedule schedule)
    {
        return await _scheduleRepository.CreateAsync(schedule);
    }

    public async Task<CoreModels.Holiday> CreateIndianHolidayAsync(CoreModels.Holiday holiday)
    {
        return await _holidayRepository.CreateAsync(holiday);
    }

    public async Task UpdateRecurringScheduleAsync(CoreModels.RecurringSchedule schedule)
    {
        await _scheduleRepository.UpdateAsync(schedule);
    }

    public async Task UpdateIndianHolidayAsync(CoreModels.Holiday holiday)
    {
        await _holidayRepository.UpdateAsync(holiday);
    }

    public async Task DeleteRecurringScheduleAsync(Guid id)
    {
        await _scheduleRepository.DeleteAsync(id);
    }

    public async Task DeleteIndianHolidayAsync(Guid id)
    {
        await _holidayRepository.DeleteAsync(id);
    }
}

public class StudyStatsService : IStudyStatsService
{
    private readonly ILogger<StudyStatsService> _logger;
    private readonly IFocusSessionRepository _sessionRepository;
    private readonly ISubjectRepository _subjectRepository;
    private readonly ITaskRepository _taskRepository;

    public StudyStatsService(ILogger<StudyStatsService> logger, IFocusSessionRepository sessionRepository, ISubjectRepository subjectRepository, ITaskRepository taskRepository)
    {
        _logger = logger;
        _sessionRepository = sessionRepository;
        _subjectRepository = subjectRepository;
        _taskRepository = taskRepository;
    }

    // Helper to convert Entity to ViewModel
    private CoreModels.FocusSession ToModel(Entities.FocusSessionEntity entity)
    {
        return new CoreModels.FocusSession
        {
            Id = Guid.Parse(entity.Id),
            Title = entity.Title,
            Notes = entity.Notes,
            SubjectId = entity.SubjectId,
            Mode = (CoreModels.SessionMode)entity.SessionMode,
            StartedAt = DateTimeOffset.FromUnixTimeMilliseconds(entity.StartedAt).DateTime,
            EndedAt = entity.EndedAt.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(entity.EndedAt.Value).DateTime : null,
            TotalFocusMinutes = entity.TotalFocusMinutes,
            TotalBreakMinutes = entity.TotalBreakMinutes,
            CompletedPomodoros = entity.CompletedPomodoros,
            InterruptionCount = entity.InterruptionCount,
            Mood = entity.Mood,
            Status = (CoreModels.SessionStatus)entity.Status,
            IsOpenEnded = entity.IsOpenEnded,
            PlannedDurationMinutes = entity.PlannedDurationMinutes,
            BreakMsCompleted = entity.BreakMsCompleted,
            BreakStartedAt = entity.BreakStartedAt,
            BreakEndsAt = entity.BreakEndsAt,
            BreakConfigJson = entity.BreakConfigJson,
            Tasks = entity.SessionTasks?.Select(t => new CoreModels.FocusSessionTask
            {
                Id = t.Id,
                Title = string.Empty,
                IsCompleted = t.Completed,
                CompletedAt = t.CompletedAt,
                ChapterId = t.ChapterId
            }).ToList() ?? new(),
            Phases = entity.SessionChapters?.Select(c => new CoreModels.FocusSessionPhase
            {
                PhaseNumber = 0,
                Type = CoreModels.SessionPhaseType.Focus,
                StartedAt = DateTimeOffset.FromUnixTimeMilliseconds(entity.StartedAt).DateTime,
                EndedAt = entity.EndedAt.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(entity.EndedAt.Value).DateTime : DateTime.Now,
                PlannedMinutes = entity.PlannedDurationMinutes ?? 25,
                IsCompleted = entity.Status == Entities.SessionStatus.Completed,
                Interruptions = 0
            }).ToList() ?? new()
        };
    }

    private async Task<List<CoreModels.FocusSession>> GetSessionsAsModelsAsync(DateTime startDate, DateTime endDate)
    {
        var entities = await _sessionRepository.GetSessionsAsync(startDate, endDate);
        return entities.Select(ToModel).ToList();
    }

    private async Task<List<CoreModels.FocusSession>> GetSessionsBySubjectAsModelsAsync(long subjectId, DateTime startDate, DateTime endDate)
    {
        var entities = await _sessionRepository.GetSessionsBySubjectAsync(subjectId, startDate, endDate);
        return entities.Select(ToModel).ToList();
    }

    private async Task<List<CoreModels.FocusSession>> GetAllSessionsAsModelsAsync()
    {
        var entities = await _sessionRepository.GetAllAsync();
        return entities.Select(ToModel).ToList();
    }

    public async Task<CoreModels.StudyStatistics> GetStatisticsAsync(DateTime startDate, DateTime endDate)
    {
        var sessions = await GetSessionsAsModelsAsync(startDate, endDate);
        var tasks = await _taskRepository.GetAllAsync();

        var stats = new CoreModels.StudyStatistics
        {
            TotalFocusMinutes = sessions.Sum(s => s.TotalFocusMinutes),
            TotalBreakMinutes = sessions.Sum(s => s.TotalBreakMinutes),
            SessionsCompleted = sessions.Count(s => s.Status == CoreModels.SessionStatus.Completed),
            SessionsCancelled = sessions.Count(s => s.Status == CoreModels.SessionStatus.Cancelled),
            TasksCompleted = tasks.Count(t => t.Status == CoreModels.TaskStatus.Completed),
            TotalPomodoros = sessions.Sum(s => s.CompletedPomodoros),
            AverageEfficiency = sessions.Any() ? sessions.Average(s => s.ActualDuration > TimeSpan.Zero ? (double)s.TotalFocusMinutes / s.ActualDuration.Value.TotalMinutes * 100 : 0) : 0,
            AverageSessionLength = sessions.Any() ? sessions.Average(s => s.ActualDuration?.TotalMinutes ?? 0) : 0,
            CurrentStreak = await GetCurrentStreakAsync(),
            LongestStreak = await GetLongestStreakAsync(),
            LastActiveDate = sessions.Any() ? sessions.Max(s => s.StartedAt) : DateTime.MinValue,
            DailyFocusMinutes = await GetDailyFocusMinutesAsync(startDate, endDate)
        };

        // Calculate change percentages (compare with previous period)
        var prevStart = startDate - (endDate - startDate);
        var prevEnd = startDate;
        var prevSessions = await GetSessionsAsModelsAsync(prevStart, prevEnd);
        var prevTasks = await _taskRepository.GetAllAsync(); // Would filter by date in real impl

        if (prevSessions.Any())
        {
            var prevFocus = prevSessions.Sum(s => s.TotalFocusMinutes);
            if (prevFocus > 0) stats.FocusTimeChangePercent = ((double)stats.TotalFocusMinutes - prevFocus) / prevFocus * 100;

            var prevSessionsCount = prevSessions.Count(s => s.Status == CoreModels.SessionStatus.Completed);
            if (prevSessionsCount > 0) stats.SessionsChangePercent = ((double)stats.SessionsCompleted - prevSessionsCount) / prevSessionsCount * 100;
        }

        return stats;
    }

    public async Task<CoreModels.SubjectStatistics> GetSubjectStatisticsAsync(Guid subjectId, DateTime startDate, DateTime endDate)
    {
        var subjectIdLong = subjectId != Guid.Empty ? long.Parse(subjectId.ToString().Replace("-", "").Substring(0, 16), System.Globalization.NumberStyles.HexNumber) : 0L;
        var sessions = await GetSessionsBySubjectAsModelsAsync(subjectIdLong, startDate, endDate);
        var subject = await _subjectRepository.GetByIdAsync(subjectIdLong);

        return new CoreModels.SubjectStatistics
        {
            SubjectId = subjectId,
            SubjectName = subject?.Name ?? "Unknown",
            Sessions = sessions.Count,
            TotalFocusMinutes = sessions.Sum(s => s.TotalFocusMinutes),
            TotalBreakMinutes = sessions.Sum(s => s.TotalBreakMinutes),
            AverageSessionLength = sessions.Any() ? sessions.Average(s => s.ActualDuration?.TotalMinutes ?? 0) : 0,
            ProgressPercent = 0 // Would calculate from chapters/tasks
        };
    }

    public async Task<List<CoreModels.SubjectStatistics>> GetAllSubjectStatisticsAsync(DateTime startDate, DateTime endDate)
    {
        var subjects = await _subjectRepository.GetAllAsync();
        var result = new List<CoreModels.SubjectStatistics>();

        foreach (var subject in subjects)
        {
            var subjectGuid = new Guid(subject.Id.ToString().PadLeft(32, '0').Insert(8, "-").Insert(13, "-").Insert(18, "-").Insert(23, "-"));
            var stats = await GetSubjectStatisticsAsync(subjectGuid, startDate, endDate);
            result.Add(new CoreModels.SubjectStatistics
            {
                SubjectId = subjectGuid,
                SubjectName = subject.Name,
                Sessions = stats.Sessions,
                TotalFocusMinutes = stats.TotalFocusMinutes,
                TotalBreakMinutes = stats.TotalBreakMinutes,
                AverageSessionLength = stats.AverageSessionLength,
                ProgressPercent = 0 // Would calculate from chapters/tasks
            });
        }

        return result;
    }

    public async Task<CoreModels.DailyStatistics> GetDailyStatisticsAsync(DateTime date)
    {
        var start = date.Date;
        var end = start.AddDays(1);
        var sessions = await GetSessionsAsModelsAsync(start, end);
        var tasks = await _taskRepository.GetAllAsync(); // Filter by date

        return new CoreModels.DailyStatistics
        {
            Date = date,
            TotalFocusMinutes = sessions.Sum(s => s.TotalFocusMinutes),
            TotalBreakMinutes = sessions.Sum(s => s.TotalBreakMinutes),
            SessionsCompleted = sessions.Count(s => s.Status == CoreModels.SessionStatus.Completed),
            TasksCompleted = tasks.Count(t => t.Status == CoreModels.TaskStatus.Completed && DateTimeOffset.FromUnixTimeMilliseconds(t.CreatedAt).Date == date),
            AverageEfficiency = sessions.Any() ? sessions.Average(s => s.ActualDuration > TimeSpan.Zero ? (double)s.TotalFocusMinutes / s.ActualDuration.Value.TotalMinutes * 100 : 0) : 0
        };
    }

    public async Task<List<CoreModels.DailyStatistics>> GetDailyStatisticsAsync(DateTime startDate, DateTime endDate)
    {
        var result = new List<CoreModels.DailyStatistics>();
        for (var date = startDate.Date; date <= endDate.Date; date = date.AddDays(1))
        {
            result.Add(await GetDailyStatisticsAsync(date));
        }
        return result;
    }

    public async Task<CoreModels.WeeklyStatistics> GetWeeklyStatisticsAsync(DateTime weekStart)
    {
        var weekEnd = weekStart.AddDays(7);
        var sessions = await GetSessionsAsModelsAsync(weekStart, weekEnd);
        var tasks = await _taskRepository.GetAllAsync(); // Filter by date

        return new CoreModels.WeeklyStatistics
        {
            WeekStart = weekStart,
            TotalFocusMinutes = sessions.Sum(s => s.TotalFocusMinutes),
            SessionsCompleted = sessions.Count(s => s.Status == CoreModels.SessionStatus.Completed),
            TasksCompleted = tasks.Count(t => t.Status == CoreModels.TaskStatus.Completed),
            AverageEfficiency = sessions.Any() ? sessions.Average(s => s.ActualDuration > TimeSpan.Zero ? (double)s.TotalFocusMinutes / s.ActualDuration.Value.TotalMinutes * 100 : 0) : 0,
            ActiveDays = sessions.Select(s => s.StartedAt.Date).Distinct().Count()
        };
    }

    public async Task<CoreModels.MonthlyStatistics> GetMonthlyStatisticsAsync(int year, int month)
    {
        var start = new DateTime(year, month, 1);
        var end = start.AddMonths(1);
        var sessions = await GetSessionsAsModelsAsync(start, end);
        var tasks = await _taskRepository.GetAllAsync(); // Filter by date

        return new CoreModels.MonthlyStatistics
        {
            Year = year,
            Month = month,
            TotalFocusMinutes = sessions.Sum(s => s.TotalFocusMinutes),
            SessionsCompleted = sessions.Count(s => s.Status == CoreModels.SessionStatus.Completed),
            TasksCompleted = tasks.Count(t => t.Status == CoreModels.TaskStatus.Completed),
            AverageEfficiency = sessions.Any() ? sessions.Average(s => s.ActualDuration > TimeSpan.Zero ? (double)s.TotalFocusMinutes / s.ActualDuration.Value.TotalMinutes * 100 : 0) : 0,
            ActiveDays = sessions.Select(s => s.StartedAt.Date).Distinct().Count()
        };
    }

    public async Task<int> GetCurrentStreakAsync()
    {
        var allSessions = await GetAllSessionsAsModelsAsync();
        var completedDates = allSessions
            .Where(s => s.Status == CoreModels.SessionStatus.Completed)
            .Select(s => s.StartedAt.Date)
            .Distinct()
            .OrderByDescending(d => d)
            .ToList();

        if (!completedDates.Any()) return 0;

        var streak = 0;
        var expectedDate = DateTime.Today;

        foreach (var date in completedDates)
        {
            if (date == expectedDate || date == expectedDate.AddDays(-1))
            {
                streak++;
                expectedDate = date.AddDays(-1);
            }
            else if (date < expectedDate.AddDays(-1))
            {
                break;
            }
        }

        return streak;
    }

    public async Task<int> GetLongestStreakAsync()
    {
        var allSessions = await GetAllSessionsAsModelsAsync();
        var completedDates = allSessions
            .Where(s => s.Status == CoreModels.SessionStatus.Completed)
            .Select(s => s.StartedAt.Date)
            .Distinct()
            .OrderBy(d => d)
            .ToList();

        if (!completedDates.Any()) return 0;

        var longest = 1;
        var current = 1;

        for (int i = 1; i < completedDates.Count; i++)
        {
            if (completedDates[i] == completedDates[i - 1].AddDays(1))
            {
                current++;
                longest = Math.Max(longest, current);
            }
            else
            {
                current = 1;
            }
        }

        return longest;
    }

    public async Task<CoreModels.AverageSessionStats> GetAverageSessionStatsAsync(Guid? subjectId)
    {
        var subjectIdLong = subjectId.HasValue ? long.Parse(subjectId.Value.ToString().Replace("-", "").Substring(0, 16), System.Globalization.NumberStyles.HexNumber) : (long?)null;
        var sessions = subjectIdLong.HasValue
            ? await GetSessionsBySubjectAsModelsAsync(subjectIdLong.Value, DateTime.MinValue, DateTime.MaxValue)
            : await GetAllSessionsAsModelsAsync();

        var completed = sessions.Where(s => s.Status == CoreModels.SessionStatus.Completed).ToList();

        if (!completed.Any())
            return new CoreModels.AverageSessionStats();

        return new CoreModels.AverageSessionStats
        {
            AverageFocusMinutes = (int)completed.Average(s => s.TotalFocusMinutes),
            AverageTotalMinutes = (int)completed.Average(s => s.ActualDuration?.TotalMinutes ?? 0),
            AverageEfficiency = (int)completed.Average(s => s.ActualDuration > TimeSpan.Zero ? (double)s.TotalFocusMinutes / s.ActualDuration.Value.TotalMinutes * 100 : 0)
        };
    }

    public async Task<List<CoreModels.FocusSession>> GetTopSessionsAsync(int count, Guid? subjectId = null)
    {
        var subjectIdLong = subjectId.HasValue ? long.Parse(subjectId.Value.ToString().Replace("-", "").Substring(0, 16), System.Globalization.NumberStyles.HexNumber) : (long?)null;
        var sessions = subjectIdLong.HasValue
            ? await GetSessionsBySubjectAsModelsAsync(subjectIdLong.Value, DateTime.MinValue, DateTime.MaxValue)
            : await GetAllSessionsAsModelsAsync();

        return sessions
            .Where(s => s.Status == CoreModels.SessionStatus.Completed)
            .OrderByDescending(s => s.TotalFocusMinutes)
            .Take(count)
            .ToList();
    }

    public async Task<CoreModels.TimeDistributionStats> GetTimeDistributionAsync(DateTime startDate, DateTime endDate)
    {
        var sessions = await GetSessionsAsModelsAsync(startDate, endDate);
        var subjects = await _subjectRepository.GetAllAsync();

        var stats = new CoreModels.TimeDistributionStats
        {
            TotalFocusMinutes = sessions.Sum(s => s.TotalFocusMinutes),
            TotalBreakMinutes = sessions.Sum(s => s.TotalBreakMinutes),
            BySubject = new Dictionary<string, int>(),
            BySessionMode = new Dictionary<string, int>(),
            ByHourOfDay = new Dictionary<int, int>()
        };

        foreach (var session in sessions.Where(s => s.Status == CoreModels.SessionStatus.Completed))
        {
            var subject = subjects.FirstOrDefault(s => s.Id == session.SubjectId);
            var subjectName = subject?.Name ?? "Unknown";
            stats.BySubject[subjectName] = stats.BySubject.GetValueOrDefault(subjectName) + session.TotalFocusMinutes;

            var mode = session.SessionMode.ToString();
            stats.BySessionMode[mode] = stats.BySessionMode.GetValueOrDefault(mode) + session.TotalFocusMinutes;

            var hour = session.StartedAt.Hour;
            stats.ByHourOfDay[hour] = stats.ByHourOfDay.GetValueOrDefault(hour) + session.TotalFocusMinutes;
        }

        return stats;
    }

    public async Task<Dictionary<DateTime, int>> GetDailyFocusMinutesAsync(DateTime startDate, DateTime endDate)
    {
        var sessions = await GetSessionsAsModelsAsync(startDate, endDate);

        return sessions
            .Where(s => s.Status == CoreModels.SessionStatus.Completed)
            .GroupBy(s => s.StartedAt.Date)
            .ToDictionary(g => g.Key, g => g.Sum(s => s.TotalFocusMinutes));
    }
}

public class RecurringScheduleRepository : IRecurringScheduleRepository
{
    private readonly ILogger<RecurringScheduleRepository> _logger;
    private readonly List<CoreModels.RecurringSchedule> _schedules = new();

    public RecurringScheduleRepository(ILogger<RecurringScheduleRepository> logger)
    {
        _logger = logger;
    }

    public async Task<List<CoreModels.RecurringSchedule>> GetAllAsync()
    {
        await Task.CompletedTask;
        return _schedules.ToList();
    }

    public async Task<CoreModels.RecurringSchedule?> GetByIdAsync(Guid id)
    {
        await Task.CompletedTask;
        return _schedules.FirstOrDefault(s => s.Id == id);
    }

    public async Task<CoreModels.RecurringSchedule> CreateAsync(CoreModels.RecurringSchedule schedule)
    {
        if (schedule.Id == Guid.Empty) schedule.Id = Guid.NewGuid();
        schedule.CreatedAt = DateTime.UtcNow;
        schedule.UpdatedAt = DateTime.UtcNow;
        _schedules.Add(schedule);
        await Task.CompletedTask;
        return schedule;
    }

    public async Task<CoreModels.RecurringSchedule> UpdateAsync(CoreModels.RecurringSchedule schedule)
    {
        var existing = _schedules.FirstOrDefault(s => s.Id == schedule.Id);
        if (existing != null)
        {
            schedule.UpdatedAt = DateTime.UtcNow;
            _schedules.Remove(existing);
            _schedules.Add(schedule);
        }
        await Task.CompletedTask;
        return schedule;
    }

    public async Task DeleteAsync(Guid id)
    {
        var existing = _schedules.FirstOrDefault(s => s.Id == id);
        if (existing != null)
        {
            _schedules.Remove(existing);
        }
        await Task.CompletedTask;
    }
}

public class HolidayRepository : IHolidayRepository
{
    private readonly ILogger<HolidayRepository> _logger;
    private readonly List<CoreModels.Holiday> _holidays = new();

    public HolidayRepository(ILogger<HolidayRepository> logger)
    {
        _logger = logger;
    }

    public async Task<List<CoreModels.Holiday>> GetAllAsync()
    {
        await Task.CompletedTask;
        return _holidays.ToList();
    }

    public async Task<CoreModels.Holiday?> GetByIdAsync(Guid id)
    {
        await Task.CompletedTask;
        return _holidays.FirstOrDefault(h => h.Id == id);
    }

    public async Task<List<CoreModels.Holiday>> GetByYearAsync(int year)
    {
        await Task.CompletedTask;
        return _holidays.Where(h => h.Date.Year == year).ToList();
    }

    public async Task<CoreModels.Holiday> CreateAsync(CoreModels.Holiday holiday)
    {
        if (holiday.Id == Guid.Empty) holiday.Id = Guid.NewGuid();
        holiday.CreatedAt = DateTime.UtcNow;
        holiday.UpdatedAt = DateTime.UtcNow;
        _holidays.Add(holiday);
        await Task.CompletedTask;
        return holiday;
    }

    public async Task<CoreModels.Holiday> UpdateAsync(CoreModels.Holiday holiday)
    {
        var existing = _holidays.FirstOrDefault(h => h.Id == holiday.Id);
        if (existing != null)
        {
            holiday.UpdatedAt = DateTime.UtcNow;
            _holidays.Remove(existing);
            _holidays.Add(holiday);
        }
        await Task.CompletedTask;
        return holiday;
    }

    public async Task DeleteAsync(Guid id)
    {
        var existing = _holidays.FirstOrDefault(h => h.Id == id);
        if (existing != null)
        {
            _holidays.Remove(existing);
        }
        await Task.CompletedTask;
    }
}

public class NativeMessagingHost : INativeMessagingHost
{
    private readonly ILogger<NativeMessagingHost> _logger;

    public NativeMessagingHost(ILogger<NativeMessagingHost> logger)
    {
        _logger = logger;
    }

    // The Windows browser-extension project does not yet contain a native host executable
    // or a functioning stdio protocol. Never report a simulated connection as successful.
    public bool IsExtensionEnabled => false;

    public Task<bool> EnableExtensionAsync()
    {
        _logger.LogWarning("Browser extension cannot be enabled: the native messaging host is not implemented.");
        return Task.FromResult(false);
    }

    public Task<bool> DisableExtensionAsync() => Task.FromResult(true);

    public Task<bool> TestConnectionAsync()
    {
        _logger.LogWarning("Browser extension connection test failed: no native messaging host is installed.");
        return Task.FromResult(false);
    }

    public Task<bool> StartAsync()
    {
        _logger.LogWarning("Browser website blocking is unavailable: no native messaging host is installed.");
        return Task.FromResult(false);
    }

    public Task<bool> StopAsync() => Task.FromResult(true);
}