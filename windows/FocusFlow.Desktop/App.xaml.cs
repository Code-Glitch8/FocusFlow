using FocusFlow.Core.AI;
using FocusFlow.Core.Domain.Services;
using FocusFlow.Desktop.Services;
using FocusFlow.Desktop.ViewModels;
using FocusFlow.Desktop.Views;
using FocusFlow.Infrastructure;
using FocusFlow.Infrastructure.Data;
using FocusFlow.WindowsServices.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;

namespace FocusFlow.Desktop;

public partial class App : Application
{
    private IHost? _host;
    private Mutex? _singleInstanceMutex;
    private bool _ownsSingleInstanceMutex;
    private readonly string _diagnosticLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FocusFlow", "Logs", "startup.log");

    public App()
    {
        // AppDomain handler is installed before generated App.xaml initialization.
        // This captures XAML/resource initialization failures that occur before OnStartup.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
                RecordStartupFailure(exception);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            RecordStartupFailure(args.Exception);
            args.SetObserved();
        };
        WriteStartupDiagnostic("App object constructed; loading WPF application resources.");
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        try
        {
        AttachGlobalExceptionDiagnostics();
        WriteStartupDiagnostic("Startup sequence started.");

        // Single instance enforcement
        var appName = "FocusFlow_SingleInstance_" + Assembly.GetExecutingAssembly().GetName().Name;
        _singleInstanceMutex = new Mutex(true, appName, out bool createdNew);
        _ownsSingleInstanceMutex = createdNew;
        if (!createdNew)
        {
            MessageBox.Show("FocusFlow is already running.", "FocusFlow", MessageBoxButton.OK, MessageBoxImage.Information);
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            Shutdown();
            return;
        }

        var builder = Host.CreateApplicationBuilder(e.Args);

        // Configuration
        builder.Configuration
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
            .AddJsonFile($"appsettings.{Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production"}.json", optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(e.Args);

        // Database path
        var dbDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FocusFlow");
        Directory.CreateDirectory(dbDirectory);
        var dbPath = Path.Combine(dbDirectory, "focusflow.db");
        builder.Configuration["ConnectionStrings:DefaultConnection"] = $"Data Source={dbPath}";

        // Logging
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole();
        builder.Logging.SetMinimumLevel(LogLevel.Information);

        // Services
        builder.Services.AddInfrastructure(builder.Configuration);

        // Windows Services
        builder.Services.AddSingleton<FocusFlow.WindowsServices.Services.ProcessMonitorService>();
        builder.Services.AddSingleton<FocusFlow.WindowsServices.Services.FloatingTimerService>();
        builder.Services.AddSingleton<FocusFlow.WindowsServices.Services.BreakNotificationService>();
        builder.Services.AddSingleton<FocusFlow.WindowsServices.Services.LanSyncService>();
        builder.Services.AddSingleton<FocusFlow.WindowsServices.Services.BackupService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<FocusFlow.WindowsServices.Services.FloatingTimerService>());
        builder.Services.AddHostedService(sp => sp.GetRequiredService<FocusFlow.WindowsServices.Services.ProcessMonitorService>());
        builder.Services.AddHostedService(sp => sp.GetRequiredService<FocusFlow.WindowsServices.Services.BreakNotificationService>());
        builder.Services.AddHostedService(sp => sp.GetRequiredService<FocusFlow.WindowsServices.Services.BackupService>());

        // UI Services
        builder.Services.AddSingleton<INavigationService, NavigationService>();
        builder.Services.AddSingleton<IDialogService, DialogService>();
        builder.Services.AddSingleton<IThemeService, ThemeService>();
        builder.Services.AddSingleton<ISystemTrayService, SystemTrayService>();
        builder.Services.AddSingleton<IFloatingWindowService, FloatingWindowService>();
        builder.Services.AddSingleton<INotificationService, NotificationService>();
        builder.Services.AddSingleton<IClipboardService, ClipboardService>();
        builder.Services.AddSingleton<IFilePickerService, FilePickerService>();
        builder.Services.AddSingleton<IAppInfoService, AppInfoService>();
        builder.Services.AddSingleton<IKeyboardShortcutService, KeyboardShortcutService>();
        builder.Services.AddSingleton<IVoiceInputService, VoiceInputService>();
        builder.Services.AddSingleton<IUpdateService, UpdateService>();
        builder.Services.AddSingleton<IAnalyticsService, AnalyticsService>();

        // Core Services
        builder.Services.AddSingleton<ISettingsService, SettingsService>();
        builder.Services.AddSingleton<ISubjectService, SubjectService>();
        builder.Services.AddSingleton<ITaskService, TaskService>();
        builder.Services.AddSingleton<IFocusSessionService, FocusSessionService>();
        builder.Services.AddSingleton<IAIProviderService, AIProviderService>();
        builder.Services.AddSingleton<IBlockingService, BlockingService>();
        builder.Services.AddSingleton<ISyncService, SyncService>();
        builder.Services.AddSingleton<IBackupService, FocusFlow.Desktop.Services.BackupService>();
        builder.Services.AddSingleton<IStudyStatsService, StudyStatsService>();

        // ViewModels
        builder.Services.AddTransient<MainWindowViewModel>();
        builder.Services.AddTransient<HomeViewModel>();
        builder.Services.AddTransient<FocusViewModel>();
        builder.Services.AddTransient<TasksViewModel>();
        builder.Services.AddTransient<CalendarViewModel>();
        builder.Services.AddTransient<StatisticsViewModel>();
        builder.Services.AddTransient<SettingsViewModel>();
        builder.Services.AddTransient<SubjectsViewModel>();
        builder.Services.AddTransient<WidgetsViewModel>();
        builder.Services.AddTransient<SessionPrepViewModel>();
        builder.Services.AddTransient<SessionSummaryViewModel>();
        builder.Services.AddTransient<HistoryViewModel>();
        builder.Services.AddTransient<BlockingViewModel>();
        builder.Services.AddTransient<AIAssistantViewModel>();
        builder.Services.AddTransient<BackupRestoreViewModel>();

        _host = builder.Build();

        WriteStartupDiagnostic("Dependency injection container built.");

        // Initialize database
        using (var scope = _host.Services.CreateScope())
        {
            var dbInitializer = scope.ServiceProvider.GetRequiredService<FocusFlow.Infrastructure.IDbInitializer>();
            await dbInitializer.InitializeAsync();

            // Ensure seed data is applied
            var context = scope.ServiceProvider.GetRequiredService<FocusFlowDbContext>();
            await SeedData.EnsureSeedDataAsync(context);
        }
        WriteStartupDiagnostic("Database initialized and seed data checked.");

        // Start background services
        var processMonitor = _host.Services.GetRequiredService<FocusFlow.WindowsServices.Services.ProcessMonitorService>();
        var floatingTimer = _host.Services.GetRequiredService<FocusFlow.WindowsServices.Services.FloatingTimerService>();
        var breakNotification = _host.Services.GetRequiredService<FocusFlow.WindowsServices.Services.BreakNotificationService>();
        var lanSync = _host.Services.GetRequiredService<FocusFlow.WindowsServices.Services.LanSyncService>();
        var backupService = _host.Services.GetRequiredService<FocusFlow.WindowsServices.Services.BackupService>();

        // Subscribe to floating timer updates
        floatingTimer.TimerUpdated += OnFloatingTimerUpdated;
        breakNotification.BreakStateChanged += OnBreakStateChanged;
        backupService.BackupCompleted += OnBackupCompleted;
        backupService.BackupFailed += OnBackupFailed;

        // Start the host
        await _host.StartAsync();
        WriteStartupDiagnostic("Background services started.");

        // Initialize theme
        var themeService = _host.Services.GetRequiredService<IThemeService>();
        await themeService.InitializeAsync();
        WriteStartupDiagnostic("Theme initialized.");

        // Initialize system tray
        var systemTray = _host.Services.GetRequiredService<ISystemTrayService>();
        systemTray.Initialize();
        WriteStartupDiagnostic("System tray initialized.");

        // Show main window
        var mainWindow = new MainWindow
        {
            DataContext = _host.Services.GetRequiredService<MainWindowViewModel>()
        };
        mainWindow.Show();
        WriteStartupDiagnostic("Main window shown successfully.");

        base.OnStartup(e);
        }
        catch (Exception ex)
        {
            var logPath = RecordStartupFailure(ex);
            if (!IsCiSmokeTest())
            {
                MessageBox.Show(
                    $"FocusFlow could not start.\n\n{ex.GetType().Name}: {ex.Message}\n\nA diagnostic log was saved here:\n{logPath}",
                    "FocusFlow startup error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            Shutdown(-1);
        }
    }

    private void AttachGlobalExceptionDiagnostics()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            var logPath = RecordStartupFailure(args.Exception);
            if (!IsCiSmokeTest())
            {
                MessageBox.Show(
                    $"FocusFlow encountered an unexpected error and will close.\n\n{args.Exception.Message}\n\nLog: {logPath}",
                    "FocusFlow error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            args.Handled = true;
            Shutdown(-1);
        };

    }

    private static bool IsCiSmokeTest() =>
        string.Equals(Environment.GetEnvironmentVariable("FOCUSFLOW_CI_SMOKE_TEST"), "1", StringComparison.Ordinal);

    private void WriteStartupDiagnostic(string message)
    {
        try
        {
            var directory = Path.GetDirectoryName(_diagnosticLogPath)!;
            Directory.CreateDirectory(directory);
            File.AppendAllText(_diagnosticLogPath, $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never prevent the application from starting.
        }
    }

    private string RecordStartupFailure(Exception exception)
    {
        var details = $"[{DateTimeOffset.Now:O}] UNHANDLED ERROR{Environment.NewLine}{exception}{Environment.NewLine}{new string('-', 72)}{Environment.NewLine}";
        try
        {
            var directory = Path.GetDirectoryName(_diagnosticLogPath)!;
            Directory.CreateDirectory(directory);
            File.AppendAllText(_diagnosticLogPath, details);
            return _diagnosticLogPath;
        }
        catch
        {
            var fallbackPath = Path.Combine(Path.GetTempPath(), "FocusFlow-startup.log");
            try { File.AppendAllText(fallbackPath, details); } catch { }
            return fallbackPath;
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        // Stop background services
        if (_host != null)
        {
            var floatingTimer = _host.Services.GetService<FocusFlow.WindowsServices.Services.FloatingTimerService>();
            if (floatingTimer != null)
                floatingTimer.TimerUpdated -= OnFloatingTimerUpdated;

            var breakNotification = _host.Services.GetService<FocusFlow.WindowsServices.Services.BreakNotificationService>();
            if (breakNotification != null)
                breakNotification.BreakStateChanged -= OnBreakStateChanged;

            var backupService = _host.Services.GetService<FocusFlow.WindowsServices.Services.BackupService>();
            if (backupService != null)
            {
                backupService.BackupCompleted -= OnBackupCompleted;
                backupService.BackupFailed -= OnBackupFailed;
            }

            await _host.StopAsync(TimeSpan.FromSeconds(5));
            _host.Dispose();
        }

        if (_ownsSingleInstanceMutex)
        {
            try { _singleInstanceMutex?.ReleaseMutex(); }
            catch (ApplicationException) { /* Mutex ownership was already released. */ }
        }
        _singleInstanceMutex?.Dispose();

        base.OnExit(e);
    }

    private void OnFloatingTimerUpdated(FocusFlow.Core.Domain.Models.SessionTimeSnapshot snapshot)
    {
        // Update floating window if visible
        var floatingWindow = _host?.Services.GetService<IFloatingWindowService>();
        floatingWindow?.UpdateTimer(snapshot);
    }

    private void OnBreakStateChanged(string sessionId, bool isBreakStarting)
    {
        // Show break notification
        var notificationService = _host?.Services.GetService<INotificationService>();
        if (isBreakStarting)
        {
            notificationService?.ShowBreakStarted(sessionId);
        }
        else
        {
            notificationService?.ShowBreakEnded(sessionId);
        }
    }

    private void OnBackupCompleted(string filePath)
    {
        var notificationService = _host?.Services.GetService<INotificationService>();
        notificationService?.ShowBackupCompleted(filePath);
    }

    private void OnBackupFailed(string error)
    {
        var notificationService = _host?.Services.GetService<INotificationService>();
        notificationService?.ShowBackupFailed(error);
    }
}