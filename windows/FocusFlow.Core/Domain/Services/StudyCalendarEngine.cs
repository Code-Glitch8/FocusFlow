namespace FocusFlow.Core.Domain.Services;

using FocusFlow.Core.Domain.Models;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

public static class StudyCalendarEngine
{
    private static readonly TimeZoneInfo IndiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");

    private static readonly IReadOnlyList<(string Name, int Month, int Day, bool IsNational)> IndianHolidays2025 = new[]
    {
        ("Republic Day", 1, 26, true),
        ("Independence Day", 8, 15, true),
        ("Gandhi Jayanti", 10, 2, true),
        ("Makar Sankranti", 1, 14, false),
        ("Pongal", 1, 15, false),
        ("Basant Panchami", 2, 2, false),
        ("Maha Shivaratri", 2, 26, false),
        ("Holi", 3, 14, false),
        ("Good Friday", 4, 18, false),
        ("Eid al-Fitr", 4, 21, false),
        ("Buddha Purnima", 5, 12, false),
        ("Eid al-Adha", 6, 28, false),
        ("Muharram", 7, 27, false),
        ("Raksha Bandhan", 8, 9, false),
        ("Janmashtami", 8, 16, false),
        ("Ganesh Chaturthi", 9, 7, false),
        ("Dussehra", 10, 2, false),
        ("Diwali", 10, 20, false),
        ("Guru Nanak Jayanti", 11, 5, false),
        ("Christmas", 12, 25, false)
    };

    public static IReadOnlyList<CalendarEvent> GetIndianHolidays(int year)
    {
        var holidays = new List<CalendarEvent>();

        foreach (var (name, month, day, isNational) in IndianHolidays2025)
        {
            try
            {
                var date = new DateTime(year, month, day);
                var startAt = TimeZoneInfo.ConvertTimeToUtc(date, IndiaTimeZone);
                var endAt = startAt.AddDays(1);

                holidays.Add(new CalendarEvent(
                    Id: $"holiday-{year}-{month:D2}-{day:D2}",
                    Title: name,
                    StartAt: startAt,
                    EndAt: endAt,
                    Type: CalendarEventType.HOLIDAY,
                    SubjectId: null,
                    ChapterId: null,
                    RecurrenceRule: null,
                    IsAllDay: true
                ));
            }
            catch
            {
                // Invalid date for this year (e.g., Feb 29 on non-leap year)
            }
        }

        return holidays;
    }

    public static IReadOnlyList<RecurringClass> GetDefaultRecurringClasses()
    {
        var schoolDays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        var pwDays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday };

        return new[]
        {
            new RecurringClass(
                Id: "school-default",
                Name: "School",
                Type: RecurringClassType.SCHOOL,
                DaysOfWeek: schoolDays,
                StartTime: TimeSpan.FromHours(7),
                EndTime: TimeSpan.FromHours(15),
                SubjectId: null,
                Color: "#2196F3"
            ),
            new RecurringClass(
                Id: "pw-default",
                Name: "PW Classes",
                Type: RecurringClassType.PW,
                DaysOfWeek: pwDays,
                StartTime: TimeSpan.FromHours(16),
                EndTime: TimeSpan.FromHours(20).Add(TimeSpan.FromMinutes(30)),
                SubjectId: null,
                Color: "#FF9800"
            )
        };
    }

    public static DaySchedule GenerateSchedule(
        DateTimeOffset date,
        IReadOnlyList<RecurringClass> recurringClasses,
        IReadOnlyList<CalendarEvent> events,
        IReadOnlyList<StudyTaskEntity> pendingTasks)
    {
        var dayStart = date.Date;
        var dayEnd = dayStart.AddDays(1);
        var zone = IndiaTimeZone;

        var blocks = new List<TimeBlock>();

        // Add recurring classes
        foreach (var rc in recurringClasses)
        {
            if (rc.DaysOfWeek.Contains(date.DayOfWeek))
            {
                var start = dayStart.Add(rc.StartTime);
                var end = dayStart.Add(rc.EndTime);

                blocks.Add(new TimeBlock(
                    StartAt: TimeZoneInfo.ConvertTimeToUtc(start, zone),
                    EndAt: TimeZoneInfo.ConvertTimeToUtc(end, zone),
                    Title: rc.Name,
                    Type: TimeBlockType.RECURRING_CLASS,
                    Color: rc.Color,
                    SubjectId: rc.SubjectId
                ));
            }
        }

        // Add events
        foreach (var evt in events)
        {
            if (evt.StartAt < dayEnd && evt.EndAt > dayStart)
            {
                blocks.Add(new TimeBlock(
                    StartAt: evt.StartAt,
                    EndAt: evt.EndAt,
                    Title: evt.Title,
                    Type: evt.Type == CalendarEventType.HOLIDAY ? TimeBlockType.HOLIDAY : TimeBlockType.EVENT,
                    Color: evt.Type == CalendarEventType.HOLIDAY ? "#F44336" : "#9C27B0",
                    SubjectId: evt.SubjectId
                ));
            }
        }

        // Sort blocks by start time
        blocks.Sort((a, b) => a.StartAt.CompareTo(b.StartAt));

        // Merge overlapping blocks
        var mergedBlocks = MergeOverlappingBlocks(blocks);

        // Find free slots for study
        var studySlots = FindStudySlots(mergedBlocks, dayStart, dayEnd, zone);

        // Distribute pending tasks into slots
        var scheduledTasks = DistributeTasksIntoSlots(studySlots, pendingTasks);

        return new DaySchedule(
            Date: date.Date,
            TimeBlocks: mergedBlocks,
            StudySlots: studySlots,
            ScheduledTasks: scheduledTasks
        );
    }

    private static IReadOnlyList<TimeBlock> MergeOverlappingBlocks(IReadOnlyList<TimeBlock> blocks)
    {
        if (blocks.Count <= 1)
            return blocks;

        var merged = new List<TimeBlock>();
        var current = blocks[0];

        for (int i = 1; i < blocks.Count; i++)
        {
            var next = blocks[i];
            if (next.StartAt <= current.EndAt)
            {
                // Overlap - merge
                current = current with
                {
                    EndAt = current.EndAt > next.EndAt ? current.EndAt : next.EndAt,
                    Title = $"{current.Title}, {next.Title}"
                };
            }
            else
            {
                merged.Add(current);
                current = next;
            }
        }

        merged.Add(current);
        return merged;
    }

    private static IReadOnlyList<StudySlot> FindStudySlots(
        IReadOnlyList<TimeBlock> blocks,
        DateTimeOffset dayStart,
        DateTimeOffset dayEnd,
        TimeZoneInfo zone)
    {
        var slots = new List<StudySlot>();
        var buffer = TimeSpan.FromMinutes(15);
        var lunchBuffer = TimeSpan.FromMinutes(30);

        // Use UTC DateTimeOffset consistently throughout
        var current = dayStart;

        foreach (var block in blocks)
        {
            if (block.StartAt > current)
            {
                var slotDuration = block.StartAt - current;
                if (slotDuration >= TimeSpan.FromMinutes(30))
                {
                    // Check if this crosses lunch time (12:00-13:30 local)
                    var localCurrent = TimeZoneInfo.ConvertTimeFromUtc(current.UtcDateTime, zone);
                    var localBlockStart = TimeZoneInfo.ConvertTimeFromUtc(block.StartAt.UtcDateTime, zone);

                    var lunchStartLocal = dayStart.Date.AddHours(12);
                    var lunchEndLocal = dayStart.Date.AddHours(13).Add(TimeSpan.FromMinutes(30));
                    var lunchStartUtc = TimeZoneInfo.ConvertTimeToUtc(lunchStartLocal, zone);
                    var lunchEndUtc = TimeZoneInfo.ConvertTimeToUtc(lunchEndLocal, zone);

                    if (current < lunchEndUtc && block.StartAt > lunchStartUtc)
                    {
                        // Split around lunch
                        if (current < lunchStartUtc)
                        {
                            slots.Add(new StudySlot(
                                StartAt: current,
                                EndAt: lunchStartUtc,
                                DurationMinutes: (int)(lunchStartUtc - current).TotalMinutes
                            ));
                        }
                        if (block.StartAt > lunchEndUtc)
                        {
                            slots.Add(new StudySlot(
                                StartAt: lunchEndUtc,
                                EndAt: block.StartAt,
                                DurationMinutes: (int)(block.StartAt - lunchEndUtc).TotalMinutes
                            ));
                        }
                    }
                    else
                    {
                        slots.Add(new StudySlot(
                            StartAt: current,
                            EndAt: block.StartAt,
                            DurationMinutes: (int)slotDuration.TotalMinutes
                        ));
                    }
                }
            }

            current = block.EndAt > current ? block.EndAt : current;
        }

        // After last block
        if (current < dayEnd)
        {
            var slotDuration = dayEnd - current;
            if (slotDuration >= TimeSpan.FromMinutes(30))
            {
                slots.Add(new StudySlot(
                    StartAt: current,
                    EndAt: dayEnd,
                    DurationMinutes: (int)slotDuration.TotalMinutes
                ));
            }
        }

        return slots;
    }

    private static IReadOnlyList<ScheduledTask> DistributeTasksIntoSlots(
        IReadOnlyList<StudySlot> slots,
        IReadOnlyList<StudyTaskEntity> pendingTasks)
    {
        var scheduled = new List<ScheduledTask>();
        var taskIndex = 0;

        foreach (var slot in slots)
        {
            var remainingMinutes = slot.DurationMinutes;
            var slotStart = slot.StartAt;

            while (taskIndex < pendingTasks.Count && remainingMinutes > 0)
            {
                var task = pendingTasks[taskIndex];
                var taskMinutes = Math.Min(task.EstimatedMinutes, remainingMinutes);

                scheduled.Add(new ScheduledTask(
                    TaskId: task.Id,
                    Title: task.Title,
                    SubjectId: task.SubjectId,
                    ChapterId: task.ChapterId,
                    StartAt: slotStart,
                    EndAt: slotStart.AddMinutes(taskMinutes),
                    EstimatedMinutes: taskMinutes
                ));

                remainingMinutes -= taskMinutes;
                slotStart = slotStart.AddMinutes(taskMinutes);

                if (taskMinutes >= task.EstimatedMinutes)
                {
                    taskIndex++;
                }
            }
        }

        return scheduled;
    }

    public static IReadOnlyList<CalendarEvent> GetUpcomingEvents(
        IReadOnlyList<CalendarEvent> events,
        IReadOnlyList<RecurringClass> recurringClasses,
        DateTimeOffset from,
        int days = 30)
    {
        var to = from.AddDays(days);
        var upcoming = new List<CalendarEvent>();

        // Add one-time events
        foreach (var evt in events)
        {
            if (evt.StartAt >= from && evt.StartAt < to)
            {
                upcoming.Add(evt);
            }
        }

        // Add recurring class instances
        foreach (var rc in recurringClasses)
        {
            var current = from.Date;
            while (current < to.Date)
            {
                if (rc.DaysOfWeek.Contains(current.DayOfWeek))
                {
                    var start = TimeZoneInfo.ConvertTimeToUtc(current.Add(rc.StartTime), IndiaTimeZone);
                    var end = TimeZoneInfo.ConvertTimeToUtc(current.Add(rc.EndTime), IndiaTimeZone);

                    if (start >= from && start < to)
                    {
                        upcoming.Add(new CalendarEvent(
                            Id: $"{rc.Id}-{current:yyyyMMdd}",
                            Title: rc.Name,
                            StartAt: start,
                            EndAt: end,
                            Type: CalendarEventType.RECURRING_CLASS,
                            SubjectId: rc.SubjectId,
                            ChapterId: null,
                            RecurrenceRule: null,
                            IsAllDay: false
                        ));
                    }
                }
                current = current.AddDays(1);
            }
        }

        upcoming.Sort((a, b) => a.StartAt.CompareTo(b.StartAt));
        return upcoming;
    }

    public record DaySchedule(
        DateTime Date,
        IReadOnlyList<TimeBlock> TimeBlocks,
        IReadOnlyList<StudySlot> StudySlots,
        IReadOnlyList<ScheduledTask> ScheduledTasks
    );

    public record TimeBlock(
        DateTimeOffset StartAt,
        DateTimeOffset EndAt,
        string Title,
        TimeBlockType Type,
        string Color,
        long? SubjectId
    );

    public enum TimeBlockType
    {
        RECURRING_CLASS,
        HOLIDAY,
        EVENT,
        STUDY
    }

    public record StudySlot(
        DateTimeOffset StartAt,
        DateTimeOffset EndAt,
        int DurationMinutes
    );

    public record ScheduledTask(
        string TaskId,
        string Title,
        long? SubjectId,
        long? ChapterId,
        DateTimeOffset StartAt,
        DateTimeOffset EndAt,
        int EstimatedMinutes
    );

    public class StudyTaskEntity
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public long? SubjectId { get; set; }
        public long? ChapterId { get; set; }
        public int EstimatedMinutes { get; set; }
        public TaskStatus Status { get; set; }
        public long CreatedAt { get; set; }
        public long? CompletedAt { get; set; }
    }
}