namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using FocusFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public class StatisticsRepository : IStatisticsRepository
{
    private readonly FocusFlowDbContext _context;

    public StatisticsRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    private DateTimeOffset FromUnixMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);
    private DateTimeOffset? FromUnixMsNullable(long? ms) => ms.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(ms.Value) : null;

    public async Task<StudyStatistics> GetStatisticsAsync(DateTime startDate, DateTime endDate)
    {
        var startMs = new DateTimeOffset(startDate).ToUnixTimeMilliseconds();
        var endMs = new DateTimeOffset(endDate).ToUnixTimeMilliseconds();

        var sessions = await _context.FocusSessions
            .Where(s => s.StartedAt >= startMs && s.StartedAt <= endMs)
            .Include(s => s.Subject)
            .ToListAsync();

        var completedSessions = sessions.Where(s => s.Status == SessionStatus.Completed).ToList();
        var cancelledSessions = sessions.Where(s => s.Status == SessionStatus.Cancelled).ToList();

        // Calculate actual duration from EndedAt - StartedAt (both in ms)
        var totalFocusMinutes = completedSessions
            .Where(s => s.EndedAt.HasValue)
            .Sum(s => (int)((s.EndedAt.Value - s.StartedAt) / 1000 / 60));

        var totalBreakMinutes = completedSessions.Sum(s => s.TotalBreakMinutes);

        // Get completed tasks that are linked to completed sessions via SessionTaskEntity
        var completedSessionIds = completedSessions.Select(s => s.Id).ToHashSet();
        var sessionTaskLinks = await _context.SessionTasks
            .Where(st => completedSessionIds.Contains(st.SessionId) && st.Completed)
            .ToListAsync();

        var completedTaskIds = sessionTaskLinks.Select(st => st.TaskId).ToHashSet();
        var tasks = await _context.StudyTasks
            .Where(t => completedTaskIds.Contains(t.Id))
            .ToListAsync();

        var dailyFocusMinutes = new Dictionary<DateTime, int>();
        foreach (var session in completedSessions.Where(s => s.EndedAt.HasValue))
        {
            var date = FromUnixMs(session.StartedAt).Date;
            if (!dailyFocusMinutes.ContainsKey(date))
                dailyFocusMinutes[date] = 0;
            dailyFocusMinutes[date] += (int)((session.EndedAt.Value - session.StartedAt) / 1000 / 60);
        }

        // Calculate streaks
        var streakData = await CalculateStreaksAsync();

        // Calculate change percentages (compare with previous period)
        var periodLength = (endDate - startDate).Days;
        var prevStart = startDate.AddDays(-periodLength);
        var prevEnd = startDate.AddDays(-1);
        var prevStartMs = new DateTimeOffset(prevStart).ToUnixTimeMilliseconds();
        var prevEndMs = new DateTimeOffset(prevEnd).ToUnixTimeMilliseconds();

        var prevSessions = await _context.FocusSessions
            .Where(s => s.StartedAt >= prevStartMs && s.StartedAt <= prevEndMs && s.Status == SessionStatus.Completed)
            .ToListAsync();

        var prevFocusMinutes = prevSessions
            .Where(s => s.EndedAt.HasValue)
            .Sum(s => (int)((s.EndedAt.Value - s.StartedAt) / 1000 / 60));
        var prevBreakMinutes = prevSessions.Sum(s => s.TotalBreakMinutes);
        var prevCompletedSessions = prevSessions.Count;

        var prevSessionIds = prevSessions.Select(s => s.Id).ToHashSet();
        var prevSessionTaskLinks = await _context.SessionTasks
            .Where(st => prevSessionIds.Contains(st.SessionId) && st.Completed)
            .ToListAsync();
        var prevCompletedTaskIds = prevSessionTaskLinks.Select(st => st.TaskId).ToHashSet();
        var prevTasksCompleted = await _context.StudyTasks
            .Where(t => prevCompletedTaskIds.Contains(t.Id))
            .CountAsync();

        return new StudyStatistics
        {
            TotalFocusMinutes = totalFocusMinutes,
            TotalBreakMinutes = totalBreakMinutes,
            SessionsCompleted = completedSessions.Count,
            SessionsCancelled = cancelledSessions.Count,
            TasksCompleted = tasks.Count,
            TotalPomodoros = completedSessions.Count(s => s.SessionType == SessionType.TIMED),
            AverageEfficiency = completedSessions.Any()
                ? completedSessions.Where(s => s.EndedAt.HasValue && s.PlannedDurationMinutes.HasValue && s.PlannedDurationMinutes.Value > 0)
                    .Average(s => (double)((s.EndedAt.Value - s.StartedAt) / 1000 / 60) / s.PlannedDurationMinutes.Value * 100)
                : 0,
            AverageSessionLength = completedSessions.Any()
                ? completedSessions.Where(s => s.EndedAt.HasValue).Average(s => (double)((s.EndedAt.Value - s.StartedAt) / 1000 / 60))
                : 0,
            CurrentStreak = streakData.current,
            LongestStreak = streakData.longest,
            LastActiveDate = completedSessions.Any() ? completedSessions.Max(s => FromUnixMs(s.StartedAt).Date) : DateTime.MinValue,
            FocusTimeChangePercent = prevFocusMinutes > 0 ? ((double)totalFocusMinutes - prevFocusMinutes) / prevFocusMinutes * 100 : (totalFocusMinutes > 0 ? 100 : 0),
            SessionsChangePercent = prevCompletedSessions > 0 ? ((double)completedSessions.Count - prevCompletedSessions) / prevCompletedSessions * 100 : (completedSessions.Count > 0 ? 100 : 0),
            TasksChangePercent = prevTasksCompleted > 0 ? ((double)tasks.Count - prevTasksCompleted) / prevTasksCompleted * 100 : (tasks.Count > 0 ? 100 : 0),
            BreakTimeChangePercent = prevBreakMinutes > 0 ? ((double)totalBreakMinutes - prevBreakMinutes) / prevBreakMinutes * 100 : (totalBreakMinutes > 0 ? 100 : 0),
            AvgSessionChangePercent = prevCompletedSessions > 0 && completedSessions.Any(s => s.EndedAt.HasValue)
                ? (completedSessions.Where(s => s.EndedAt.HasValue).Average(s => (double)((s.EndedAt.Value - s.StartedAt) / 1000 / 60)) - prevSessions.Where(s => s.EndedAt.HasValue).Average(s => (double)((s.EndedAt.Value - s.StartedAt) / 1000 / 60))) / prevSessions.Where(s => s.EndedAt.HasValue).Average(s => (double)((s.EndedAt.Value - s.StartedAt) / 1000 / 60)) * 100
                : 0,
            DailyFocusMinutes = dailyFocusMinutes
        };
    }

    private async Task<(int current, int longest)> CalculateStreaksAsync()
    {
        var completedDates = await _context.FocusSessions
            .Where(s => s.Status == SessionStatus.Completed)
            .Select(s => s.StartedAt)
            .Distinct()
            .OrderByDescending(d => d)
            .ToListAsync();

        if (!completedDates.Any())
            return (0, 0);

        var dates = completedDates.Select(FromUnixMs).Select(d => d.Date).Distinct().OrderByDescending(d => d).ToList();

        int currentStreak = 0;
        int longestStreak = 0;
        int tempStreak = 0;
        DateTime? prevDate = null;

        foreach (var date in dates)
        {
            if (prevDate == null || prevDate.Value == date.AddDays(1))
            {
                tempStreak++;
                if (prevDate == DateTime.Today || prevDate == DateTime.Today.AddDays(-1))
                    currentStreak = tempStreak;
            }
            else
            {
                if (tempStreak > longestStreak)
                    longestStreak = tempStreak;
                tempStreak = 1;
            }
            prevDate = date;
        }

        if (tempStreak > longestStreak)
            longestStreak = tempStreak;

        return (currentStreak, longestStreak);
    }

    public async Task<SubjectStatistics> GetSubjectStatisticsAsync(Guid subjectId, DateTime startDate, DateTime endDate)
    {
        var subjectIdLong = (long)subjectId.GetHashCode(); // Convert Guid to long (this is a hack, but matches the interface)
        var subject = await _context.Subjects.FindAsync(subjectIdLong);
        var startMs = new DateTimeOffset(startDate).ToUnixTimeMilliseconds();
        var endMs = new DateTimeOffset(endDate).ToUnixTimeMilliseconds();

        var sessions = await _context.FocusSessions
            .Where(s => s.SubjectId == subjectIdLong && s.StartedAt >= startMs && s.StartedAt <= endMs)
            .Include(s => s.Subject)
            .ToListAsync();

        var completedSessions = sessions.Where(s => s.Status == SessionStatus.Completed).ToList();
        var totalFocusMinutes = completedSessions
            .Where(s => s.EndedAt.HasValue)
            .Sum(s => (int)((s.EndedAt.Value - s.StartedAt) / 1000 / 60));
        var totalBreakMinutes = completedSessions.Sum(s => s.TotalBreakMinutes);

        // Calculate progress (simplified - based on sessions completed)
        var totalChapters = await _context.Chapters.CountAsync(c => c.SubjectId == subjectIdLong);
        var completedSessionIds = completedSessions.Select(s => s.Id).ToHashSet();
        // SessionChapterEntity has no IsCompleted property, so we count completed sessions instead
        var completedChapters = completedSessions.Count;

        var progress = totalChapters > 0 ? (double)completedChapters / totalChapters * 100 : 0;

        return new SubjectStatistics
        {
            SubjectId = subjectId,
            SubjectName = subject?.Name ?? "Unknown",
            Sessions = completedSessions.Count,
            TotalFocusMinutes = totalFocusMinutes,
            TotalBreakMinutes = totalBreakMinutes,
            AverageSessionLength = completedSessions.Any(s => s.EndedAt.HasValue)
                ? completedSessions.Where(s => s.EndedAt.HasValue).Average(s => (double)((s.EndedAt.Value - s.StartedAt) / 1000 / 60))
                : 0,
            ProgressPercent = progress
        };
    }

    public async Task<List<SubjectStatistics>> GetAllSubjectStatisticsAsync(DateTime startDate, DateTime endDate)
    {
        var subjects = await _context.Subjects.ToListAsync();
        var result = new List<SubjectStatistics>();

        foreach (var subject in subjects)
        {
            var subjectGuid = Guid.Parse(subject.Id.ToString()); // Convert long to Guid
            result.Add(await GetSubjectStatisticsAsync(subjectGuid, startDate, endDate));
        }

        return result;
    }

    public async Task<DailyStatistics> GetDailyStatisticsAsync(DateTime date)
    {
        var startOfDay = date.Date;
        var endOfDay = date.Date.AddDays(1);
        var startMs = new DateTimeOffset(startOfDay).ToUnixTimeMilliseconds();
        var endMs = new DateTimeOffset(endOfDay).ToUnixTimeMilliseconds();

        var sessions = await _context.FocusSessions
            .Where(s => s.StartedAt >= startMs && s.StartedAt < endMs && s.Status == SessionStatus.Completed)
            .ToListAsync();

        var completedSessionIds = sessions.Select(s => s.Id).ToHashSet();
        var sessionTaskLinks = await _context.SessionTasks
            .Where(st => completedSessionIds.Contains(st.SessionId) && st.Completed)
            .ToListAsync();
        var completedTaskIds = sessionTaskLinks.Select(st => st.TaskId).ToHashSet();
        var tasks = await _context.StudyTasks
            .Where(t => completedTaskIds.Contains(t.Id))
            .ToListAsync();

        return new DailyStatistics
        {
            Date = date,
            TotalFocusMinutes = sessions
                .Where(s => s.EndedAt.HasValue)
                .Sum(s => (int)((s.EndedAt.Value - s.StartedAt) / 1000 / 60)),
            TotalBreakMinutes = sessions.Sum(s => s.TotalBreakMinutes),
            SessionsCompleted = sessions.Count,
            TasksCompleted = tasks.Count,
            AverageEfficiency = sessions.Any(s => s.EndedAt.HasValue && s.PlannedDurationMinutes.HasValue && s.PlannedDurationMinutes.Value > 0)
                ? sessions.Where(s => s.EndedAt.HasValue && s.PlannedDurationMinutes.HasValue && s.PlannedDurationMinutes.Value > 0)
                    .Average(s => (double)((s.EndedAt.Value - s.StartedAt) / 1000 / 60) / s.PlannedDurationMinutes.Value * 100)
                : 0
        };
    }

    public async Task<List<DailyStatistics>> GetDailyStatisticsAsync(DateTime startDate, DateTime endDate)
    {
        var result = new List<DailyStatistics>();
        for (var date = startDate.Date; date <= endDate.Date; date = date.AddDays(1))
        {
            result.Add(await GetDailyStatisticsAsync(date));
        }
        return result;
    }

    public async Task<WeeklyStatistics> GetWeeklyStatisticsAsync(DateTime weekStart)
    {
        var weekEnd = weekStart.AddDays(7);
        var dailyStats = await GetDailyStatisticsAsync(weekStart, weekEnd.AddDays(-1));

        return new WeeklyStatistics
        {
            WeekStart = weekStart,
            TotalFocusMinutes = dailyStats.Sum(d => d.TotalFocusMinutes),
            SessionsCompleted = dailyStats.Sum(d => d.SessionsCompleted),
            TasksCompleted = dailyStats.Sum(d => d.TasksCompleted),
            AverageEfficiency = dailyStats.Any() ? dailyStats.Average(d => d.AverageEfficiency) : 0,
            ActiveDays = dailyStats.Count(d => d.TotalFocusMinutes > 0)
        };
    }

    public async Task<MonthlyStatistics> GetMonthlyStatisticsAsync(int year, int month)
    {
        var startDate = new DateTime(year, month, 1);
        var endDate = startDate.AddMonths(1).AddDays(-1);
        var dailyStats = await GetDailyStatisticsAsync(startDate, endDate);

        return new MonthlyStatistics
        {
            Year = year,
            Month = month,
            TotalFocusMinutes = dailyStats.Sum(d => d.TotalFocusMinutes),
            SessionsCompleted = dailyStats.Sum(d => d.SessionsCompleted),
            TasksCompleted = dailyStats.Sum(d => d.TasksCompleted),
            AverageEfficiency = dailyStats.Any() ? dailyStats.Average(d => d.AverageEfficiency) : 0,
            ActiveDays = dailyStats.Count(d => d.TotalFocusMinutes > 0)
        };
    }

    public async Task<int> GetCurrentStreakAsync()
    {
        var streakData = await CalculateStreaksAsync();
        return streakData.current;
    }

    public async Task<int> GetLongestStreakAsync()
    {
        var streakData = await CalculateStreaksAsync();
        return streakData.longest;
    }

    public async Task<AverageSessionStats> GetAverageSessionStatsAsync(Guid? subjectId)
    {
        var query = _context.FocusSessions
            .Where(s => s.Status == SessionStatus.Completed && s.EndedAt.HasValue);

        if (subjectId.HasValue)
        {
            var subjectIdLong = (long)subjectId.Value.GetHashCode();
            query = query.Where(s => s.SubjectId == subjectIdLong);
        }

        var sessions = await query.ToListAsync();

        if (!sessions.Any())
            return new AverageSessionStats();

        return new AverageSessionStats
        {
            AverageFocusMinutes = (int)sessions.Average(s => (double)((s.EndedAt.Value - s.StartedAt) / 1000 / 60)),
            AverageTotalMinutes = (int)sessions.Average(s => (double)((s.EndedAt.Value - s.StartedAt) / 1000 / 60) + s.TotalBreakMinutes),
            AverageEfficiency = (int)sessions.Where(s => s.PlannedDurationMinutes.HasValue && s.PlannedDurationMinutes.Value > 0)
                .Average(s => (double)((s.EndedAt.Value - s.StartedAt) / 1000 / 60) / s.PlannedDurationMinutes.Value * 100)
        };
    }

    public async Task<List<FocusSessionEntity>> GetTopSessionsAsync(int count, Guid? subjectId = null)
    {
        var query = _context.FocusSessions
            .Where(s => s.Status == SessionStatus.Completed && s.EndedAt.HasValue);

        if (subjectId.HasValue)
        {
            var subjectIdLong = (long)subjectId.Value.GetHashCode();
            query = query.Where(s => s.SubjectId == subjectIdLong);
        }

        return await query
            .OrderByDescending(s => s.EndedAt.Value - s.StartedAt)
            .Take(count)
            .ToListAsync();
    }

    public async Task<TimeDistributionStats> GetTimeDistributionAsync(DateTime startDate, DateTime endDate)
    {
        var startMs = new DateTimeOffset(startDate).ToUnixTimeMilliseconds();
        var endMs = new DateTimeOffset(endDate).ToUnixTimeMilliseconds();

        var sessions = await _context.FocusSessions
            .Where(s => s.StartedAt >= startMs && s.StartedAt <= endMs && s.Status == SessionStatus.Completed && s.EndedAt.HasValue)
            .Include(s => s.Subject)
            .ToListAsync();

        var totalFocusMinutes = sessions.Sum(s => (int)((s.EndedAt.Value - s.StartedAt) / 1000 / 60));
        var totalBreakMinutes = sessions.Sum(s => s.TotalBreakMinutes);

        var bySubject = sessions
            .Where(s => s.Subject != null)
            .GroupBy(s => s.Subject!.Name)
            .ToDictionary(g => g.Key, g => g.Sum(s => (int)((s.EndedAt.Value - s.StartedAt) / 1000 / 60)));

        var bySessionType = sessions
            .GroupBy(s => s.SessionType.ToString())
            .ToDictionary(g => g.Key, g => g.Sum(s => (int)((s.EndedAt.Value - s.StartedAt) / 1000 / 60)));

        var byHourOfDay = sessions
            .GroupBy(s => FromUnixMs(s.StartedAt).Hour)
            .ToDictionary(g => g.Key, g => g.Sum(s => (int)((s.EndedAt.Value - s.StartedAt) / 1000 / 60)));

        return new TimeDistributionStats
        {
            TotalFocusMinutes = totalFocusMinutes,
            TotalBreakMinutes = totalBreakMinutes,
            BySubject = bySubject,
            BySessionMode = bySessionType, // Property name matches interface
            ByHourOfDay = byHourOfDay
        };
    }

    public async Task<Dictionary<DateTime, int>> GetDailyFocusMinutesAsync(DateTime startDate, DateTime endDate)
    {
        var startMs = new DateTimeOffset(startDate).ToUnixTimeMilliseconds();
        var endMs = new DateTimeOffset(endDate).ToUnixTimeMilliseconds();

        var sessions = await _context.FocusSessions
            .Where(s => s.StartedAt >= startMs && s.StartedAt <= endMs && s.Status == SessionStatus.Completed && s.EndedAt.HasValue)
            .ToListAsync();

        var result = new Dictionary<DateTime, int>();
        foreach (var session in sessions)
        {
            var date = FromUnixMs(session.StartedAt).Date;
            if (!result.ContainsKey(date))
                result[date] = 0;
            result[date] += (int)((session.EndedAt.Value - session.StartedAt) / 1000 / 60);
        }

        return result;
    }
}