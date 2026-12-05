namespace FocusFlow.Desktop.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;
using FocusFlow.Infrastructure.Repositories;
using Svc = FocusFlow.Desktop.Services;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Windows.Input;

public partial class HomeViewModel : BaseViewModel
{
    private readonly INavigationService _navigationService;
    private readonly Svc.ISessionRepository _sessionRepository;
    private readonly Svc.ITaskRepository _taskRepository;
    private readonly Svc.ISubjectRepository _subjectRepository;
    private readonly Svc.IStatisticsRepository _statisticsRepository;
    private readonly Svc.ISettingsRepository _settingsRepository;
    private readonly ILogger<HomeViewModel> _logger;

    [ObservableProperty]
    private string _greeting = "Good morning!";

    [ObservableProperty]
    private ObservableCollection<WidgetViewModel> _widgets = new();

    [ObservableProperty]
    private ObservableCollection<QuickActionViewModel> _quickActions = new();

    [ObservableProperty]
    private bool _showWelcomeCard = true;

    public HomeViewModel(
        INavigationService navigationService,
        Svc.ISessionRepository sessionRepository,
        Svc.ITaskRepository taskRepository,
        Svc.ISubjectRepository subjectRepository,
        Svc.IStatisticsRepository statisticsRepository,
        Svc.ISettingsRepository settingsRepository,
        ILogger<HomeViewModel> logger) : base(logger)
    {
        _navigationService = navigationService;
        _sessionRepository = sessionRepository;
        _taskRepository = taskRepository;
        _subjectRepository = subjectRepository;
        _statisticsRepository = statisticsRepository;
        _settingsRepository = settingsRepository;
        _logger = logger;

        InitializeQuickActions();
        _ = LoadDashboardDataAsync();
    }

    private void InitializeQuickActions()
    {
        QuickActions.Add(new QuickActionViewModel("Start Focus", "🎯", "Start a new focus session", () => NavigateToFocus()));
        QuickActions.Add(new QuickActionViewModel("Add Task", "➕", "Create a new task", () => NavigateToTasks()));
        QuickActions.Add(new QuickActionViewModel("View Calendar", "📅", "Check your schedule", () => NavigateToCalendar()));
        QuickActions.Add(new QuickActionViewModel("Subjects", "📚", "Manage subjects", () => NavigateToSubjects()));
    }

    private async Task LoadDashboardDataAsync()
    {
        await ExecuteAsync(async () =>
        {
            UpdateGreeting();

            var todayStats = await _statisticsRepository.GetTodayStatisticsAsync();
            var activeSession = await _sessionRepository.GetActiveSessionAsync();
            var pendingTasks = await _taskRepository.GetPendingTasksAsync();
            var subjects = await _subjectRepository.GetAllAsync();

            // Build widgets
            Widgets.Clear();

            // Focus Timer Widget
            Widgets.Add(new FocusTimerWidgetViewModel
            {
                IsActive = activeSession != null,
                TimeRemaining = activeSession != null ? FormatTime(activeSession.RemainingSeconds) : "25:00",
                Status = activeSession?.Status.ToString() ?? "Ready",
                SessionType = activeSession?.SessionMode.ToString() ?? "Pomodoro"
            });

            // Today's Progress Widget
            Widgets.Add(new TodaysProgressWidgetViewModel
            {
                FocusMinutes = todayStats.TotalFocusMinutes,
                TasksCompleted = todayStats.TasksCompleted,
                SessionsCompleted = todayStats.SessionsCompleted,
                BreakMinutes = todayStats.TotalBreakMinutes,
                DailyGoalMinutes = await _settingsRepository.GetAsync<int>("daily_focus_goal") ?? 120
            });

            // Streak Widget
            var streak = await _statisticsRepository.GetCurrentStreakAsync();
            Widgets.Add(new StreakWidgetViewModel
            {
                CurrentStreak = streak.CurrentStreakDays,
                LongestStreak = streak.LongestStreakDays,
                LastActiveDate = streak.LastActiveDate
            });

            // Upcoming Sessions Widget
            var upcomingSessions = await _sessionRepository.GetUpcomingSessionsAsync(5);
            Widgets.Add(new UpcomingSessionsWidgetViewModel
            {
                Sessions = new ObservableCollection<UpcomingSessionItem>(upcomingSessions.Select(s => new UpcomingSessionItem
                {
                    Title = s.Title,
                    StartTime = s.ScheduledStartTime ?? DateTime.Today,
                    Duration = s.PlannedDuration ?? TimeSpan.Zero,
                    SubjectName = s.Subject?.Name ?? "General"
                }))
            });

            // Subject Breakdown Widget
            var startDate = DateTime.Today.AddDays(-30);
            var endDate = DateTime.Today;
            var subjectStats = await _statisticsRepository.GetAllSubjectStatisticsAsync(startDate, endDate);
            Widgets.Add(new SubjectBreakdownWidgetViewModel
            {
                Subjects = new ObservableCollection<SubjectProgressItem>(subjectStats.Take(5).Select(s => new SubjectProgressItem
                {
                    SubjectName = s.SubjectName,
                    Color = s.Color,
                    FocusMinutes = s.TotalFocusMinutes,
                    SessionsCount = s.Sessions,
                    Progress = s.ProgressPercent
                }))
            });

            ShowWelcomeCard = pendingTasks.Count == 0 && activeSession == null;
        }, "Loading dashboard...");
    }

    private void UpdateGreeting()
    {
        var hour = DateTime.Now.Hour;
        Greeting = hour switch
        {
            < 12 => "Good morning! ☀️",
            < 17 => "Good afternoon! 🌤️",
            < 21 => "Good evening! 🌙",
            _ => "Good night! 🌙"
        };
    }

    [RelayCommand]
    private void NavigateToFocus()
    {
        _navigationService.NavigateTo("Focus");
    }

    [RelayCommand]
    private void NavigateToTasks()
    {
        _navigationService.NavigateTo("Tasks");
    }

    [RelayCommand]
    private void NavigateToCalendar()
    {
        _navigationService.NavigateTo("Calendar");
    }

    [RelayCommand]
    private void NavigateToSubjects()
    {
        _navigationService.NavigateTo("Subjects");
    }

    [RelayCommand]
    private async Task RefreshDashboard()
    {
        await LoadDashboardDataAsync();
    }

    private string FormatTime(int seconds)
    {
        var ts = TimeSpan.FromSeconds(seconds);
        return ts.ToString(@"mm\:ss");
    }
}

// Widget ViewModels
public abstract class WidgetViewModel : ObservableObject
{
    public string WidgetType { get; protected set; } = "";
    public int Order { get; set; }
    public bool IsEnabled { get; set; } = true;
    public double Width { get; set; } = 300;
    public double Height { get; set; } = 200;
}

public partial class FocusTimerWidgetViewModel : WidgetViewModel
{
    public FocusTimerWidgetViewModel() => WidgetType = "FocusTimer";

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private string _timeRemaining = "25:00";

    [ObservableProperty]
    private string _status = "Ready";

    [ObservableProperty]
    private string _sessionType = "Pomodoro";
}

public partial class TodaysProgressWidgetViewModel : WidgetViewModel
{
    public TodaysProgressWidgetViewModel() => WidgetType = "TodaysProgress";

    [ObservableProperty]
    private int _focusMinutes;

    [ObservableProperty]
    private int _tasksCompleted;

    [ObservableProperty]
    private int _sessionsCompleted;

    [ObservableProperty]
    private int _breakMinutes;

    [ObservableProperty]
    private int _dailyGoalMinutes = 120;

    public double ProgressPercentage => DailyGoalMinutes > 0 ? Math.Min(100, (double)FocusMinutes / DailyGoalMinutes * 100) : 0;
}

public partial class StreakWidgetViewModel : WidgetViewModel
{
    public StreakWidgetViewModel() => WidgetType = "Streak";

    [ObservableProperty]
    private int _currentStreak;

    [ObservableProperty]
    private int _longestStreak;

    [ObservableProperty]
    private DateTime? _lastActiveDate;

    public string StreakText => CurrentStreak == 1 ? "1 day" : $"{CurrentStreak} days";
}

public partial class UpcomingSessionsWidgetViewModel : WidgetViewModel
{
    public UpcomingSessionsWidgetViewModel() => WidgetType = "UpcomingSessions";

    [ObservableProperty]
    private ObservableCollection<UpcomingSessionItem> _sessions = new();
}

public partial class UpcomingSessionItem : ObservableObject
{
    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private DateTime _startTime;

    [ObservableProperty]
    private TimeSpan _duration;

    [ObservableProperty]
    private string _subjectName = "";

    public string FormattedTime => StartTime.ToString("HH:mm");
    public string FormattedDuration => Duration.ToString(@"hh\:mm");
}

public partial class SubjectBreakdownWidgetViewModel : WidgetViewModel
{
    public SubjectBreakdownWidgetViewModel() => WidgetType = "SubjectBreakdown";

    [ObservableProperty]
    private ObservableCollection<SubjectProgressItem> _subjects = new();
}

public partial class SubjectProgressItem : ObservableObject
{
    [ObservableProperty]
    private string _subjectName = "";

    [ObservableProperty]
    private string _color = "#3F51B5";

    [ObservableProperty]
    private int _focusMinutes;

    [ObservableProperty]
    private int _sessionsCount;

    [ObservableProperty]
    private double _progress;

    public string FormattedTime => FocusMinutes > 0 ? $"{FocusMinutes} min" : "0 min";
}

public partial class QuickActionViewModel : ObservableObject
{
    public QuickActionViewModel(string title, string icon, string description, Action action)
    {
        Title = title;
        Icon = icon;
        Description = description;
        Action = action;
    }

    public string Title { get; }
    public string Icon { get; }
    public string Description { get; }
    public Action Action { get; }

    [RelayCommand]
    private void Execute() => Action?.Invoke();
}

public partial class PomodoroCounterWidgetViewModel : WidgetViewModel
{
    public PomodoroCounterWidgetViewModel() => WidgetType = "PomodoroCounter";

    [ObservableProperty]
    private int _completedPomodoros;

    [ObservableProperty]
    private int _dailyGoal = 8;

    [ObservableProperty]
    private ObservableCollection<PomodoroSegment> _segments = new();

    public double ProgressPercentage => DailyGoal > 0 ? Math.Min(100, (double)CompletedPomodoros / DailyGoal * 100) : 0;
}

public partial class PomodoroSegment : ObservableObject
{
    [ObservableProperty]
    private bool _isCompleted;

    [ObservableProperty]
    private string _color = "#757575";
}

public partial class MoodTrackerWidgetViewModel : WidgetViewModel
{
    public MoodTrackerWidgetViewModel() => WidgetType = "MoodTracker";

    [ObservableProperty]
    private ObservableCollection<MoodEntry> _entries = new();

    [ObservableProperty]
    private string _averageMood = "Neutral";
}

public partial class MoodEntry : ObservableObject
{
    [ObservableProperty]
    private DateTime _date;

    [ObservableProperty]
    private string _mood = "Neutral";

    [ObservableProperty]
    private string _color = "#757575";
}

public partial class GoalsProgressWidgetViewModel : WidgetViewModel
{
    public GoalsProgressWidgetViewModel() => WidgetType = "GoalsProgress";

    [ObservableProperty]
    private ObservableCollection<GoalProgressItem> _goals = new();

    [ObservableProperty]
    private int _dailyGoalMinutes = 120;

    [ObservableProperty]
    private int _weeklyGoalMinutes = 600;
}

public partial class GoalProgressItem : ObservableObject
{
    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private int _currentValue;

    [ObservableProperty]
    private int _targetValue;

    [ObservableProperty]
    private string _period = "Daily";

    public double ProgressPercentage => TargetValue > 0 ? Math.Min(100, (double)CurrentValue / TargetValue * 100) : 0;
}

public partial class QuickActionsWidgetViewModel : WidgetViewModel
{
    public QuickActionsWidgetViewModel() => WidgetType = "QuickActions";

    [ObservableProperty]
    private ObservableCollection<QuickActionItem> _actions = new();
}

public partial class QuickActionItem : ObservableObject
{
    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private string _icon = "";

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private ICommand? _command;
}

public partial class BreakTimerWidgetViewModel : WidgetViewModel
{
    public BreakTimerWidgetViewModel() => WidgetType = "BreakTimer";

    [ObservableProperty]
    private string _timeRemaining = "05:00";

    [ObservableProperty]
    private string _status = "Ready";

    [ObservableProperty]
    private bool _isOnBreak;
}