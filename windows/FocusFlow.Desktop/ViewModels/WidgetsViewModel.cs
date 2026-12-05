using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;

namespace FocusFlow.Desktop.ViewModels;

using Microsoft.Extensions.Logging;

public partial class WidgetsViewModel : BaseViewModel
    {
        private readonly ISettingsService _settingsService;
        private readonly IFocusSessionService _focusSessionService;
        private readonly ITaskService _taskService;
        private readonly ISubjectService _subjectService;
        private readonly IStudyStatsService _statsService;
        private readonly IDialogService _dialogService;

        #region Available Widgets

        [ObservableProperty]
        private ObservableCollection<WidgetDefinition> _availableWidgets = new();

        [ObservableProperty]
        private ObservableCollection<WidgetDefinition> _activeWidgets = new();

        [ObservableProperty]
        private WidgetDefinition _selectedWidget;

        #endregion

        #region Widget Settings

        [ObservableProperty]
        private int _widgetColumns = 2;

        [ObservableProperty]
        private int _widgetSpacing = 16;

        [ObservableProperty]
        private bool _showWidgetHeaders = true;

        [ObservableProperty]
        private bool _allowWidgetResize = true;

        [ObservableProperty]
        private string _dashboardLayout = "Grid";

        [ObservableProperty]
        private ObservableCollection<string> _layoutOptions = new() { "Grid", "Masonry", "List", "Compact" };

        #endregion

        public IAsyncRelayCommand AddWidgetCommand { get; }
        public IAsyncRelayCommand RemoveWidgetCommand { get; }
        public IAsyncRelayCommand MoveWidgetUpCommand { get; }
        public IAsyncRelayCommand MoveWidgetDownCommand { get; }
        public IAsyncRelayCommand ResetLayoutCommand { get; }
        public IAsyncRelayCommand SaveLayoutCommand { get; }

        public WidgetsViewModel(
            ISettingsService settingsService,
            IFocusSessionService focusSessionService,
            ITaskService taskService,
            ISubjectService subjectService,
            IStudyStatsService statsService,
            IDialogService dialogService,
            ILogger<WidgetsViewModel> logger) : base(logger)
        {
            _settingsService = settingsService;
            _focusSessionService = focusSessionService;
            _taskService = taskService;
            _subjectService = subjectService;
            _statsService = statsService;
            _dialogService = dialogService;

            InitializeAvailableWidgets();
            LoadLayoutSettings();

            AddWidgetCommand = new AsyncRelayCommand<WidgetDefinition>(AddWidgetAsync);
            RemoveWidgetCommand = new AsyncRelayCommand<WidgetDefinition>(RemoveWidgetAsync);
            MoveWidgetUpCommand = new AsyncRelayCommand<WidgetDefinition>(MoveWidgetUpAsync);
            MoveWidgetDownCommand = new AsyncRelayCommand<WidgetDefinition>(MoveWidgetDownAsync);
            ResetLayoutCommand = new AsyncRelayCommand(ResetLayoutAsync);
            SaveLayoutCommand = new AsyncRelayCommand(SaveLayoutAsync);
        }

        private void InitializeAvailableWidgets()
        {
            AvailableWidgets = new ObservableCollection<WidgetDefinition>
            {
                new WidgetDefinition
                {
                    Id = "FocusTimer",
                    Name = "Focus Timer",
                    Description = "Live countdown with session controls",
                    Category = WidgetCategory.Focus,
                    Icon = "Timer",
                    DefaultSize = WidgetSize.Medium,
                    IsEnabled = true,
                    ViewModelType = typeof(FocusTimerWidgetViewModel)
                },
                new WidgetDefinition
                {
                    Id = "TodaysProgress",
                    Name = "Today's Progress",
                    Description = "Focus minutes, sessions, tasks completed today",
                    Category = WidgetCategory.Progress,
                    Icon = "ChartBar",
                    DefaultSize = WidgetSize.Small,
                    IsEnabled = true,
                    ViewModelType = typeof(TodaysProgressWidgetViewModel)
                },
                new WidgetDefinition
                {
                    Id = "Streak",
                    Name = "Streak Tracker",
                    Description = "Current and best focus streaks",
                    Category = WidgetCategory.Progress,
                    Icon = "Fire",
                    DefaultSize = WidgetSize.Small,
                    IsEnabled = true,
                    ViewModelType = typeof(StreakWidgetViewModel)
                },
                new WidgetDefinition
                {
                    Id = "UpcomingSessions",
                    Name = "Upcoming Sessions",
                    Description = "Scheduled sessions from calendar",
                    Category = WidgetCategory.Planning,
                    Icon = "CalendarClock",
                    DefaultSize = WidgetSize.Medium,
                    IsEnabled = true,
                    ViewModelType = typeof(UpcomingSessionsWidgetViewModel)
                },
                new WidgetDefinition
                {
                    Id = "SubjectBreakdown",
                    Name = "Subject Breakdown",
                    Description = "Focus time distribution by subject",
                    Category = WidgetCategory.Analytics,
                    Icon = "ChartPie",
                    DefaultSize = WidgetSize.Large,
                    IsEnabled = true,
                    ViewModelType = typeof(SubjectBreakdownWidgetViewModel)
                },
                new WidgetDefinition
                {
                    Id = "QuickActions",
                    Name = "Quick Actions",
                    Description = "Start session, add task, open calendar",
                    Category = WidgetCategory.Actions,
                    Icon = "LightningBolt",
                    DefaultSize = WidgetSize.Small,
                    IsEnabled = true,
                    ViewModelType = typeof(QuickActionsWidgetViewModel)
                },
                new WidgetDefinition
                {
                    Id = "PomodoroCounter",
                    Name = "Pomodoro Counter",
                    Description = "Completed pomodoros with visual progress",
                    Category = WidgetCategory.Focus,
                    Icon = "Tomato",
                    DefaultSize = WidgetSize.Small,
                    IsEnabled = true,
                    ViewModelType = typeof(PomodoroCounterWidgetViewModel)
                },
                new WidgetDefinition
                {
                    Id = "MoodTracker",
                    Name = "Mood Tracker",
                    Description = "Session mood trends over time",
                    Category = WidgetCategory.Analytics,
                    Icon = "Emoticon",
                    DefaultSize = WidgetSize.Medium,
                    IsEnabled = true,
                    ViewModelType = typeof(MoodTrackerWidgetViewModel)
                },
                new WidgetDefinition
                {
                    Id = "GoalsProgress",
                    Name = "Goals Progress",
                    Description = "Daily/weekly goal completion",
                    Category = WidgetCategory.Progress,
                    Icon = "Target",
                    DefaultSize = WidgetSize.Medium,
                    IsEnabled = true,
                    ViewModelType = typeof(GoalsProgressWidgetViewModel)
                },
                new WidgetDefinition
                {
                    Id = "BreakTimer",
                    Name = "Break Timer",
                    Description = "Countdown for current/next break",
                    Category = WidgetCategory.Focus,
                    Icon = "Coffee",
                    DefaultSize = WidgetSize.Small,
                    IsEnabled = true,
                    ViewModelType = typeof(BreakTimerWidgetViewModel)
                }
            };
        }

        private void LoadLayoutSettings()
        {
            WidgetColumns = _settingsService.GetValue("Dashboard.Columns", 2);
            WidgetSpacing = _settingsService.GetValue("Dashboard.Spacing", 16);
            ShowWidgetHeaders = _settingsService.GetValue("Dashboard.ShowHeaders", true);
            AllowWidgetResize = _settingsService.GetValue("Dashboard.AllowResize", true);
            DashboardLayout = _settingsService.GetValue("Dashboard.Layout", "Grid");

            // Load active widgets from settings
            var savedWidgets = _settingsService.GetValue<List<string>>("Dashboard.ActiveWidgets", new List<string>
            {
                "FocusTimer", "TodaysProgress", "Streak", "UpcomingSessions", "SubjectBreakdown"
            });

            ActiveWidgets.Clear();
            foreach (var widgetId in savedWidgets)
            {
                var widget = AvailableWidgets.FirstOrDefault(w => w.Id == widgetId);
                if (widget != null)
                {
                    widget.IsEnabled = true;
                    ActiveWidgets.Add(widget);
                }
            }

            // Add any remaining available widgets that aren't in active
            foreach (var widget in AvailableWidgets)
            {
                if (!ActiveWidgets.Any(w => w.Id == widget.Id))
                {
                    widget.IsEnabled = false;
                }
            }
        }

        private async Task AddWidgetAsync(WidgetDefinition widget)
        {
            if (widget == null || ActiveWidgets.Any(w => w.Id == widget.Id)) return;

            widget.IsEnabled = true;
            ActiveWidgets.Add(widget);
            await SaveLayoutAsync();
        }

        private async Task RemoveWidgetAsync(WidgetDefinition widget)
        {
            if (widget == null) return;

            widget.IsEnabled = false;
            ActiveWidgets.Remove(widget);
            await SaveLayoutAsync();
        }

        private async Task MoveWidgetUpAsync(WidgetDefinition widget)
        {
            if (widget == null) return;

            var index = ActiveWidgets.IndexOf(widget);
            if (index > 0)
            {
                ActiveWidgets.Move(index, index - 1);
                await SaveLayoutAsync();
            }
        }

        private async Task MoveWidgetDownAsync(WidgetDefinition widget)
        {
            if (widget == null) return;

            var index = ActiveWidgets.IndexOf(widget);
            if (index >= 0 && index < ActiveWidgets.Count - 1)
            {
                ActiveWidgets.Move(index, index + 1);
                await SaveLayoutAsync();
            }
        }

        private async Task ResetLayoutAsync()
        {
            var confirmed = await _dialogService.ShowConfirmationAsync(
                "Reset Layout",
                "This will restore the default widget layout. Continue?");

            if (!confirmed) return;

            ActiveWidgets.Clear();
            var defaultWidgets = new[] { "FocusTimer", "TodaysProgress", "Streak", "UpcomingSessions", "SubjectBreakdown" };
            foreach (var id in defaultWidgets)
            {
                var widget = AvailableWidgets.FirstOrDefault(w => w.Id == id);
                if (widget != null)
                {
                    widget.IsEnabled = true;
                    ActiveWidgets.Add(widget);
                }
            }
            await SaveLayoutAsync();
        }

        private async Task SaveLayoutAsync()
        {
            try
            {
                var activeIds = ActiveWidgets.Select(w => w.Id).ToList();
                _settingsService.SetValue("Dashboard.ActiveWidgets", activeIds);
                _settingsService.SetValue("Dashboard.Columns", WidgetColumns);
                _settingsService.SetValue("Dashboard.Spacing", WidgetSpacing);
                _settingsService.SetValue("Dashboard.ShowHeaders", ShowWidgetHeaders);
                _settingsService.SetValue("Dashboard.AllowResize", AllowWidgetResize);
                _settingsService.SetValue("Dashboard.Layout", DashboardLayout);

                SuccessMessage = "Layout saved!";
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to save layout: {ex.Message}";
            }
        }
    }

    // Supporting classes
    public class WidgetDefinition : ObservableObject
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public WidgetCategory Category { get; set; }
        public string Icon { get; set; } = "";
        public WidgetSize DefaultSize { get; set; }
        public bool IsEnabled { get; set; }
        public Type ViewModelType { get; set; }
        public Dictionary<string, object> Settings { get; set; } = new();
    }

    public enum WidgetCategory
    {
        Focus,
        Progress,
        Planning,
        Analytics,
        Actions
    }

    public enum WidgetSize
    {
        Small,
        Medium,
        Large,
        ExtraLarge
    }

    // Widget ViewModels are defined in HomeViewModel.cs