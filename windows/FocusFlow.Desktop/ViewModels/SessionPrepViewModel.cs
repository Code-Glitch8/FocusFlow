using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CoreModels = FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;

namespace FocusFlow.Desktop.ViewModels;

using Microsoft.Extensions.Logging;

public partial class SessionPrepViewModel : BaseViewModel
    {
        private readonly ISubjectService _subjectService;
        private readonly ITaskService _taskService;
        private readonly ISettingsService _settingsService;
        private readonly INavigationService _navigationService;
        private readonly IFocusSessionService _focusSessionService;

        #region Session Configuration

        [ObservableProperty]
        private string _sessionTitle = "";

        [ObservableProperty]
        private ObservableCollection<SessionPresetViewModel> _presets = new();

        [ObservableProperty]
        private ObservableCollection<ModeOption> _modeOptions = new();

        [ObservableProperty]
        private ModeOption _selectedMode;

        [ObservableProperty]
        private int _selectedDurationMinutes = 25;

        [ObservableProperty]
        private ObservableCollection<SubjectViewModel> _subjects = new();

        [ObservableProperty]
        private SubjectViewModel _selectedSubject;

        [ObservableProperty]
        private string _sessionGoals = "";

        [ObservableProperty]
        private bool _autoEarnBreaks = true;

        [ObservableProperty]
        private ObservableCollection<BreakRatioOption> _breakRatios = new();

        [ObservableProperty]
        private BreakRatioOption _selectedBreakRatio;

        [ObservableProperty]
        private bool _enableShield = true;

        [ObservableProperty]
        private ObservableCollection<AmbientSoundOption> _ambientSounds = new();

        [ObservableProperty]
        private AmbientSoundOption _selectedAmbientSound;

        [ObservableProperty]
        private bool _showFloatingTimer = true;

        [ObservableProperty]
        private bool _isLoading = false;

        #endregion

        #region Session Tasks

        [ObservableProperty]
        private ObservableCollection<SessionTaskViewModel> _sessionTasks = new();

        [ObservableProperty]
        private string _newSessionTaskTitle = "";

        [ObservableProperty]
        private int _newSessionTaskEstimatedMinutes = 25;

        public IAsyncRelayCommand AddSessionTaskCommand { get; }
        public IAsyncRelayCommand RemoveSessionTaskCommand { get; }
        public IAsyncRelayCommand AddFromTaskListCommand { get; }
        public IAsyncRelayCommand ApplyPresetCommand { get; }
        public IAsyncRelayCommand StartSessionCommand { get; }
        public IAsyncRelayCommand LoadTasksCommand { get; }

        #endregion

        #region Computed Properties

        public int EstimatedBreakMinutes
        {
            get
            {
                if (!AutoEarnBreaks || SelectedBreakRatio?.Ratio <= 0) return 0;
                return (int)Math.Round(SelectedDurationMinutes * SelectedBreakRatio.Ratio);
            }
        }

        public int TotalTaskMinutes => SessionTasks.Sum(t => t.EstimatedMinutes);

        #endregion

        public SessionPrepViewModel(
            ISubjectService subjectService,
            ITaskService taskService,
            ISettingsService settingsService,
            INavigationService navigationService,
            IFocusSessionService focusSessionService,
            ILogger<SessionPrepViewModel> logger) : base(logger)
        {
            _subjectService = subjectService;
            _taskService = taskService;
            _settingsService = settingsService;
            _navigationService = navigationService;
            _focusSessionService = focusSessionService;

            InitializePresets();
            InitializeModeOptions();
            InitializeBreakRatios();
            InitializeAmbientSounds();

            AddSessionTaskCommand = new AsyncRelayCommand(AddSessionTaskAsync);
            RemoveSessionTaskCommand = new AsyncRelayCommand<SessionTaskViewModel>(RemoveSessionTaskAsync);
            AddFromTaskListCommand = new AsyncRelayCommand(AddFromTaskListAsync);
            ApplyPresetCommand = new AsyncRelayCommand<SessionPresetViewModel>(ApplyPresetAsync);
            StartSessionCommand = new AsyncRelayCommand(StartSessionAsync, CanStartSession);
            LoadTasksCommand = new AsyncRelayCommand(LoadDataAsync);

            _ = LoadDataAsync();
        }

        private void InitializePresets()
        {
            Presets = new ObservableCollection<SessionPresetViewModel>
            {
                new SessionPresetViewModel
                {
                    Name = "Pomodoro Classic",
                    Description = "25 min focus, 5 min break",
                    Mode = "Pomodoro",
                    DurationMinutes = 25,
                    BreakRatio = 0.2,
                    AutoEarnBreaks = true,
                    EnableShield = true,
                    Icon = "Timer"
                },
                new SessionPresetViewModel
                {
                    Name = "Deep Work",
                    Description = "50 min focus, 10 min break",
                    Mode = "Custom",
                    DurationMinutes = 50,
                    BreakRatio = 0.2,
                    AutoEarnBreaks = true,
                    EnableShield = true,
                    Icon = "Brain"
                },
                new SessionPresetViewModel
                {
                    Name = "Quick Sprint",
                    Description = "15 min focus, 3 min break",
                    Mode = "Custom",
                    DurationMinutes = 15,
                    BreakRatio = 0.2,
                    AutoEarnBreaks = true,
                    EnableShield = true,
                    Icon = "Flash"
                },
                new SessionPresetViewModel
                {
                    Name = "Flow State",
                    Description = "90 min open-ended, earn breaks",
                    Mode = "OpenEnded",
                    DurationMinutes = 90,
                    BreakRatio = 0.15,
                    AutoEarnBreaks = true,
                    EnableShield = true,
                    Icon = "Infinity"
                },
                new SessionPresetViewModel
                {
                    Name = "Study Block",
                    Description = "2 hours with long break",
                    Mode = "Custom",
                    DurationMinutes = 120,
                    BreakRatio = 0.125,
                    AutoEarnBreaks = true,
                    EnableShield = true,
                    Icon = "BookOpen"
                },
                new SessionPresetViewModel
                {
                    Name = "Light Review",
                    Description = "10 min, no shield",
                    Mode = "Pomodoro",
                    DurationMinutes = 10,
                    BreakRatio = 0.3,
                    AutoEarnBreaks = false,
                    EnableShield = false,
                    Icon = "Eye"
                }
            };
        }

        private void InitializeModeOptions()
        {
            ModeOptions = new ObservableCollection<ModeOption>
            {
                new ModeOption { Name = "Pomodoro", Description = "Fixed work/break cycles", Value = CoreModels.SessionMode.Pomodoro },
                new ModeOption { Name = "Open Ended", Description = "Work until you stop", Value = CoreModels.SessionMode.OpenEnded },
                new ModeOption { Name = "Custom", Description = "Set your own duration", Value = CoreModels.SessionMode.Custom },
                new ModeOption { Name = "Flow", Description = "Long sessions with earned breaks", Value = CoreModels.SessionMode.Flow }
            };
            SelectedMode = ModeOptions.FirstOrDefault(m => m.Value == CoreModels.SessionMode.Pomodoro);
        }

        private void InitializeBreakRatios()
        {
            BreakRatios = new ObservableCollection<BreakRatioOption>
            {
                new BreakRatioOption { Name = "1:5 (5 min per 25 min)", Ratio = 0.2, Description = "Standard Pomodoro ratio" },
                new BreakRatioOption { Name = "1:4 (5 min per 20 min)", Ratio = 0.25, Description = "More frequent breaks" },
                new BreakRatioOption { Name = "1:3 (10 min per 30 min)", Ratio = 0.33, Description = "Balanced work/rest" },
                new BreakRatioOption { Name = "1:2 (15 min per 30 min)", Ratio = 0.5, Description = "Long breaks for deep recovery" },
                new BreakRatioOption { Name = "1:10 (2 min per 20 min)", Ratio = 0.1, Description = "Minimal breaks for flow" },
                new BreakRatioOption { Name = "Custom", Ratio = -1, Description = "Set custom ratio in settings" }
            };
            SelectedBreakRatio = BreakRatios.FirstOrDefault(b => b.Ratio == 0.2);
        }

        private void InitializeAmbientSounds()
        {
            AmbientSounds = new ObservableCollection<AmbientSoundOption>
            {
                new AmbientSoundOption { Name = "None", FileName = "", Description = "No background sound" },
                new AmbientSoundOption { Name = "White Noise", FileName = "white_noise.mp3", Description = "Consistent static sound" },
                new AmbientSoundOption { Name = "Rain", FileName = "rain.mp3", Description = "Gentle rainfall" },
                new AmbientSoundOption { Name = "Forest", FileName = "forest.mp3", Description = "Nature ambience" },
                new AmbientSoundOption { Name = "Coffee Shop", FileName = "coffee_shop.mp3", Description = "Cafe atmosphere" },
                new AmbientSoundOption { Name = "Ocean Waves", FileName = "ocean.mp3", Description = "Calming waves" },
                new AmbientSoundOption { Name = "Brown Noise", FileName = "brown_noise.mp3", Description = "Deeper than white noise" },
                new AmbientSoundOption { Name = "Pink Noise", FileName = "pink_noise.mp3", Description = "Balanced frequency noise" }
            };
            SelectedAmbientSound = AmbientSounds.FirstOrDefault(a => a.Name == "None");
        }

        private async Task LoadDataAsync()
        {
            IsLoading = true;
            try
            {
                // Load subjects
                var subjects = await _subjectService.GetAllAsync();
                Subjects.Clear();
                foreach (var subject in subjects)
                {
                    Subjects.Add(new SubjectViewModel
                    {
                        Id = subject.Id.ToString(),
                        Name = subject.Name,
                        Color = subject.Color,
                        Icon = subject.Icon,
                        TotalChapters = subject.Chapters?.Count ?? 0,
                        TotalFocusMinutes = subject.TotalFocusMinutes
                    });
                }

                // Set default subject from settings or first subject
                var defaultSubjectId = _settingsService.GetValue<string>("FocusEngine.DefaultSubjectId");
                SelectedSubject = Subjects.FirstOrDefault(s => s.Id == defaultSubjectId) ?? Subjects.FirstOrDefault();

                // Load default settings
                SelectedDurationMinutes = _settingsService.GetValue("FocusEngine.DefaultDuration", 25);
                AutoEarnBreaks = _settingsService.GetValue("FocusEngine.EnableEarnedBreaks", true);
                EnableShield = _settingsService.GetValue("FocusEngine.EnableStrictShield", true);
                ShowFloatingTimer = _settingsService.GetValue("FocusEngine.ShowFloatingTimer", true);

                var breakRatio = _settingsService.GetValue("FocusEngine.BreakRatio", 0.2);
                SelectedBreakRatio = BreakRatios.FirstOrDefault(b => Math.Abs(b.Ratio - breakRatio) < 0.01) ?? BreakRatios.First();

                var defaultMode = _settingsService.GetValue("FocusEngine.DefaultMode", "Pomodoro");
                SelectedMode = ModeOptions.FirstOrDefault(m => m.Name == defaultMode) ?? ModeOptions.First();

                SessionTitle = _settingsService.GetValue("FocusEngine.DefaultSessionTitle", "");
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to load session data: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }

        private async Task AddSessionTaskAsync()
        {
            if (string.IsNullOrWhiteSpace(NewSessionTaskTitle)) return;

            var task = new SessionTaskViewModel
            {
                Id = Guid.NewGuid(),
                Title = NewSessionTaskTitle,
                EstimatedMinutes = NewSessionTaskEstimatedMinutes,
                SubjectId = SelectedSubject != null ? Guid.Parse(SelectedSubject.Id) : (Guid?)null
            };

            SessionTasks.Add(task);
            NewSessionTaskTitle = "";
            NewSessionTaskEstimatedMinutes = 25;

            OnPropertyChanged(nameof(EstimatedBreakMinutes));
            OnPropertyChanged(nameof(TotalTaskMinutes));
            StartSessionCommand.NotifyCanExecuteChanged();
        }

        private async Task RemoveSessionTaskAsync(SessionTaskViewModel task)
        {
            if (task == null) return;

            SessionTasks.Remove(task);
            OnPropertyChanged(nameof(EstimatedBreakMinutes));
            OnPropertyChanged(nameof(TotalTaskMinutes));
            StartSessionCommand.NotifyCanExecuteChanged();
        }

        private async Task AddFromTaskListAsync()
        {
            // TODO: Show task selection dialog
            var tasks = await _taskService.GetByStatusAsync(CoreModels.TaskStatus.Pending);
            // For now, just add the first few tasks
            foreach (var task in tasks.Take(3))
            {
                if (!SessionTasks.Any(t => t.Title == task.Title))
                {
                    SessionTasks.Add(new SessionTaskViewModel
                    {
                        Id = Guid.NewGuid(),
                        Title = task.Title,
                        EstimatedMinutes = task.EstimatedMinutes,
                        SubjectId = task.SubjectId.HasValue ? Guid.Parse(task.SubjectId.Value.ToString()) : (Guid?)null,
                        SourceTaskId = Guid.Parse(task.Id)
                    });
                }
            }
            OnPropertyChanged(nameof(TotalTaskMinutes));
            StartSessionCommand.NotifyCanExecuteChanged();
        }

        private async Task ApplyPresetAsync(SessionPresetViewModel preset)
        {
            if (preset == null) return;

            SelectedMode = ModeOptions.FirstOrDefault(m => m.Name == preset.Mode) ?? SelectedMode;
            SelectedDurationMinutes = preset.DurationMinutes;
            AutoEarnBreaks = preset.AutoEarnBreaks;
            EnableShield = preset.EnableShield;
            SelectedBreakRatio = BreakRatios.FirstOrDefault(b => Math.Abs(b.Ratio - preset.BreakRatio) < 0.01) ?? SelectedBreakRatio;

            OnPropertyChanged(nameof(EstimatedBreakMinutes));
            StartSessionCommand.NotifyCanExecuteChanged();
        }

        private bool CanStartSession()
        {
            return SelectedSubject != null && SelectedDurationMinutes > 0;
        }

        private async Task StartSessionAsync()
        {
            if (!CanStartSession()) return;

            IsLoading = true;
            try
            {
                var session = new CoreModels.FocusSession
                {
                    Id = Guid.NewGuid(),
                    SubjectId = long.Parse(SelectedSubject.Id),
                    Status = CoreModels.SessionStatus.Active,
                    Mode = SelectedMode.Value,
                    StartedAt = DateTime.Now,
                    PlannedDurationMinutes = SelectedDurationMinutes,
                    TotalFocusMinutes = SelectedDurationMinutes,
                    TotalBreakMinutes = (int)Math.Round(SelectedDurationMinutes * (SelectedBreakRatio?.Ratio ?? 0.2)),
                    CompletedPomodoros = 0,
                    Phases = new List<CoreModels.FocusSessionPhase>(),
                    Tasks = SessionTasks.Select(t => new CoreModels.FocusSessionTask
                    {
                        Id = t.Id.ToString(),
                        Title = t.Title,
                        EstimatedMinutes = t.EstimatedMinutes,
                        SubjectId = t.SubjectId.HasValue ? (long)(t.SubjectId.Value.GetHashCode() & 0x7FFFFFFF) : 0L,
                        IsCompleted = false,
                        Priority = CoreModels.TaskPriority.Medium,
                        Origin = CoreModels.TaskOrigin.USER_MANUAL
                    }).ToList()
                };

                await _focusSessionService.StartSessionAsync(session);

                // Navigate to focus view
                _navigationService.NavigateTo("Focus");
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to start session: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }

        partial void OnSelectedDurationMinutesChanged(int value)
        {
            OnPropertyChanged(nameof(EstimatedBreakMinutes));
        }

        partial void OnAutoEarnBreaksChanged(bool value)
        {
            OnPropertyChanged(nameof(EstimatedBreakMinutes));
        }

        partial void OnSelectedBreakRatioChanged(BreakRatioOption value)
        {
            OnPropertyChanged(nameof(EstimatedBreakMinutes));
        }

        partial void OnSessionTasksChanged(ObservableCollection<SessionTaskViewModel> value)
        {
            OnPropertyChanged(nameof(TotalTaskMinutes));
            StartSessionCommand.NotifyCanExecuteChanged();
        }
    }

    // Supporting ViewModels
    public class SessionPresetViewModel : ObservableObject
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Mode { get; set; } = "";
        public int DurationMinutes { get; set; }
        public double BreakRatio { get; set; }
        public bool AutoEarnBreaks { get; set; }
        public bool EnableShield { get; set; }
        public string Icon { get; set; } = "";
    }

    public class ModeOption : ObservableObject
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public CoreModels.SessionMode Value { get; set; }
    }

    public class BreakRatioOption : ObservableObject
    {
        public string Name { get; set; } = "";
        public double Ratio { get; set; }
        public string Description { get; set; } = "";
    }

    public class AmbientSoundOption : ObservableObject
    {
        public string Name { get; set; } = "";
        public string FileName { get; set; } = "";
        public string Description { get; set; } = "";
    }

    public class SessionTaskViewModel : ObservableObject
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = "";
        public int EstimatedMinutes { get; set; }
        public Guid? SubjectId { get; set; }
        public Guid? SourceTaskId { get; set; }
    }