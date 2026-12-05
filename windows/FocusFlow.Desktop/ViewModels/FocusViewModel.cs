namespace FocusFlow.Desktop.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CoreModels = FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;
using FocusFlow.Core.Domain.Models;
using Svc = FocusFlow.Desktop.Services;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Timers;
using System.Windows;
using SessionMode = FocusFlow.Core.Domain.Models.SessionMode;
using SessionStatus = FocusFlow.Core.Domain.Models.SessionStatus;
using TaskStatus = FocusFlow.Core.Domain.Models.TaskStatus;

public partial class FocusViewModel : BaseViewModel
{
    private readonly INavigationService _navigationService;
    private readonly Svc.ISessionRepository _sessionRepository;
    private readonly Svc.ITaskRepository _taskRepository;
    private readonly Svc.ISubjectRepository _subjectRepository;
    private readonly Svc.IFocusSessionService _focusSessionService;
    private readonly Svc.IEarnedBreakCalculator _breakCalculator;
    private readonly Svc.IFloatingWindowService _floatingWindowService;
    private readonly Svc.INotificationService _notificationService;
    private readonly ILogger<FocusViewModel> _logger;

    private Timer? _timer;
    private CoreModels.FocusSession? _currentSession;

    [ObservableProperty]
    private bool _isSessionActive;

    [ObservableProperty]
    private bool _isPaused;

    [ObservableProperty]
    private bool _isOnBreak;

    [ObservableProperty]
    private string _timerDisplay = "25:00";

    [ObservableProperty]
    private string _sessionStatus = "Ready to focus";

    [ObservableProperty]
    private double _progressPercentage;

    [ObservableProperty]
    private SessionMode _selectedMode = SessionMode.Pomodoro;

    [ObservableProperty]
    private int _selectedDurationMinutes = 25;

    [ObservableProperty]
    private ObservableCollection<FocusTaskViewModel> _sessionTasks = new();

    [ObservableProperty]
    private ObservableCollection<SubjectItemViewModel> _subjects = new();

    [ObservableProperty]
    private SubjectItemViewModel? _selectedSubject;

    [ObservableProperty]
    private string _sessionTitle = "";

    [ObservableProperty]
    private string _sessionNotes = "";

    [ObservableProperty]
    private int _earnedBreakMinutes;

    [ObservableProperty]
    private int _breakTakenMinutes;

    [ObservableProperty]
    private bool _showBreakOptions;

    [ObservableProperty]
    private ObservableCollection<BreakOptionViewModel> _breakOptions = new();

    public FocusViewModel(
        INavigationService navigationService,
        Svc.ISessionRepository sessionRepository,
        Svc.ITaskRepository taskRepository,
        Svc.ISubjectRepository subjectRepository,
        Svc.IFocusSessionService focusSessionService,
        Svc.IEarnedBreakCalculator breakCalculator,
        Svc.IFloatingWindowService floatingWindowService,
        Svc.INotificationService notificationService,
        ILogger<FocusViewModel> logger) : base(logger)
    {
        _navigationService = navigationService;
        _sessionRepository = sessionRepository;
        _taskRepository = taskRepository;
        _subjectRepository = subjectRepository;
        _focusSessionService = focusSessionService;
        _breakCalculator = breakCalculator;
        _floatingWindowService = floatingWindowService;
        _notificationService = notificationService;
        _logger = logger;

        InitializeBreakOptions();
        _ = LoadInitialDataAsync();
    }

    private void InitializeBreakOptions()
    {
        BreakOptions.Add(new BreakOptionViewModel(5, "Short Break", "☕"));
        BreakOptions.Add(new BreakOptionViewModel(10, "Medium Break", "🍵"));
        BreakOptions.Add(new BreakOptionViewModel(15, "Long Break", "🍰"));
        BreakOptions.Add(new BreakOptionViewModel(30, "Extended Break", "🌿"));
    }

    private async Task LoadInitialDataAsync()
    {
        await ExecuteAsync(async () =>
        {
            var subjects = await _subjectRepository.GetAllAsync();
            foreach (var s in subjects)
            {
                Subjects.Add(new SubjectItemViewModel
                {
                    Id = s.Id.ToString(),
                    Name = s.Name,
                    Color = s.Color,
                    Icon = s.Icon
                });
            }

            // Check for active session
            var activeSession = await _sessionRepository.GetActiveSessionAsync();
            if (activeSession != null)
            {
                await RestoreSessionAsync(activeSession);
            }
        }, "Loading focus data...");
    }

    private async Task RestoreSessionAsync(CoreModels.FocusSession session)
    {
        _currentSession = session;
        IsSessionActive = true;
        IsPaused = session.Status == CoreModels.SessionStatus.Paused;
        IsOnBreak = session.Status == CoreModels.SessionStatus.OnBreak;

        SelectedMode = session.SessionMode;
        SelectedDurationMinutes = session.PlannedDurationMinutes ?? 25;
        SessionTitle = session.Title;
        SessionNotes = session.Notes;
        SelectedSubject = Subjects.FirstOrDefault(s => s.Id == session.SubjectId?.ToString());

        UpdateTimerDisplay(IsOnBreak
            ? session.BreakRemainingSeconds
            : session.PlannedDurationMinutes.HasValue
                ? session.RemainingSeconds
                : (int)Math.Floor(session.ActualDuration?.TotalSeconds ?? 0d));
        UpdateProgress(session);

        // Load session tasks
        var tasks = await _taskRepository.GetBySessionIdAsync(session.Id.ToString());
        foreach (var t in tasks)
        {
            SessionTasks.Add(new FocusTaskViewModel
            {
                Id = t.Id,
                Title = t.Title,
                IsCompleted = t.IsCompleted,
                EstimatedMinutes = t.EstimatedMinutes,
                ActualMinutes = t.ActualMinutes
            });
        }

        StartTimer();
    }

    [RelayCommand]
    private async Task StartSession()
    {
        await ExecuteAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(SessionTitle))
            {
                SessionTitle = $"Focus Session - {DateTime.Now:HH:mm}";
            }

            var subjectId = SelectedSubject?.Id != null ? long.Parse(SelectedSubject.Id) : (long?)null;
            var plannedDuration = TimeSpan.FromMinutes(SelectedDurationMinutes);

            var session = new CoreModels.FocusSession
            {
                Title = SessionTitle,
                Mode = SelectedMode,
                PlannedDurationMinutes = SelectedDurationMinutes,
                SubjectId = subjectId,
                Notes = SessionNotes,
                Status = CoreModels.SessionStatus.Pending,
                StartedAt = DateTime.UtcNow
            };

            _currentSession = await _focusSessionService.StartSessionAsync(session);

            IsSessionActive = true;
            IsPaused = false;
            IsOnBreak = false;
            SessionStatus = SelectedMode == SessionMode.Pomodoro ? "Focusing..." : "Open-ended session";
            ShowBreakOptions = false;

            StartTimer();
            _floatingWindowService.Show();

            _logger.LogInformation("Started session: {SessionId}", _currentSession.Id);
        }, "Starting session...");
    }

    [RelayCommand]
    private async Task PauseSession()
    {
        if (_currentSession == null) return;

        await ExecuteAsync(async () =>
        {
            _currentSession = await _focusSessionService.PauseSessionAsync(_currentSession.Id.ToString());
            IsPaused = true;
            SessionStatus = "Paused";
            StopTimer();

            _logger.LogInformation("Paused session: {SessionId}", _currentSession.Id);
        });
    }

    [RelayCommand]
    private async Task ResumeSession()
    {
        if (_currentSession == null) return;

        await ExecuteAsync(async () =>
        {
            _currentSession = await _focusSessionService.ResumeSessionAsync(_currentSession.Id.ToString());
            IsPaused = false;
            IsOnBreak = _currentSession.Status == CoreModels.SessionStatus.OnBreak;
            SessionStatus = IsOnBreak ? "On Break" : "Focusing...";
            StartTimer();

            _logger.LogInformation("Resumed session: {SessionId}", _currentSession.Id);
        });
    }

    [RelayCommand]
    private async Task StopSession()
    {
        if (_currentSession == null) return;

        await ExecuteAsync(async () =>
        {
            var completed = _currentSession.Status == CoreModels.SessionStatus.Completed ||
                            (_currentSession.PlannedDurationMinutes.HasValue && _currentSession.RemainingSeconds <= 0);
            var sessionId = _currentSession.Id.ToString();
            _currentSession = await _focusSessionService.EndSessionAsync(sessionId);

            if (completed)
            {
                var actualDuration = _currentSession.ActualDuration ?? TimeSpan.Zero;
                _notificationService.ShowSessionCompleted(sessionId, actualDuration);
                EarnedBreakMinutes = _breakCalculator.CalculateEarnedBreakMinutes(actualDuration, _currentSession.SessionMode);
                ShowBreakOptions = true;
            }

            ResetSessionState();
            _floatingWindowService.Hide();

            _logger.LogInformation("Stopped session: {SessionId}", _currentSession?.Id);
        }, "Stopping session...");
    }

    [RelayCommand]
    private async Task TakeBreak(int minutes)
    {
        if (_currentSession == null) return;

        await ExecuteAsync(async () =>
        {
            _currentSession = await _focusSessionService.StartBreakAsync(_currentSession.Id.ToString(), minutes);
            IsOnBreak = true;
            IsPaused = false;
            SessionStatus = $"Break: {minutes} minutes";
            ShowBreakOptions = false;
            BreakTakenMinutes = minutes;

            _notificationService.ShowBreakStarted(_currentSession.Id.ToString());
            UpdateTimerDisplay(_currentSession.BreakRemainingSeconds);
            StartTimer();

            _logger.LogInformation("Started break: {Minutes} minutes", minutes);
        });
    }

    [RelayCommand]
    private async Task EndBreak()
    {
        if (_currentSession == null) return;

        await ExecuteAsync(async () =>
        {
            _currentSession = await _focusSessionService.EndBreakAsync(_currentSession.Id.ToString());
            IsOnBreak = false;
            SessionStatus = "Focusing...";

            _notificationService.ShowBreakEnded(_currentSession.Id.ToString());

            _logger.LogInformation("Ended break for session: {SessionId}", _currentSession.Id);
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
    private async Task AddTask()
    {
        // Show dialog to add task
        var task = new FocusTaskViewModel
        {
            Title = "New Task",
            EstimatedMinutes = 25
        };
        SessionTasks.Add(task);

        if (_currentSession != null)
        {
            await _taskRepository.AddAsync(new StudyTaskEntity
            {
                Title = task.Title,
                EstimatedMinutes = task.EstimatedMinutes,
                Order = SessionTasks.Count
            });
        }
    }

    [RelayCommand]
    private async Task ToggleTask(FocusTaskViewModel task)
    {
        task.IsCompleted = !task.IsCompleted;

        if (_currentSession != null)
        {
            await _taskRepository.UpdateAsync(new StudyTaskEntity
            {
                Id = task.Id,
                Title = task.Title,
                Status = task.IsCompleted ? TaskStatus.Completed : TaskStatus.Pending,
                EstimatedMinutes = task.EstimatedMinutes,
                ActualMinutes = task.ActualMinutes
            });
        }
    }

    [RelayCommand]
    private void RemoveTask(FocusTaskViewModel task)
    {
        SessionTasks.Remove(task);
    }

    private void StartTimer()
    {
        StopTimer();
        _timer = new Timer(1000);
        _timer.Elapsed += OnTimerElapsed;
        _timer.Start();
    }

    private void StopTimer()
    {
        _timer?.Stop();
        _timer?.Dispose();
        _timer = null;
    }

    private void OnTimerElapsed(object? sender, ElapsedEventArgs e)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null) return;

        _ = dispatcher.InvokeAsync(async () =>
        {
            if (_currentSession == null) return;

            try
            {
                var sessionId = _currentSession.Id.ToString();
                var updatedSession = await _sessionRepository.GetByIdAsync(sessionId);
                if (updatedSession == null) return;

                var breakJustCompleted = false;
                if (updatedSession.Status == CoreModels.SessionStatus.Active &&
                    updatedSession.PlannedDurationMinutes.HasValue &&
                    updatedSession.RemainingSeconds <= 0)
                {
                    await _focusSessionService.EndSessionAsync(sessionId);
                    updatedSession = await _sessionRepository.GetByIdAsync(sessionId) ?? updatedSession;
                }
                else if (updatedSession.Status == CoreModels.SessionStatus.OnBreak &&
                         updatedSession.BreakRemainingSeconds <= 0)
                {
                    await _focusSessionService.EndBreakAsync(sessionId);
                    updatedSession = await _sessionRepository.GetByIdAsync(sessionId) ?? updatedSession;
                    breakJustCompleted = true;
                }

                _currentSession = updatedSession;
                IsOnBreak = updatedSession.Status == CoreModels.SessionStatus.OnBreak;
                var timerSeconds = IsOnBreak
                    ? updatedSession.BreakRemainingSeconds
                    : updatedSession.PlannedDurationMinutes.HasValue
                        ? updatedSession.RemainingSeconds
                        : (int)Math.Floor(updatedSession.ActualDuration?.TotalSeconds ?? 0d);
                UpdateTimerDisplay(timerSeconds);
                UpdateProgress(updatedSession);

                var snapshot = new CoreModels.SessionTimeSnapshot(
                    (long)(updatedSession.ActualDuration?.TotalMilliseconds ?? 0),
                    updatedSession.BreakMsCompleted,
                    updatedSession.PlannedDurationMinutes.HasValue
                        ? (long?)updatedSession.PlannedDurationMinutes.Value * 60_000L
                        : null,
                    updatedSession.PlannedDurationMinutes.HasValue
                        ? (long?)updatedSession.RemainingSeconds * 1000L
                        : null,
                    IsOnBreak,
                    (long)updatedSession.BreakRemainingSeconds * 1000L,
                    updatedSession.Status == CoreModels.SessionStatus.Completed);
                _floatingWindowService.UpdateTimer(snapshot);

                if (updatedSession.Status == CoreModels.SessionStatus.Completed && IsSessionActive)
                    await HandleSessionCompletedAsync();
                else if (breakJustCompleted)
                    await HandleBreakCompletedAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to update focus session clock.");
                ErrorMessage = $"Focus timer error: {ex.Message}";
            }
        });
    }

    private async Task HandleSessionCompletedAsync()
    {
        IsSessionActive = false;
        IsOnBreak = false;
        StopTimer();
        _floatingWindowService.Hide();

        EarnedBreakMinutes = _breakCalculator.CalculateEarnedBreakMinutes(_currentSession!.ActualDuration ?? TimeSpan.Zero, _currentSession.SessionMode);
        ShowBreakOptions = true;
        SessionStatus = "Session completed!";

        _notificationService.ShowSessionCompleted(_currentSession.Id.ToString(), _currentSession.ActualDuration ?? TimeSpan.Zero);
    }

    private async Task HandleBreakCompletedAsync()
    {
        IsOnBreak = false;
        SessionStatus = "Break over - back to focus!";
        _notificationService.ShowBreakEnded(_currentSession!.Id.ToString());
    }

    private void UpdateTimerDisplay(int remainingSeconds)
    {
        TimerDisplay = FocusFlow.Core.Domain.Services.SessionClock.FormatClock(
            Math.Max(0, remainingSeconds) * 1000L);
    }

    private void UpdateProgress(CoreModels.FocusSession session)
    {
        if (session.PlannedDurationMinutes.HasValue && session.PlannedDurationMinutes.Value > 0)
        {
            var elapsed = session.ActualDuration?.TotalSeconds ?? 0;
            var planned = session.PlannedDurationMinutes.Value * 60;
            ProgressPercentage = Math.Min(100, (elapsed / planned) * 100);
        }
    }

    private void ResetSessionState()
    {
        StopTimer();
        _currentSession = null;
        IsSessionActive = false;
        IsPaused = false;
        IsOnBreak = false;
        SessionStatus = "Ready to focus";
        TimerDisplay = FocusFlow.Core.Domain.Services.SessionClock.FormatClock(
            Math.Max(0, SelectedDurationMinutes) * 60_000L);
        ProgressPercentage = 0;
        SessionTasks.Clear();
        ShowBreakOptions = false;
        EarnedBreakMinutes = 0;
        BreakTakenMinutes = 0;
    }

    public override void Dispose()
    {
        StopTimer();
        base.Dispose();
    }
}

public partial class FocusTaskViewModel : ObservableObject
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public bool IsCompleted { get; set; }
    public int EstimatedMinutes { get; set; }
    public int ActualMinutes { get; set; }
    public int Order { get; set; }
}

public partial class SubjectItemViewModel : ObservableObject
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#3F51B5";
    public string Icon { get; set; } = "📚";
}

public partial class BreakOptionViewModel : ObservableObject
{
    public BreakOptionViewModel(int minutes, string label, string icon)
    {
        Minutes = minutes;
        Label = label;
        Icon = icon;
    }

    public int Minutes { get; }
    public string Label { get; }
    public string Icon { get; }
}