using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;
using CoreModels = FocusFlow.Core.Domain.Models;

namespace FocusFlow.Desktop.ViewModels;

using Microsoft.Extensions.Logging;

public partial class SessionSummaryViewModel : BaseViewModel
    {
        private readonly IFocusSessionService _focusSessionService;
        private readonly IStudyStatsService _statsService;
        private readonly INavigationService _navigationService;
        private readonly ISettingsService _settingsService;

        #region Session Info

        [ObservableProperty]
        private FocusSession _session;

        [ObservableProperty]
        private string _sessionTitle = "";

        [ObservableProperty]
        private string _subjectName = "";

        [ObservableProperty]
        private string _subjectColor = "";

        [ObservableProperty]
        private string _subjectIcon = "";

        [ObservableProperty]
        private SessionMode _sessionMode;

        [ObservableProperty]
        private DateTime _startedAt;

        [ObservableProperty]
        private DateTime _endedAt;

        [ObservableProperty]
        private TimeSpan _totalDuration;

        [ObservableProperty]
        private TimeSpan _focusDuration;

        [ObservableProperty]
        private TimeSpan _breakDuration;

        [ObservableProperty]
        private int _completedPomodoros;

        [ObservableProperty]
        private int _interruptions;

        #endregion

        #region Tasks

        [ObservableProperty]
        private ObservableCollection<SessionTaskSummaryViewModel> _tasks = new();

        [ObservableProperty]
        private int _completedTasks;

        [ObservableProperty]
        private int _totalTasks;

        #endregion

        #region Breakdown

        [ObservableProperty]
        private ObservableCollection<PhaseSummaryViewModel> _phases = new();

        [ObservableProperty]
        private string _efficiencyRating = "";

        [ObservableProperty]
        private int _efficiencyPercent;

        [ObservableProperty]
        private string _mood = "";

        [ObservableProperty]
        private string _notes = "";

        #endregion

        #region Comparison

        [ObservableProperty]
        private ComparisonViewModel _comparison = new();

        #endregion

        #region Achievements

        [ObservableProperty]
        private ObservableCollection<AchievementViewModel> _achievements = new();

        #endregion

        public IAsyncRelayCommand SaveNotesCommand { get; }
        public IAsyncRelayCommand ShareSessionCommand { get; }
        public IAsyncRelayCommand ViewDetailsCommand { get; }
        public IAsyncRelayCommand DoneCommand { get; }

        public SessionSummaryViewModel(
            IFocusSessionService focusSessionService,
            IStudyStatsService statsService,
            INavigationService navigationService,
            ISettingsService settingsService,
            ILogger<SessionSummaryViewModel> logger) : base(logger)
        {
            _focusSessionService = focusSessionService;
            _statsService = statsService;
            _navigationService = navigationService;
            _settingsService = settingsService;

            SaveNotesCommand = new AsyncRelayCommand(SaveNotesAsync);
            ShareSessionCommand = new AsyncRelayCommand(ShareSessionAsync);
            ViewDetailsCommand = new AsyncRelayCommand(ViewDetailsAsync);
            DoneCommand = new AsyncRelayCommand(DoneAsync);
        }

        public async Task LoadSessionAsync(Guid sessionId)
        {
            IsBusy = true;
            BusyMessage = "Loading session...";
            try
            {
                Session = await _focusSessionService.GetSessionAsync(sessionId.ToString());
                if (Session == null) return;

                SessionTitle = Session.Title;
                SubjectName = Session.Subject?.Name ?? "Unknown";
                SubjectColor = Session.Subject?.Color ?? "#1976D2";
                SubjectIcon = Session.Subject?.Icon ?? "📚";
                SessionMode = Session.Mode;
                StartedAt = Session.StartedAt;
                EndedAt = Session.EndedAt ?? DateTime.Now;
                TotalDuration = EndedAt - StartedAt;
                FocusDuration = TimeSpan.FromMinutes(Session.TotalFocusMinutes);
                BreakDuration = TimeSpan.FromMinutes(Session.TotalBreakMinutes);
                CompletedPomodoros = Session.CompletedPomodoros;
                Interruptions = Session.InterruptionCount;
                Mood = Session.Mood ?? "";
                Notes = Session.Notes ?? "";

                // Load tasks
                Tasks.Clear();
                foreach (var task in Session.Tasks)
                {
                    Tasks.Add(new SessionTaskSummaryViewModel
                    {
                        Title = task.Title,
                        EstimatedMinutes = task.EstimatedMinutes,
                        ActualMinutes = task.ActualMinutes,
                        IsCompleted = task.IsCompleted,
                        SubjectName = task.Subject?.Name ?? ""
                    });
                }
                CompletedTasks = Tasks.Count(t => t.IsCompleted);
                TotalTasks = Tasks.Count;

                // Build phases
                BuildPhases();

                // Calculate efficiency
                CalculateEfficiency();

                // Load comparison
                await LoadComparisonAsync();

                // Check achievements
                await CheckAchievementsAsync();
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to load session: {ex.Message}";
            }
            finally
            {
                IsBusy = false;
                BusyMessage = null;
            }
        }

        private void BuildPhases()
        {
            Phases.Clear();

            if (Session.Phases != null)
            {
                foreach (var phase in Session.Phases)
                {
                    Phases.Add(new PhaseSummaryViewModel
                    {
                        PhaseNumber = phase.PhaseNumber,
                        Type = phase.Type,
                        StartedAt = phase.StartedAt,
                        EndedAt = phase.EndedAt,
                        Duration = phase.EndedAt - phase.StartedAt,
                        PlannedDuration = TimeSpan.FromMinutes(phase.PlannedMinutes),
                        IsCompleted = phase.IsCompleted,
                        Interruptions = phase.Interruptions
                    });
                }
            }
        }

        private void CalculateEfficiency()
        {
            if (TotalDuration.TotalMinutes == 0)
            {
                EfficiencyPercent = 0;
                EfficiencyRating = "No data";
                return;
            }

            var focusPercent = (double)FocusDuration.TotalMinutes / TotalDuration.TotalMinutes * 100;
            EfficiencyPercent = (int)Math.Round(focusPercent);

            EfficiencyRating = EfficiencyPercent switch
            {
                >= 90 => "Excellent",
                >= 75 => "Great",
                >= 60 => "Good",
                >= 40 => "Fair",
                _ => "Needs Improvement"
            };
        }

        private async Task LoadComparisonAsync()
        {
            try
            {
                var subjectGuid = Session.SubjectId.HasValue ? new Guid(Session.SubjectId.Value.ToString()) : (Guid?)null;
                var avgStats = await _statsService.GetAverageSessionStatsAsync(subjectGuid);
                var recentSessions = await _focusSessionService.GetRecentSessionsAsync(Session.SubjectId, 10);

                Comparison = new ComparisonViewModel
                {
                    AverageFocusMinutes = (int)Math.Round(avgStats.AverageFocusMinutes),
                    AverageTotalMinutes = (int)Math.Round(avgStats.AverageTotalMinutes),
                    AverageEfficiency = (int)Math.Round(avgStats.AverageEfficiency),
                    ThisSessionFocusMinutes = (int)FocusDuration.TotalMinutes,
                    ThisSessionTotalMinutes = (int)TotalDuration.TotalMinutes,
                    ThisSessionEfficiency = EfficiencyPercent,
                    SessionsThisWeek = recentSessions.Count(s => s.StartedAt >= DateTime.Now.AddDays(-7)),
                    BestSessionFocus = recentSessions.Max(s => s.TotalFocusMinutes),
                    BestSessionEfficiency = recentSessions.Max(s => s.ActualDuration > TimeSpan.Zero ? (int)((double)s.TotalFocusMinutes / s.ActualDuration.Value.TotalMinutes * 100) : 0)
                };
            }
            catch
            {
                Comparison = new ComparisonViewModel();
            }
        }

        private async Task CheckAchievementsAsync()
        {
            Achievements.Clear();

            // First session
            var allSessions = await _focusSessionService.GetRecentSessionsAsync(null, 1000);
            if (allSessions.Count == 1)
            {
                Achievements.Add(new AchievementViewModel
                {
                    Title = "First Steps",
                    Description = "Completed your first focus session!",
                    Icon = "Trophy",
                    Color = "#FBC02D",
                    IsNew = true
                });
            }

            // Long session
            if (FocusDuration.TotalMinutes >= 60)
            {
                Achievements.Add(new AchievementViewModel
                {
                    Title = "Deep Diver",
                    Description = "Focused for 60+ minutes in one session",
                    Icon = "Diving",
                    Color = "#1976D2",
                    IsNew = allSessions.Count(s => s.TotalFocusMinutes >= 60) == 1
                });
            }

            // Perfect efficiency
            if (EfficiencyPercent >= 95 && FocusDuration.TotalMinutes >= 20)
            {
                Achievements.Add(new AchievementViewModel
                {
                    Title = "Laser Focus",
                    Description = "Achieved 95%+ efficiency",
                    Icon = "Target",
                    Color = "#388E3C",
                    IsNew = true
                });
            }

            // Pomodoro master
            if (CompletedPomodoros >= 4)
            {
                Achievements.Add(new AchievementViewModel
                {
                    Title = "Pomodoro Master",
                    Description = "Completed 4+ Pomodoros in one session",
                    Icon = "Tomato",
                    Color = "#F57C00",
                    IsNew = allSessions.Count(s => s.CompletedPomodoros >= 4) == 1
                });
            }

            // All tasks done
            if (CompletedTasks > 0 && CompletedTasks == TotalTasks)
            {
                Achievements.Add(new AchievementViewModel
                {
                    Title = "Task Crusher",
                    Description = "Completed all planned tasks",
                    Icon = "CheckCircle",
                    Color = "#7B1FA2",
                    IsNew = true
                });
            }

            // Early bird (before 9 AM)
            if (StartedAt.Hour < 9)
            {
                Achievements.Add(new AchievementViewModel
                {
                    Title = "Early Bird",
                    Description = "Started a session before 9 AM",
                    Icon = "WeatherSunny",
                    Color = "#FF9800",
                    IsNew = allSessions.Count(s => s.StartedAt.Hour < 9) == 1
                });
            }

            // Night owl (after 10 PM)
            if (StartedAt.Hour >= 22)
            {
                Achievements.Add(new AchievementViewModel
                {
                    Title = "Night Owl",
                    Description = "Started a session after 10 PM",
                    Icon = "WeatherNight",
                    Color = "#3F51B5",
                    IsNew = allSessions.Count(s => s.StartedAt.Hour >= 22) == 1
                });
            }

            // Streak
            var streak = await _statsService.GetCurrentStreakAsync();
            if (streak >= 7)
            {
                Achievements.Add(new AchievementViewModel
                {
                    Title = "Week Warrior",
                    Description = $"{streak} day streak!",
                    Icon = "Fire",
                    Color = "#F44336",
                    IsNew = streak == 7
                });
            }
        }

        private async Task SaveNotesAsync()
        {
            try
            {
                Session.Notes = Notes;
                Session.Mood = Mood;
                await _focusSessionService.UpdateAsync(Session);
                SuccessMessage = "Notes saved!";
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to save notes: {ex.Message}";
            }
        }

        private async Task ShareSessionAsync()
        {
            // TODO: Implement share functionality (generate image/text)
            await Task.CompletedTask;
        }

        private async Task ViewDetailsAsync()
        {
            // TODO: Navigate to detailed session view
            await Task.CompletedTask;
        }

        private async Task DoneAsync()
        {
            _navigationService.NavigateTo("Home");
        }

    // Supporting ViewModels
    public class SessionTaskSummaryViewModel : ObservableObject
    {
        public string Title { get; set; } = "";
        public int EstimatedMinutes { get; set; }
        public int ActualMinutes { get; set; }
        public bool IsCompleted { get; set; }
        public string SubjectName { get; set; } = "";
        public string StatusIcon => IsCompleted ? "CheckCircle" : "CircleOutline";
        public string StatusColor => IsCompleted ? "#388E3C" : "#F57C00";
    }

    public class PhaseSummaryViewModel : ObservableObject
    {
        public int PhaseNumber { get; set; }
        public CoreModels.SessionPhaseType Type { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime EndedAt { get; set; }
        public TimeSpan Duration { get; set; }
        public TimeSpan PlannedDuration { get; set; }
        public bool IsCompleted { get; set; }
        public int Interruptions { get; set; }

        public string TypeIcon => Type switch
        {
            CoreModels.SessionPhaseType.Focus => "Timer",
            CoreModels.SessionPhaseType.ShortBreak => "Coffee",
            CoreModels.SessionPhaseType.LongBreak => "Beach",
            CoreModels.SessionPhaseType.Preparation => "Clipboard",
            CoreModels.SessionPhaseType.WrapUp => "Flag",
            _ => "Help"
        };

        public string TypeColor => Type switch
        {
            CoreModels.SessionPhaseType.Focus => "#1976D2",
            CoreModels.SessionPhaseType.ShortBreak => "#FBC02D",
            CoreModels.SessionPhaseType.LongBreak => "#FF9800",
            CoreModels.SessionPhaseType.Preparation => "#7B1FA2",
            CoreModels.SessionPhaseType.WrapUp => "#388E3C",
            _ => "#757575"
        };

        public string DurationString => Duration.TotalMinutes < 60
            ? $"{Duration.Minutes} min"
            : $"{(int)Duration.TotalHours}h {Duration.Minutes}m";
    }

    public class ComparisonViewModel : ObservableObject
    {
        public int AverageFocusMinutes { get; set; }
        public int AverageTotalMinutes { get; set; }
        public int AverageEfficiency { get; set; }
        public int ThisSessionFocusMinutes { get; set; }
        public int ThisSessionTotalMinutes { get; set; }
        public int ThisSessionEfficiency { get; set; }
        public int SessionsThisWeek { get; set; }
        public int BestSessionFocus { get; set; }
        public int BestSessionEfficiency { get; set; }

        public int FocusDifference => ThisSessionFocusMinutes - AverageFocusMinutes;
        public int EfficiencyDifference => ThisSessionEfficiency - AverageEfficiency;
        public bool IsBetterThanAverage => FocusDifference > 0;
    }

    public class AchievementViewModel : ObservableObject
    {
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public string Icon { get; set; } = "";
        public string Color { get; set; } = "";
        public bool IsNew { get; set; }
    }
}