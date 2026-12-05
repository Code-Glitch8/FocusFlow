using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.Defaults;
using LiveChartsCore.Measure;
using LiveChartsCore.Kernel.Sketches;
using SkiaSharp;
using SkiaSharp.Views.Desktop;

namespace FocusFlow.Desktop.ViewModels;

using Microsoft.Extensions.Logging;

public partial class StatisticsViewModel : BaseViewModel
    {
        private readonly IStudyStatsService _statsService;
        private readonly ISubjectService _subjectService;

        [ObservableProperty]
        private string _mainChartTitle = "Focus Time Over Time";

        [ObservableProperty]
        private ObservableCollection<TimeRangeOption> _timeRanges = new();

        [ObservableProperty]
        private TimeRangeOption _selectedTimeRange;

        [ObservableProperty]
        private ObservableCollection<ChartTypeOption> _chartTypes = new();

        [ObservableProperty]
        private ChartTypeOption _selectedChartType;

        [ObservableProperty]
        private ObservableCollection<KpiCardViewModel> _kpiCards = new();

        [ObservableProperty]
        private int _currentStreak;

        [ObservableProperty]
        private int _longestStreak;

        [ObservableProperty]
        private DateTime _lastActiveDate;

        [ObservableProperty]
        private ObservableCollection<SubjectStatViewModel> _subjectStats = new();

        [ObservableProperty]
        private ObservableCollection<WeeklySummaryItemViewModel> _weeklySummary = new();

        // Chart Series
        [ObservableProperty]
        private ISeries[] _focusTimeSeries = Array.Empty<ISeries>();

        [ObservableProperty]
        private Axis[] _focusTimeXAxes = Array.Empty<Axis>();

        [ObservableProperty]
        private Axis[] _focusTimeYAxes = Array.Empty<Axis>();

        [ObservableProperty]
        private ISeries[] _subjectSeries = Array.Empty<ISeries>();

        [ObservableProperty]
        private Axis[] _subjectXAxes = Array.Empty<Axis>();

        [ObservableProperty]
        private Axis[] _subjectYAxes = Array.Empty<Axis>();

        [ObservableProperty]
        private ISeries[] _distributionSeries = Array.Empty<ISeries>();

        [ObservableProperty]
        private ISeries[] _heatmapSeries = Array.Empty<ISeries>();

        [ObservableProperty]
        private Axis[] _heatmapXAxes = Array.Empty<Axis>();

        [ObservableProperty]
        private Axis[] _heatmapYAxes = Array.Empty<Axis>();

        public IAsyncRelayCommand LoadStatisticsCommand { get; }
        public IAsyncRelayCommand RefreshCommand { get; }
        public IAsyncRelayCommand ExportDataCommand { get; }

        public StatisticsViewModel(IStudyStatsService statsService, ISubjectService subjectService, ILogger<StatisticsViewModel> logger) : base(logger)
        {
            _statsService = statsService;
            _subjectService = subjectService;

            InitializeOptions();
            LoadStatisticsCommand = new AsyncRelayCommand(LoadStatisticsAsync);
            RefreshCommand = new AsyncRelayCommand(RefreshAsync);
            ExportDataCommand = new AsyncRelayCommand(ExportDataAsync);

            _ = LoadStatisticsAsync();
        }

        private void InitializeOptions()
        {
            TimeRanges = new ObservableCollection<TimeRangeOption>
            {
                new TimeRangeOption { Name = "Today", Days = 1 },
                new TimeRangeOption { Name = "This Week", Days = 7 },
                new TimeRangeOption { Name = "This Month", Days = 30 },
                new TimeRangeOption { Name = "Last 3 Months", Days = 90 },
                new TimeRangeOption { Name = "This Year", Days = 365 },
                new TimeRangeOption { Name = "All Time", Days = int.MaxValue }
            };
            SelectedTimeRange = TimeRanges[1]; // This Week

            ChartTypes = new ObservableCollection<ChartTypeOption>
            {
                new ChartTypeOption { Name = "Focus Time Over Time", Value = ChartType.FocusTime },
                new ChartTypeOption { Name = "Sessions by Subject", Value = ChartType.SubjectBreakdown },
                new ChartTypeOption { Name = "Time Distribution", Value = ChartType.TimeDistribution },
                new ChartTypeOption { Name = "Activity Heatmap", Value = ChartType.Heatmap }
            };
            SelectedChartType = ChartTypes[0];
        }

        private async Task LoadStatisticsAsync()
        {
            IsBusy = true;
            BusyMessage = "Loading statistics...";
            try
            {
                var endDate = DateTime.Now;
                var startDate = SelectedTimeRange.Days == int.MaxValue
                    ? DateTime.MinValue
                    : endDate.AddDays(-SelectedTimeRange.Days);

                var stats = await _statsService.GetStatisticsAsync(startDate, endDate);

                UpdateKpiCards(stats);
                CurrentStreak = stats.CurrentStreak;
                LongestStreak = stats.LongestStreak;
                LastActiveDate = stats.LastActiveDate;

                await LoadSubjectStatsAsync(startDate, endDate);
                await LoadWeeklySummaryAsync();
                UpdateCharts(stats);
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to load statistics: {ex.Message}";
            }
            finally
            {
                IsBusy = false;
                BusyMessage = null;
            }
        }

        private async Task LoadSubjectStatsAsync(DateTime startDate, DateTime endDate)
        {
            var subjects = await _subjectService.GetAllAsync();

            SubjectStats.Clear();
            foreach (var subject in subjects)
            {
                var stat = await _statsService.GetSubjectStatisticsAsync(new Guid(subject.Id.ToString()), startDate, endDate);
                SubjectStats.Add(new SubjectStatViewModel
                {
                    SubjectId = new Guid(subject.Id.ToString()),
                    SubjectName = subject.Name,
                    Color = subject.Color,
                    Icon = subject.Icon,
                    Sessions = stat?.Sessions ?? 0,
                    FocusMinutes = stat?.TotalFocusMinutes ?? 0,
                    BreakMinutes = stat?.TotalBreakMinutes ?? 0,
                    AverageSessionLength = stat?.AverageSessionLength ?? 0,
                    Progress = stat?.ProgressPercent ?? 0
                });
            }
        }

        private async Task LoadWeeklySummaryAsync()
        {
            var endDate = DateTime.Now.Date;
            var startDate = endDate.AddDays(-6);

            var dailyStats = await _statsService.GetDailyStatisticsAsync(startDate, endDate);

            WeeklySummary.Clear();
            for (int i = 0; i < 7; i++)
            {
                var date = startDate.AddDays(i);
                var stat = dailyStats.FirstOrDefault(s => s.Date.Date == date.Date);

                WeeklySummary.Add(new WeeklySummaryItemViewModel
                {
                    Date = date,
                    DayName = date.ToString("ddd"),
                    FocusMinutes = stat?.TotalFocusMinutes ?? 0,
                    Sessions = stat?.SessionsCompleted ?? 0,
                    Color = GetDayColor(stat?.TotalFocusMinutes ?? 0)
                });
            }
        }

        private SKColor GetDayColor(int focusMinutes)
        {
            if (focusMinutes == 0) return SKColors.Gray;
            if (focusMinutes < 30) return SKColor.Parse("#4CAF50"); // Green
            if (focusMinutes < 60) return SKColor.Parse("#2196F3"); // Blue
            if (focusMinutes < 120) return SKColor.Parse("#FF9800"); // Orange
            return SKColor.Parse("#F44336"); // Red
        }

        private void UpdateKpiCards(StudyStatistics stats)
        {
            KpiCards.Clear();
            KpiCards.Add(new KpiCardViewModel
            {
                Icon = "Timer",
                IconBackground = SKColor.Parse("#E3F2FD"),
                IconForeground = SKColor.Parse("#1976D2"),
                Value = FormatMinutes(stats.TotalFocusMinutes),
                Label = "Total Focus Time",
                Trend = $"+{stats.FocusTimeChangePercent:F1}%",
                TrendColor = stats.FocusTimeChangePercent >= 0 ? SKColor.Parse("#4CAF50") : SKColor.Parse("#F44336")
            });
            KpiCards.Add(new KpiCardViewModel
            {
                Icon = "CheckCircle",
                IconBackground = SKColor.Parse("#E8F5E9"),
                IconForeground = SKColor.Parse("#388E3C"),
                Value = stats.SessionsCompleted.ToString(),
                Label = "Sessions Completed",
                Trend = $"+{stats.SessionsChangePercent:F1}%",
                TrendColor = stats.SessionsChangePercent >= 0 ? SKColor.Parse("#4CAF50") : SKColor.Parse("#F44336")
            });
            KpiCards.Add(new KpiCardViewModel
            {
                Icon = "Target",
                IconBackground = SKColor.Parse("#FFF3E0"),
                IconForeground = SKColor.Parse("#F57C00"),
                Value = stats.TasksCompleted.ToString(),
                Label = "Tasks Completed",
                Trend = $"+{stats.TasksChangePercent:F1}%",
                TrendColor = stats.TasksChangePercent >= 0 ? SKColor.Parse("#4CAF50") : SKColor.Parse("#F44336")
            });
            KpiCards.Add(new KpiCardViewModel
            {
                Icon = "Coffee",
                IconBackground = SKColor.Parse("#FCE4EC"),
                IconForeground = SKColor.Parse("#C2185B"),
                Value = FormatMinutes(stats.TotalBreakMinutes),
                Label = "Break Time Earned",
                Trend = $"+{stats.BreakTimeChangePercent:F1}%",
                TrendColor = stats.BreakTimeChangePercent >= 0 ? SKColor.Parse("#4CAF50") : SKColor.Parse("#F44336")
            });
            KpiCards.Add(new KpiCardViewModel
            {
                Icon = "ChartLine",
                IconBackground = SKColor.Parse("#F3E5F5"),
                IconForeground = SKColor.Parse("#7B1FA2"),
                Value = stats.AverageSessionLength.ToString("F0"),
                Label = "Avg Session (min)",
                Trend = $"{stats.AvgSessionChangePercent:+0.0;-0.0}%",
                TrendColor = stats.AvgSessionChangePercent >= 0 ? SKColor.Parse("#4CAF50") : SKColor.Parse("#F44336")
            });
            KpiCards.Add(new KpiCardViewModel
            {
                Icon = "Fire",
                IconBackground = SKColor.Parse("#FFF8E1"),
                IconForeground = SKColor.Parse("#FBC02D"),
                Value = stats.CurrentStreak.ToString(),
                Label = "Current Streak",
                Trend = stats.LongestStreak > stats.CurrentStreak ? $"Best: {stats.LongestStreak}" : "New Record!",
                TrendColor = SKColor.Parse("#FBC02D")
            });
        }

        private void UpdateCharts(StudyStatistics stats)
        {
            UpdateMainChartTitle();

            switch (SelectedChartType.Value)
            {
                case ChartType.FocusTime:
                    BuildFocusTimeChart(stats.DailyFocusMinutes);
                    break;
                case ChartType.SubjectBreakdown:
                    BuildSubjectBreakdownChart();
                    break;
                case ChartType.TimeDistribution:
                    BuildTimeDistributionChart(stats);
                    break;
                case ChartType.Heatmap:
                    BuildHeatmapChart(stats.DailyFocusMinutes);
                    break;
            }
        }

        private void UpdateMainChartTitle()
        {
            MainChartTitle = SelectedChartType switch
            {
                var ct when ct.Value == ChartType.FocusTime => $"Focus Time - {SelectedTimeRange.Name}",
                var ct when ct.Value == ChartType.SubjectBreakdown => "Sessions by Subject",
                var ct when ct.Value == ChartType.TimeDistribution => "Time Distribution",
                var ct when ct.Value == ChartType.Heatmap => "Activity Heatmap",
                _ => "Statistics"
            };
        }

        private void BuildFocusTimeChart(Dictionary<DateTime, int> dailyFocusMinutes)
        {
            var values = dailyFocusMinutes
                .OrderBy(kvp => kvp.Key)
                .Select(kvp => new DateTimePoint(kvp.Key, kvp.Value))
                .ToArray();

            FocusTimeSeries = new ISeries[]
            {
                new LineSeries<DateTimePoint>
                {
                    Values = values,
                    Fill = null,
                    Stroke = new SolidColorPaint(SKColor.Parse("#1976D2"), 3),
                    GeometrySize = 8,
                    GeometryFill = new SolidColorPaint(SKColor.Parse("#1976D2")),
                    GeometryStroke = new SolidColorPaint(SKColors.White, 2),
                    LineSmoothness = 0.3
                }
            };

            FocusTimeXAxes = new Axis[]
            {
                new Axis
                {
                    Labeler = value => new DateTime((long)value).ToString("MMM dd"),
                    LabelsRotation = 15,
                    TextSize = 11,
                    TicksPaint = new SolidColorPaint(SKColors.Gray),
                    SeparatorsPaint = new SolidColorPaint(SKColor.Parse("#E0E0E0"))
                }
            };

            FocusTimeYAxes = new Axis[]
            {
                new Axis
                {
                    Labeler = value => $"{value} min",
                    TextSize = 11,
                    TicksPaint = new SolidColorPaint(SKColors.Gray),
                    SeparatorsPaint = new SolidColorPaint(SKColor.Parse("#E0E0E0")),
                    MinLimit = 0
                }
            };
        }

        private void BuildSubjectBreakdownChart()
        {
            var subjectData = SubjectStats
                .Where(s => s.Sessions > 0)
                .OrderByDescending(s => s.Sessions)
                .ToArray();

            SubjectSeries = new ISeries[]
            {
                new ColumnSeries<SubjectStatViewModel>
                {
                    Values = subjectData,
                    Mapping = (model, index) => new Coordinate((float)model.Sessions),
                    Fill = new SolidColorPaint(SKColor.Parse("#1976D2")),
                    Stroke = null,
                    MaxBarWidth = 40,
                    IgnoresBarPosition = true
                }
            };

            SubjectXAxes = new Axis[]
            {
                new Axis
                {
                    Labels = subjectData.Select(s => s.SubjectName).ToArray(),
                    LabelsRotation = 15,
                    TextSize = 11,
                    TicksPaint = new SolidColorPaint(SKColors.Gray),
                    SeparatorsPaint = new SolidColorPaint(SKColor.Parse("#E0E0E0"))
                }
            };

            SubjectYAxes = new Axis[]
            {
                new Axis
                {
                    Labeler = value => value.ToString("N0"),
                    TextSize = 11,
                    TicksPaint = new SolidColorPaint(SKColors.Gray),
                    SeparatorsPaint = new SolidColorPaint(SKColor.Parse("#E0E0E0")),
                    MinLimit = 0
                }
            };
        }

        private void BuildTimeDistributionChart(StudyStatistics stats)
        {
            var total = stats.TotalFocusMinutes + stats.TotalBreakMinutes;
            if (total == 0) total = 1;

            DistributionSeries = new ISeries[]
            {
                new PieSeries<double>
                {
                    Values = new double[] { stats.TotalFocusMinutes },
                    Name = "Focus Time",
                    Fill = new SolidColorPaint(SKColor.Parse("#1976D2")),
                    DataLabelsPaint = new SolidColorPaint(SKColors.White),
                    DataLabelsSize = 13,
                    DataLabelsFormatter = point => $"{(point.PrimaryValue):F0} min ({(point.PrimaryValue / total * 100):F0}%)",
                    Pushout = 4
                },
                new PieSeries<double>
                {
                    Values = new double[] { stats.TotalBreakMinutes },
                    Name = "Break Time",
                    Fill = new SolidColorPaint(SKColor.Parse("#FBC02D")),
                    DataLabelsPaint = new SolidColorPaint(SKColors.White),
                    DataLabelsSize = 13,
                    DataLabelsFormatter = point => $"{(point.PrimaryValue):F0} min ({(point.PrimaryValue / total * 100):F0}%)",
                    Pushout = 4
                }
            };
        }

        private void BuildHeatmapChart(Dictionary<DateTime, int> dailyFocusMinutes)
        {
            var endDate = DateTime.Now.Date;
            var startDate = endDate.AddDays(-83); // ~12 weeks

            var heatmapData = new List<HeatPoint>();
            for (var date = startDate; date <= endDate; date = date.AddDays(1))
            {
                var week = (int)((date - startDate).TotalDays / 7);
                var dayOfWeek = (int)date.DayOfWeek;
                if (dayOfWeek == 0) dayOfWeek = 6; // Sunday = 6
                else dayOfWeek--; // Monday = 0

                var minutes = dailyFocusMinutes.TryGetValue(date, out var m) ? m : 0;
                heatmapData.Add(new HeatPoint(week, dayOfWeek, minutes));
            }

            var maxWeight = heatmapData.Max(h => h.Weight);
            var minWeight = heatmapData.Min(h => h.Weight);

            // Use a LinearGradientPaint for the heatmap gradient in LiveChartsCore 2.0
            var gradientPaint = new LinearGradientPaint(
                new SKColor[]
                {
                    SKColor.Parse("#E0E0E0"),
                    SKColor.Parse("#4CAF50"),
                    SKColor.Parse("#2E7D32"),
                    SKColor.Parse("#1B5E20")
                },
                new SKPoint(0, 0),
                new SKPoint(1, 1),
                new float[] { 0, 0.3f, 0.6f, 1f });

            HeatmapSeries = new ISeries[]
            {
                new HeatSeries<WeightedPoint>
                {
                    Values = heatmapData.Select(h => new WeightedPoint(h.Week, h.DayOfWeek, h.Weight)).ToArray(),
                    Paint = gradientPaint
                }
            };

            HeatmapXAxes = new Axis[]
            {
                new Axis
                {
                    Labels = Enumerable.Range(0, 12).Select(i => $"W{i+1}").ToArray(),
                    TextSize = 11,
                    TicksPaint = new SolidColorPaint(SKColors.Gray)
                }
            };

            HeatmapYAxes = new Axis[]
            {
                new Axis
                {
                    Labels = new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" },
                    TextSize = 11,
                    TicksPaint = new SolidColorPaint(SKColors.Gray)
                }
            };
        }

        private string FormatMinutes(int minutes)
        {
            if (minutes < 60) return $"{minutes}m";
            var hours = minutes / 60;
            var mins = minutes % 60;
            return mins > 0 ? $"{hours}h {mins}m" : $"{hours}h";
        }

        private async Task RefreshAsync()
        {
            await LoadStatisticsAsync();
        }

        private async Task ExportDataAsync()
        {
            // TODO: Implement CSV/JSON export
            await Task.CompletedTask;
        }

        partial void OnSelectedTimeRangeChanged(TimeRangeOption value)
        {
            if (value != null)
                _ = LoadStatisticsAsync();
        }

        partial void OnSelectedChartTypeChanged(ChartTypeOption value)
        {
            if (value != null)
                UpdateCharts(new StudyStatistics()); // Will be refreshed in LoadStatisticsAsync
        }
    }

    // Supporting classes
    public class TimeRangeOption
    {
        public string Name { get; set; } = "";
        public int Days { get; set; }
    }

    public class ChartTypeOption
    {
        public string Name { get; set; } = "";
        public ChartType Value { get; set; }
    }

    public enum ChartType
    {
        FocusTime,
        SubjectBreakdown,
        TimeDistribution,
        Heatmap
    }

    public class KpiCardViewModel : ObservableObject
    {
        public string Icon { get; set; } = "";
        public SKColor IconBackground { get; set; }
        public SKColor IconForeground { get; set; }
        public string Value { get; set; } = "";
        public string Label { get; set; } = "";
        public string Trend { get; set; } = "";
        public SKColor TrendColor { get; set; }
    }

    public partial class SubjectStatViewModel : ObservableObject
    {
        public Guid SubjectId { get; set; }
        public string SubjectName { get; set; } = "";
        public string Color { get; set; } = "";
        public string Icon { get; set; } = "";
        public int Sessions { get; set; }
        public int FocusMinutes { get; set; }
        public int BreakMinutes { get; set; }
        public double AverageSessionLength { get; set; }
        public double Progress { get; set; }
    }

    public class WeeklySummaryItemViewModel : ObservableObject
    {
        public DateTime Date { get; set; }
        public string DayName { get; set; } = "";
        public int FocusMinutes { get; set; }
        public int Sessions { get; set; }
        public SKColor Color { get; set; }
    }

    public class HeatPoint
    {
        public int Week { get; set; }
        public int DayOfWeek { get; set; }
        public int Weight { get; set; }

        public HeatPoint(int week, int dayOfWeek, int weight)
        {
            Week = week;
            DayOfWeek = dayOfWeek;
            Weight = weight;
        }
    }