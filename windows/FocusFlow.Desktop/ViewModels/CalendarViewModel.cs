namespace FocusFlow.Desktop.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CoreModels = FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;
using FocusFlow.Infrastructure.Repositories;
using Svc = FocusFlow.Desktop.Services;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Globalization;

public partial class CalendarViewModel : BaseViewModel
{
    private readonly INavigationService _navigationService;
    private readonly Svc.ISessionRepository _sessionRepository;
    private readonly Svc.ICalendarEventRepository _eventRepository;
    private readonly Svc.IStudyCalendarEngine _calendarEngine;
    private readonly Svc.IDialogService _dialogService;
    private readonly ILogger<CalendarViewModel> _logger;

    [ObservableProperty]
    private DateTime _currentMonth = DateTime.Today;

    [ObservableProperty]
    private ObservableCollection<CalendarDayViewModel> _calendarDays = new();

    [ObservableProperty]
    private ObservableCollection<CalendarEventViewModel> _eventsForSelectedDay = new();

    [ObservableProperty]
    private CalendarDayViewModel? _selectedDay;

    [ObservableProperty]
    private ObservableCollection<RecurringScheduleViewModel> _recurringSchedules = new();

    [ObservableProperty]
    private ObservableCollection<HolidayViewModel> _holidays = new();

    [ObservableProperty]
    private CalendarViewMode _viewMode = CalendarViewMode.Month;

    [ObservableProperty]
    private bool _showIndianHolidays = true;

    [ObservableProperty]
    private bool _showRecurringClasses = true;

    [ObservableProperty]
    private bool _showSessions = true;

    public CalendarViewModel(
        INavigationService navigationService,
        Svc.ISessionRepository sessionRepository,
        Svc.ICalendarEventRepository eventRepository,
        Svc.IStudyCalendarEngine calendarEngine,
        Svc.IDialogService dialogService,
        ILogger<CalendarViewModel> logger) : base(logger)
    {
        _navigationService = navigationService;
        _sessionRepository = sessionRepository;
        _eventRepository = eventRepository;
        _calendarEngine = calendarEngine;
        _dialogService = dialogService;
        _logger = logger;

        _ = LoadCalendarDataAsync();
    }

    private async Task LoadCalendarDataAsync()
    {
        await ExecuteAsync(async () =>
        {
            await LoadRecurringSchedulesAsync();
            await LoadHolidaysAsync();
            GenerateCalendarDays();
            await LoadEventsForMonthAsync();
        }, "Loading calendar...");
    }

    private async Task LoadRecurringSchedulesAsync()
    {
        var schedules = await _calendarEngine.GetRecurringSchedulesAsync();
        RecurringSchedules.Clear();
        foreach (var s in schedules)
        {
            // Convert List<DayOfWeek> to DaysOfWeek flags enum
            DaysOfWeek daysFlags = DaysOfWeek.None;
            if (s.DaysOfWeek != null)
            {
                foreach (var dow in s.DaysOfWeek)
                {
                    daysFlags |= (DaysOfWeek)(1 << (int)dow);
                }
            }

            RecurringSchedules.Add(new RecurringScheduleViewModel
            {
                Id = s.Id.ToString(),
                Name = s.Name,
                SubjectName = s.Type.ToString(),
                SubjectColor = s.Color ?? "#3F51B5",
                DaysOfWeek = daysFlags,
                StartTime = s.StartTime,
                EndTime = s.EndTime,
                StartDate = s.CreatedAt,
                EndDate = null,
                IsActive = s.IsEnabled,
                Location = "",
                Type = MapRecurringScheduleType(s.Type)
            });
        }
    }

    private RecurringScheduleType MapRecurringScheduleType(CoreModels.RecurringScheduleType type)
    {
        return type switch
        {
            CoreModels.RecurringScheduleType.School => RecurringScheduleType.School,
            CoreModels.RecurringScheduleType.PW => RecurringScheduleType.Coaching,
            CoreModels.RecurringScheduleType.Custom => RecurringScheduleType.SelfStudy,
            _ => RecurringScheduleType.Other
        };
    }

    private async Task LoadHolidaysAsync()
    {
        var holidays = await _calendarEngine.GetIndianHolidaysAsync(DateTime.Today.Year);
        Holidays.Clear();
        foreach (var h in holidays)
        {
            Holidays.Add(new HolidayViewModel
            {
                Date = h.Date,
                Name = h.Name,
                Type = h.IsNational ? HolidayType.National : HolidayType.Observance,
                IsGazetted = h.IsNational,
                Description = ""
            });
        }
    }

    private void GenerateCalendarDays()
    {
        CalendarDays.Clear();

        var firstDayOfMonth = new DateTime(CurrentMonth.Year, CurrentMonth.Month, 1);
        var lastDayOfMonth = firstDayOfMonth.AddMonths(1).AddDays(-1);
        var firstDayOfWeek = (int)firstDayOfMonth.DayOfWeek;
        var daysInMonth = lastDayOfMonth.Day;

        // Add leading days from previous month
        var prevMonth = firstDayOfMonth.AddDays(-firstDayOfWeek);
        for (int i = 0; i < firstDayOfWeek; i++)
        {
            var date = prevMonth.AddDays(i);
            CalendarDays.Add(CreateCalendarDay(date, true));
        }

        // Add days of current month
        for (int day = 1; day <= daysInMonth; day++)
        {
            var date = new DateTime(CurrentMonth.Year, CurrentMonth.Month, day);
            CalendarDays.Add(CreateCalendarDay(date, false));
        }

        // Add trailing days to complete the grid (6 weeks = 42 days)
        var totalDays = CalendarDays.Count;
        var remainingDays = 42 - totalDays;
        var nextMonthStart = lastDayOfMonth.AddDays(1);
        for (int i = 0; i < remainingDays; i++)
        {
            var date = nextMonthStart.AddDays(i);
            CalendarDays.Add(CreateCalendarDay(date, true));
        }
    }

    private CalendarDayViewModel CreateCalendarDay(DateTime date, bool isOtherMonth)
    {
        var dayEvents = GetEventsForDate(date);
        var dayHolidays = GetHolidaysForDate(date);
        var daySchedules = GetSchedulesForDate(date);

        return new CalendarDayViewModel
        {
            Date = date,
            DayNumber = date.Day,
            IsCurrentMonth = !isOtherMonth,
            IsToday = date.Date == DateTime.Today,
            IsSelected = date.Date == SelectedDay?.Date,
            Events = dayEvents,
            Holidays = dayHolidays,
            Schedules = daySchedules,
            HasEvents = dayEvents.Count > 0 || dayHolidays.Count > 0 || daySchedules.Count > 0
        };
    }

    private ObservableCollection<CalendarEventViewModel> GetEventsForDate(DateTime date)
    {
        // This would be populated from loaded events
        return new ObservableCollection<CalendarEventViewModel>();
    }

    private ObservableCollection<HolidayViewModel> GetHolidaysForDate(DateTime date)
    {
        if (!ShowIndianHolidays) return new ObservableCollection<HolidayViewModel>();
        return new ObservableCollection<HolidayViewModel>(Holidays.Where(h => h.Date.Date == date.Date));
    }

    private ObservableCollection<RecurringScheduleViewModel> GetSchedulesForDate(DateTime date)
    {
        if (!ShowRecurringClasses) return new ObservableCollection<RecurringScheduleViewModel>();
        var dayOfWeek = (int)date.DayOfWeek;
        return new ObservableCollection<RecurringScheduleViewModel>(RecurringSchedules
            .Where(s => s.IsActive && s.DaysOfWeek.HasFlag((DaysOfWeek)dayOfWeek) &&
                       date >= s.StartDate && (s.EndDate == null || date <= s.EndDate)));
    }

    private async Task LoadEventsForMonthAsync()
    {
        var startOfMonth = new DateTime(CurrentMonth.Year, CurrentMonth.Month, 1);
        var endOfMonth = startOfMonth.AddMonths(1).AddDays(-1);

        var events = await _eventRepository.GetByDateRangeAsync(startOfMonth, endOfMonth);
        var sessions = await _sessionRepository.GetSessionsAsync(startOfMonth, endOfMonth);

        // Update calendar days with events
        foreach (var day in CalendarDays)
        {
            var dayEvents = events.Where(e => e.StartAt.DateTime.Date == day.Date.Date).ToList();
            var daySessions = sessions.Where(s => s.StartedAt.Date == day.Date.Date).ToList();

            day.Events.Clear();
            foreach (var e in dayEvents)
            {
                day.Events.Add(new CalendarEventViewModel
                {
                    Id = e.Id,
                    Title = e.Title,
                    StartTime = e.StartAt.DateTime,
                    EndTime = e.EndAt.DateTime,
                    Color = "#3F51B5",
                    Type = MapCalendarEventType(e.Type)
                });
            }

            if (ShowSessions)
            {
                foreach (var s in daySessions)
                {
                    day.Events.Add(new CalendarEventViewModel
                    {
                        Id = s.Id.ToString(),
                        Title = s.Title,
                        StartTime = s.StartedAt,
                        EndTime = s.StartedAt + (s.ActualDuration ?? s.PlannedDuration ?? TimeSpan.Zero),
                        Color = s.Subject?.Color ?? "#3F51B5",
                        Type = CalendarEventType.Session,
                        IsCompleted = s.Status == CoreModels.SessionStatus.Completed
                    });
                }
            }

            day.HasEvents = day.Events.Count > 0 || day.Holidays.Count > 0 || day.Schedules.Count > 0;
        }
    }

    private CalendarEventType MapCalendarEventType(CoreModels.CalendarEventType type)
    {
        return type switch
        {
            CoreModels.CalendarEventType.STUDY_SESSION => CalendarEventType.Session,
            CoreModels.CalendarEventType.RECURRING_CLASS => CalendarEventType.RecurringClass,
            CoreModels.CalendarEventType.HOLIDAY => CalendarEventType.Holiday,
            CoreModels.CalendarEventType.EXAM => CalendarEventType.Event,
            CoreModels.CalendarEventType.PERSONAL => CalendarEventType.Event,
            _ => CalendarEventType.Event
        };
    }

    [RelayCommand]
    private async Task PreviousMonth()
    {
        CurrentMonth = CurrentMonth.AddMonths(-1);
        SelectedDay = null;
        GenerateCalendarDays();
        await LoadEventsForMonthAsync();
    }

    [RelayCommand]
    private async Task NextMonth()
    {
        CurrentMonth = CurrentMonth.AddMonths(1);
        SelectedDay = null;
        GenerateCalendarDays();
        await LoadEventsForMonthAsync();
    }

    [RelayCommand]
    private async Task Today()
    {
        CurrentMonth = DateTime.Today;
        GenerateCalendarDays();
        await LoadEventsForMonthAsync();
        var todayDay = CalendarDays.FirstOrDefault(d => d.Date.Date == DateTime.Today.Date);
        if (todayDay != null) SelectDay(todayDay);
    }

    [RelayCommand]
    private void SelectDay(CalendarDayViewModel day)
    {
        if (day == null) return;

        if (SelectedDay != null)
        {
            SelectedDay.IsSelected = false;
        }

        SelectedDay = day;
        day.IsSelected = true;

        // Load events for selected day
        EventsForSelectedDay.Clear();
        foreach (var e in day.Events)
        {
            EventsForSelectedDay.Add(e);
        }

        // Add holidays
        foreach (var h in day.Holidays)
        {
            EventsForSelectedDay.Add(new CalendarEventViewModel
            {
                Title = h.Name,
                StartTime = h.Date,
                EndTime = h.Date.AddHours(24),
                Color = h.IsGazetted ? "#F44336" : "#FF9800",
                Type = CalendarEventType.Holiday,
                Description = h.Description
            });
        }

        // Add schedules
        foreach (var s in day.Schedules)
        {
            EventsForSelectedDay.Add(new CalendarEventViewModel
            {
                Title = s.Name,
                StartTime = new DateTime(day.Date.Year, day.Date.Month, day.Date.Day, s.StartTime.Hours, s.StartTime.Minutes, 0),
                EndTime = new DateTime(day.Date.Year, day.Date.Month, day.Date.Day, s.EndTime.Hours, s.EndTime.Minutes, 0),
                Color = s.SubjectColor,
                Type = CalendarEventType.RecurringClass,
                Description = $"{s.SubjectName} • {s.Location}"
            });
        }
    }

    [RelayCommand]
    private async Task AddEvent()
    {
        var result = await _dialogService.ShowInputAsync("New Event", "Event title:", "Event title");
        if (!string.IsNullOrWhiteSpace(result) && SelectedDay != null)
        {
            var newEvent = new CoreModels.CalendarEvent(
                Id: Guid.NewGuid().ToString(),
                Title: result,
                StartAt: new DateTimeOffset(SelectedDay.Date),
                EndAt: new DateTimeOffset(SelectedDay.Date.AddHours(1)),
                Type: CoreModels.CalendarEventType.PERSONAL,
                SubjectId: null,
                ChapterId: null,
                RecurrenceRule: null,
                IsAllDay: false
            );
            await _eventRepository.CreateAsync(newEvent);
            await LoadEventsForMonthAsync();
            SelectDay(SelectedDay);
        }
    }

    [RelayCommand]
    private async Task AddRecurringSchedule()
    {
        // Would open a dialog for recurring schedule creation
        _navigationService.NavigateTo("Settings"); // Navigate to schedules settings
    }

    [RelayCommand]
    private void ViewModeChanged()
    {
        // Handle view mode change (Month/Week/Day)
    }

    [RelayCommand]
    private async Task ToggleHolidayVisibility()
    {
        GenerateCalendarDays();
        await LoadEventsForMonthAsync();
        if (SelectedDay != null) SelectDay(SelectedDay);
    }

    [RelayCommand]
    private async Task ToggleScheduleVisibility()
    {
        GenerateCalendarDays();
        await LoadEventsForMonthAsync();
        if (SelectedDay != null) SelectDay(SelectedDay);
    }

    [RelayCommand]
    private async Task ToggleSessionVisibility()
    {
        await LoadEventsForMonthAsync();
        if (SelectedDay != null) SelectDay(SelectedDay);
    }
}

public partial class CalendarDayViewModel : ObservableObject
{
    public DateTime Date { get; set; }
    public int DayNumber { get; set; }
    public bool IsCurrentMonth { get; set; }
    public bool IsToday { get; set; }
    public bool IsSelected { get; set; }
    public bool HasEvents { get; set; }
    public ObservableCollection<CalendarEventViewModel> Events { get; set; } = new();
    public ObservableCollection<HolidayViewModel> Holidays { get; set; } = new();
    public ObservableCollection<RecurringScheduleViewModel> Schedules { get; set; } = new();

    public string DayClasses => string.Join(" ", new[]
    {
        IsCurrentMonth ? "" : "other-month",
        IsToday ? "today" : "",
        IsSelected ? "selected" : "",
        HasEvents ? "has-events" : ""
    }.Where(s => !string.IsNullOrEmpty(s)));
}

public partial class CalendarEventViewModel : ObservableObject
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public string Color { get; set; } = "#3F51B5";
    public CalendarEventType Type { get; set; }
    public bool IsCompleted { get; set; }
    public string? Description { get; set; }

    public string TimeRange => $"{StartTime:HH:mm} - {EndTime:HH:mm}";
    public string TypeIcon => Type switch
    {
        CalendarEventType.Session => "🎯",
        CalendarEventType.RecurringClass => "📚",
        CalendarEventType.Holiday => "🎉",
        _ => "📅"
    };
}

public partial class RecurringScheduleViewModel : ObservableObject
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string SubjectName { get; set; } = "";
    public string SubjectColor { get; set; } = "#3F51B5";
    public DaysOfWeek DaysOfWeek { get; set; }
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public bool IsActive { get; set; }
    public string Location { get; set; } = "";
    public RecurringScheduleType Type { get; set; }

    public string DaysText
    {
        get
        {
            var days = new List<string>();
            if (DaysOfWeek.HasFlag(DaysOfWeek.Monday)) days.Add("Mon");
            if (DaysOfWeek.HasFlag(DaysOfWeek.Tuesday)) days.Add("Tue");
            if (DaysOfWeek.HasFlag(DaysOfWeek.Wednesday)) days.Add("Wed");
            if (DaysOfWeek.HasFlag(DaysOfWeek.Thursday)) days.Add("Thu");
            if (DaysOfWeek.HasFlag(DaysOfWeek.Friday)) days.Add("Fri");
            if (DaysOfWeek.HasFlag(DaysOfWeek.Saturday)) days.Add("Sat");
            if (DaysOfWeek.HasFlag(DaysOfWeek.Sunday)) days.Add("Sun");
            return string.Join(", ", days);
        }
    }
}

public partial class HolidayViewModel : ObservableObject
{
    public DateTime Date { get; set; }
    public string Name { get; set; } = "";
    public HolidayType Type { get; set; }
    public bool IsGazetted { get; set; }
    public string Description { get; set; } = "";
}

public enum CalendarViewMode
{
    Month,
    Week,
    Day
}

public enum CalendarEventType
{
    Event,
    Session,
    RecurringClass,
    Holiday
}

public enum HolidayType
{
    National,
    Gazetted,
    Restricted,
    Observance,
    School,
    Coaching
}

[Flags]
public enum DaysOfWeek
{
    None = 0,
    Sunday = 1,
    Monday = 2,
    Tuesday = 4,
    Wednesday = 8,
    Thursday = 16,
    Friday = 32,
    Saturday = 64,
    Weekdays = Monday | Tuesday | Wednesday | Thursday | Friday,
    Weekends = Saturday | Sunday,
    All = Weekdays | Weekends
}

public enum RecurringScheduleType
{
    School,
    Coaching,
    SelfStudy,
    Other
}