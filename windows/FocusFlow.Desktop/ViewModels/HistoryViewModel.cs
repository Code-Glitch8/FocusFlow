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

public partial class HistoryViewModel : BaseViewModel
    {
        private readonly IFocusSessionService _focusSessionService;
        private readonly ISubjectService _subjectService;
        private readonly IStudyStatsService _statsService;

        #region Filters

        [ObservableProperty]
        private ObservableCollection<FilterOption> _filterOptions = new();

        [ObservableProperty]
        private FilterOption _selectedFilter;

        [ObservableProperty]
        private ObservableCollection<SubjectViewModel> _subjects = new();

        [ObservableProperty]
        private SubjectViewModel _selectedSubjectFilter;

        [ObservableProperty]
        private DateTime _startDate = DateTime.Now.AddDays(-30);

        [ObservableProperty]
        private DateTime _endDate = DateTime.Now;

        [ObservableProperty]
        private ObservableCollection<SortOption> _sortOptions = new();

        [ObservableProperty]
        private SortOption _selectedSort;

        [ObservableProperty]
        private string _searchText = "";

        #endregion

        #region Sessions

        [ObservableProperty]
        private ObservableCollection<SessionHistoryItemViewModel> _sessions = new();

        [ObservableProperty]
        private ObservableCollection<SessionHistoryItemViewModel> _filteredSessions = new();

        [ObservableProperty]
        private SessionHistoryItemViewModel _selectedSession;

        [ObservableProperty]
        private bool _isGrouped = true;

        [ObservableProperty]
        private string _groupBy = "Date";

        [ObservableProperty]
        private ObservableCollection<string> _groupByOptions = new() { "Date", "Subject", "Mode", "Duration" };

        #endregion

        #region Stats Summary

        [ObservableProperty]
        private int _totalSessions;

        [ObservableProperty]
        private int _totalFocusMinutes;

        [ObservableProperty]
        private int _totalBreakMinutes;

        [ObservableProperty]
        private double _averageEfficiency;

        [ObservableProperty]
        private int _completedTasks;

        #endregion

        public IAsyncRelayCommand LoadHistoryCommand { get; }
        public IAsyncRelayCommand RefreshCommand { get; }
        public IAsyncRelayCommand ExportCommand { get; }
        public IAsyncRelayCommand ViewSessionCommand { get; }
        public IAsyncRelayCommand DeleteSessionCommand { get; }
        public IAsyncRelayCommand ClearFiltersCommand { get; }

        public HistoryViewModel(
            IFocusSessionService focusSessionService,
            ISubjectService subjectService,
            IStudyStatsService statsService,
            ILogger<HistoryViewModel> logger) : base(logger)
        {
            _focusSessionService = focusSessionService;
            _subjectService = subjectService;
            _statsService = statsService;

            InitializeFilters();
            InitializeSortOptions();

            LoadHistoryCommand = new AsyncRelayCommand(LoadHistoryAsync);
            RefreshCommand = new AsyncRelayCommand(RefreshAsync);
            ExportCommand = new AsyncRelayCommand(ExportAsync);
            ViewSessionCommand = new AsyncRelayCommand<SessionHistoryItemViewModel>(ViewSessionAsync);
            DeleteSessionCommand = new AsyncRelayCommand<SessionHistoryItemViewModel>(DeleteSessionAsync);
            ClearFiltersCommand = new AsyncRelayCommand(ClearFiltersAsync);

            _ = LoadHistoryAsync();
        }

        private void InitializeFilters()
        {
            FilterOptions = new ObservableCollection<FilterOption>
            {
                new FilterOption { Name = "All", Value = HistoryFilter.All },
                new FilterOption { Name = "Completed", Value = HistoryFilter.Completed },
                new FilterOption { Name = "Cancelled", Value = HistoryFilter.Cancelled },
                new FilterOption { Name = "This Week", Value = HistoryFilter.ThisWeek },
                new FilterOption { Name = "This Month", Value = HistoryFilter.ThisMonth },
                new FilterOption { Name = "Custom Range", Value = HistoryFilter.Custom }
            };
            SelectedFilter = FilterOptions.FirstOrDefault(f => f.Value == HistoryFilter.All);
        }

        private void InitializeSortOptions()
        {
            SortOptions = new ObservableCollection<SortOption>
            {
                new SortOption { Name = "Newest First", Property = "StartedAt", Ascending = false },
                new SortOption { Name = "Oldest First", Property = "StartedAt", Ascending = true },
                new SortOption { Name = "Longest Duration", Property = "TotalDuration", Ascending = false },
                new SortOption { Name = "Shortest Duration", Property = "TotalDuration", Ascending = true },
                new SortOption { Name = "Most Focus Time", Property = "FocusDuration", Ascending = false },
                new SortOption { Name = "Highest Efficiency", Property = "Efficiency", Ascending = false },
                new SortOption { Name = "Subject A-Z", Property = "SubjectName", Ascending = true }
            };
            SelectedSort = SortOptions.FirstOrDefault(s => s.Name == "Newest First");
        }

        private async Task LoadHistoryAsync()
        {
            IsBusy = true;
            try
            {
                // Load subjects for filter
                var subjects = await _subjectService.GetAllAsync();
                Subjects.Clear();
                Subjects.Add(new SubjectViewModel { Id = "", Name = "All Subjects", Color = "#757575", Icon = "📚" });
                foreach (var subject in subjects.Where(s => s.IsBuiltIn))
                {
                    Subjects.Add(new SubjectViewModel
                    {
                        Id = subject.Id.ToString(),
                        Name = subject.Name,
                        Color = subject.Color,
                        Icon = subject.Icon
                    });
                }
                SelectedSubjectFilter = Subjects.First();

                // Load sessions
                var sessions = await _focusSessionService.GetSessionsAsync(StartDate, EndDate);
                Sessions.Clear();
                foreach (var session in sessions)
                {
                    var totalDuration = session.EndedAt.HasValue ? session.EndedAt.Value - session.StartedAt : DateTime.Now - session.StartedAt;
                    Sessions.Add(new SessionHistoryItemViewModel
                    {
                        Id = session.Id,
                        Title = session.Title,
                        SubjectName = session.Subject?.Name ?? "Unknown",
                        SubjectColor = session.Subject?.Color ?? "#757575",
                        SubjectIcon = session.Subject?.Icon ?? "📚",
                        Mode = session.Mode,
                        StartedAt = session.StartedAt,
                        EndedAt = session.EndedAt,
                        TotalDuration = totalDuration,
                        FocusDuration = TimeSpan.FromMinutes(session.TotalFocusMinutes),
                        BreakDuration = TimeSpan.FromMinutes(session.TotalBreakMinutes),
                        CompletedPomodoros = session.CompletedPomodoros,
                        Status = session.Status,
                        Efficiency = totalDuration > TimeSpan.Zero
                            ? (int)Math.Round((double)session.TotalFocusMinutes / totalDuration.TotalMinutes * 100)
                            : 0,
                        TaskCount = session.Tasks?.Count ?? 0,
                        CompletedTasks = session.Tasks?.Count(t => t.IsCompleted) ?? 0,
                        Interruptions = session.InterruptionCount,
                        Mood = session.Mood,
                        HasNotes = !string.IsNullOrWhiteSpace(session.Notes)
                    });
                }

                ApplyFilters();
                UpdateStats();
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to load history: {ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void ApplyFilters()
        {
            var filtered = Sessions.AsEnumerable();

            // Filter by status
            if (SelectedFilter != null)
            {
                filtered = SelectedFilter.Value switch
                {
                    HistoryFilter.Completed => filtered.Where(s => s.Status == SessionStatus.Completed),
                    HistoryFilter.Cancelled => filtered.Where(s => s.Status == SessionStatus.Cancelled),
                    HistoryFilter.ThisWeek => filtered.Where(s => s.StartedAt >= DateTime.Now.AddDays(-7)),
                    HistoryFilter.ThisMonth => filtered.Where(s => s.StartedAt >= DateTime.Now.AddDays(-30)),
                    HistoryFilter.Custom => filtered.Where(s => s.StartedAt >= StartDate && s.StartedAt <= EndDate),
                    _ => filtered
                };
            }

            // Filter by subject
            if (SelectedSubjectFilter != null && !string.IsNullOrEmpty(SelectedSubjectFilter.Id))
            {
                filtered = filtered.Where(s => s.SubjectName == SelectedSubjectFilter.Name);
            }

            // Search text
            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                var search = SearchText.ToLower();
                filtered = filtered.Where(s =>
                    s.Title.ToLower().Contains(search) ||
                    s.SubjectName.ToLower().Contains(search) ||
                    s.Mood?.ToLower().Contains(search) == true);
            }

            // Sort
            if (SelectedSort != null)
            {
                filtered = SelectedSort.Ascending
                    ? filtered.OrderBy(s => GetPropertyValue(s, SelectedSort.Property))
                    : filtered.OrderByDescending(s => GetPropertyValue(s, SelectedSort.Property));
            }

            FilteredSessions = new ObservableCollection<SessionHistoryItemViewModel>(filtered);
            UpdateStats();
        }

        private object GetPropertyValue(SessionHistoryItemViewModel item, string propertyName)
        {
            return propertyName switch
            {
                "StartedAt" => item.StartedAt,
                "TotalDuration" => item.TotalDuration,
                "FocusDuration" => item.FocusDuration,
                "Efficiency" => item.Efficiency,
                "SubjectName" => item.SubjectName,
                _ => item.StartedAt
            };
        }

        private void UpdateStats()
        {
            TotalSessions = FilteredSessions.Count;
            TotalFocusMinutes = FilteredSessions.Sum(s => (int)s.FocusDuration.TotalMinutes);
            TotalBreakMinutes = FilteredSessions.Sum(s => (int)s.BreakDuration.TotalMinutes);
            AverageEfficiency = FilteredSessions.Any() ? FilteredSessions.Average(s => s.Efficiency) : 0;
            CompletedTasks = FilteredSessions.Sum(s => s.CompletedTasks);
        }

        private async Task RefreshAsync()
        {
            await LoadHistoryAsync();
        }

        private async Task ExportAsync()
        {
            // TODO: Export to CSV/JSON
            await Task.CompletedTask;
        }

        private async Task ViewSessionAsync(SessionHistoryItemViewModel session)
        {
            if (session == null) return;
            SelectedSession = session;
            // TODO: Navigate to session summary view with session.Id
        }

        private async Task DeleteSessionAsync(SessionHistoryItemViewModel session)
        {
            if (session == null) return;
            // TODO: Show confirmation dialog
            try
            {
                await _focusSessionService.DeleteAsync(session.Id.ToString());
                Sessions.Remove(session);
                FilteredSessions.Remove(session);
                UpdateStats();
                SuccessMessage = "Session deleted.";
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to delete session: {ex.Message}";
            }
        }

        private async Task ClearFiltersAsync()
        {
            SelectedFilter = FilterOptions.FirstOrDefault(f => f.Value == HistoryFilter.All);
            SelectedSubjectFilter = Subjects.First();
            StartDate = DateTime.Now.AddDays(-30);
            EndDate = DateTime.Now;
            SearchText = "";
            SelectedSort = SortOptions.FirstOrDefault(s => s.Name == "Newest First");
            ApplyFilters();
        }

        partial void OnSelectedFilterChanged(FilterOption value)
        {
            if (value != null) ApplyFilters();
        }

        partial void OnSelectedSubjectFilterChanged(SubjectViewModel value)
        {
            if (value != null) ApplyFilters();
        }

        partial void OnStartDateChanged(DateTime value)
        {
            if (SelectedFilter?.Value == HistoryFilter.Custom) ApplyFilters();
        }

        partial void OnEndDateChanged(DateTime value)
        {
            if (SelectedFilter?.Value == HistoryFilter.Custom) ApplyFilters();
        }

        partial void OnSearchTextChanged(string value)
        {
            ApplyFilters();
        }

        partial void OnSelectedSortChanged(SortOption value)
        {
            if (value != null) ApplyFilters();
        }

        partial void OnIsGroupedChanged(bool value)
        {
            // Regroup
        }

        partial void OnGroupByChanged(string value)
        {
            // Regroup
        }
    }

    // Supporting classes
    public class FilterOption : ObservableObject
    {
        public string Name { get; set; } = "";
        public HistoryFilter Value { get; set; }
    }

    public enum HistoryFilter
    {
        All,
        Completed,
        Cancelled,
        ThisWeek,
        ThisMonth,
        Custom
    }

    public class SortOption : ObservableObject
    {
        public string Name { get; set; } = "";
        public string Property { get; set; } = "";
        public bool Ascending { get; set; }
    }

    public class SessionHistoryItemViewModel : ObservableObject
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = "";
        public string SubjectName { get; set; } = "";
        public string SubjectColor { get; set; } = "";
        public string SubjectIcon { get; set; } = "";
        public SessionMode Mode { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime? EndedAt { get; set; }
        public TimeSpan TotalDuration { get; set; }
        public TimeSpan FocusDuration { get; set; }
        public TimeSpan BreakDuration { get; set; }
        public int CompletedPomodoros { get; set; }
        public SessionStatus Status { get; set; }
        public int Efficiency { get; set; }
        public int TaskCount { get; set; }
        public int CompletedTasks { get; set; }
        public int Interruptions { get; set; }
        public string Mood { get; set; } = "";
        public bool HasNotes { get; set; }

        public string DurationString => TotalDuration.TotalHours >= 1
            ? $"{(int)TotalDuration.TotalHours}h {TotalDuration.Minutes}m"
            : $"{TotalDuration.Minutes}m";

        public string FocusString => FocusDuration.TotalHours >= 1
            ? $"{(int)FocusDuration.TotalHours}h {FocusDuration.Minutes}m"
            : $"{FocusDuration.Minutes}m";

        public string StatusColor => Status switch
        {
            SessionStatus.Completed => "#388E3C",
            SessionStatus.Cancelled => "#D32F2F",
            SessionStatus.Active => "#1976D2",
            SessionStatus.Paused => "#F57C00",
            _ => "#757575"
        };

        public string ModeIcon => Mode switch
        {
            SessionMode.Pomodoro => "Timer",
            SessionMode.OpenEnded => "Infinity",
            SessionMode.Custom => "Settings",
            SessionMode.Flow => "Wave",
            _ => "Help"
        };
    }