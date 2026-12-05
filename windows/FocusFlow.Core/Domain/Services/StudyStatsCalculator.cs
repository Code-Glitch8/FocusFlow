namespace FocusFlow.Core.Domain.Services;

using FocusFlow.Core.Domain.Models;
using System.Globalization;

public static class StudyStatsCalculator
{
    private static readonly TimeZoneInfo IndiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");

    public static StudyStats Compute(
        IReadOnlyList<FocusSessionEntity> sessions,
        IReadOnlyList<SessionChapterEntity> sessionChapters,
        IReadOnlyList<SessionTaskEntity> sessionTasks,
        IReadOnlyList<StudyTaskEntity> standaloneTasks,
        IReadOnlyList<SubjectEntity> subjects,
        IReadOnlyList<ChapterEntity> chapters,
        long nowMs)
    {
        var zone = IndiaTimeZone;
        var today = DateTimeOffset.FromUnixTimeMilliseconds(nowMs).ToOffset(zone.GetUtcOffset(DateTimeOffset.UtcNow)).Date;
        var weekStartDate = today.AddDays(-6);

        long totalFocusMs = 0;
        long todayFocusMs = 0;
        long last7DaysMs = 0;
        var minutesByDate = new Dictionary<DateTime, long>();
        var minutesBySubjectId = new Dictionary<long, long>();
        var totalChapterMs = new Dictionary<long, long>();
        var weekChapterMs = new Dictionary<long, long>();

        var completedOrActive = sessions.Where(s =>
            s.Status == SessionStatus.Completed || s.Status == SessionStatus.Active).ToList();

        foreach (var session in completedOrActive)
        {
            var snap = SessionClock.ComputeSnapshot(session, nowMs);
            var focusMs = snap.FocusElapsedMs;
            if (focusMs <= 0) continue;

            totalFocusMs += focusMs;

            var sessionDate = DateTimeOffset.FromUnixTimeMilliseconds(session.StartedAt)
                .ToOffset(zone.GetUtcOffset(DateTimeOffset.UtcNow)).Date;

            minutesByDate[sessionDate] = minutesByDate.GetValueOrDefault(sessionDate) + focusMs;

            if (sessionDate == today)
                todayFocusMs += focusMs;

            var inLast7Days = sessionDate >= weekStartDate;
            if (inLast7Days)
                last7DaysMs += focusMs;

            var linkedRows = sessionChapters.Where(sc => sc.SessionId == session.Id).ToList();
            var linkedSubjects = linkedRows.Select(sc => sc.SubjectId).Distinct().ToList();

            if (linkedSubjects.Count > 0)
            {
                var share = focusMs / linkedSubjects.Count;
                foreach (var subjId in linkedSubjects)
                {
                    minutesBySubjectId[subjId] = minutesBySubjectId.GetValueOrDefault(subjId) + share;
                }
            }

            var linkedChapters = linkedRows.Select(sc => sc.ChapterId).Where(c => c.HasValue).Select(c => c.Value).Distinct().ToList();
            if (linkedChapters.Count > 0)
            {
                var chShare = focusMs / linkedChapters.Count;
                foreach (var chId in linkedChapters)
                {
                    totalChapterMs[chId] = totalChapterMs.GetValueOrDefault(chId) + chShare;
                    if (inLast7Days)
                        weekChapterMs[chId] = weekChapterMs.GetValueOrDefault(chId) + chShare;
                }
            }
        }

        var doneSessionTasks = sessionTasks.Where(t => t.Completed).ToList();
        var doneStandaloneTasks = standaloneTasks.Where(t => t.Status == TaskStatus.Done).ToList();
        var openStandaloneTasks = standaloneTasks.Where(t => t.Status == TaskStatus.Pending).ToList();
        var openSessionTasks = sessionTasks.Where(t => !t.Completed).ToList();

        var totalCompletedTasks = doneSessionTasks.Count + doneStandaloneTasks.Count;
        var totalOpenTasks = openStandaloneTasks.Count;

        var todayCompletedSessionTasks = doneSessionTasks.Count(task =>
        {
            var session = sessions.FirstOrDefault(s => s.Id == task.SessionId);
            var refTime = session?.StartedAt ?? nowMs;
            var sessionDate = DateTimeOffset.FromUnixTimeMilliseconds(refTime)
                .ToOffset(zone.GetUtcOffset(DateTimeOffset.UtcNow)).Date;
            return sessionDate == today;
        });

        var todayCompletedStandalone = doneStandaloneTasks.Count(task =>
        {
            var refTime = task.CompletedAt ?? task.CreatedAt;
            var taskDate = DateTimeOffset.FromUnixTimeMilliseconds(refTime)
                .ToOffset(zone.GetUtcOffset(DateTimeOffset.UtcNow)).Date;
            return taskDate == today;
        });

        var todayCompletedTasks = todayCompletedSessionTasks + todayCompletedStandalone;

        // Streak calculation
        var streak = 0;
        var cursor = today;
        if ((minutesByDate.GetValueOrDefault(today) ) >= 60_000)
        {
            while ((minutesByDate.GetValueOrDefault(cursor) ) >= 60_000)
            {
                streak++;
                cursor = cursor.AddDays(-1);
            }
        }
        else
        {
            var yesterday = today.AddDays(-1);
            while ((minutesByDate.GetValueOrDefault(yesterday) ) >= 60_000)
            {
                streak++;
                yesterday = yesterday.AddDays(-1);
            }
        }

        // Daily minutes (last 7 days)
        var dailyMinutes = Enumerable.Range(0, 7)
            .Select(offset =>
            {
                var date = today.AddDays(-(6 - offset));
                var label = date.ToString("ddd", CultureInfo.InvariantCulture);
                var mins = (int)((minutesByDate.GetValueOrDefault(date) ) / 60_000);
                return (label, mins);
            })
            .ToList();

        // Weekly minutes (last 4 weeks)
        var weeklyMinutes = Enumerable.Range(0, 4)
            .Select(weekOffset =>
            {
                var end = today.AddDays(-weekOffset * 7);
                var start = end.AddDays(-6);
                long sumMs = 0;
                var d = start;
                while (d <= end)
                {
                    sumMs += minutesByDate.GetValueOrDefault(d) ;
                    d = d.AddDays(1);
                }
                var label = weekOffset == 0 ? "This wk" : $"W-{weekOffset}";
                return (label, (int)(sumMs / 60_000));
            })
            .ToList();

        // Monthly minutes (last 6 5-day periods)
        var monthlyMinutes = Enumerable.Range(0, 6)
            .Select(bucket =>
            {
                var end = today.AddDays(-bucket * 5);
                var start = end.AddDays(-4);
                long sumMs = 0;
                var d = start;
                while (d <= end)
                {
                    sumMs += minutesByDate.GetValueOrDefault(d) ;
                    d = d.AddDays(1);
                }
                var label = $"{start.Day}/{start.Month}";
                return (label, (int)(sumMs / 60_000));
            })
            .ToList();

        var subjectBreakdown = minutesBySubjectId
            .Select(kvp =>
            {
                var name = subjects.FirstOrDefault(s => s.Id == kvp.Key)?.Name ?? "Unknown";
                var mins = Math.Max(1, (int)(kvp.Value / 60_000));
                return (name, mins);
            })
            .OrderByDescending(x => x.mins)
            .ToList();

        var subjectMap = subjects.ToDictionary(s => s.Id);
        var allChapterProgress = chapters
            .Select(ch =>
            {
                var weekMins = (int)((weekChapterMs.GetValueOrDefault(ch.Id) ) / 60_000);
                var totalMins = (int)((totalChapterMs.GetValueOrDefault(ch.Id) ) / 60_000);
                var doneCount = doneSessionTasks.Count(t => t.ChapterId == ch.Id) +
                                doneStandaloneTasks.Count(t => t.ChapterId == ch.Id);
                var openCount = openSessionTasks.Count(t => t.ChapterId == ch.Id) +
                                openStandaloneTasks.Count(t => t.ChapterId == ch.Id);

                if (weekMins == 0 && totalMins == 0 && doneCount == 0 && openCount == 0)
                    return null;

                return new ChapterProgressItem(
                    ChapterId: ch.Id,
                    SubjectId: ch.SubjectId,
                    ChapterName: ch.Name,
                    SubjectName: subjectMap.GetValueOrDefault(ch.SubjectId)?.Name ?? "Study",
                    WeekMinutes: weekMins,
                    TotalMinutes: totalMins,
                    DoneTasks: doneCount,
                    OpenTasks: openCount
                );
            })
            .Where(x => x != null)
            .OrderByDescending(x => x!.WeekMinutes)
            .ThenByDescending(x => x!.DoneTasks + x!.OpenTasks)
            .Cast<ChapterProgressItem>()
            .ToList();

        var chaptersThisWeek = allChapterProgress.Take(4).ToList();

        return new StudyStats(
            TotalFocusMinutes: (int)(totalFocusMs / 60_000),
            TodayFocusMinutes: (int)(todayFocusMs / 60_000),
            Last7DaysMinutes: (int)(last7DaysMs / 60_000),
            TotalCompletedTasks: totalCompletedTasks,
            TotalOpenTasks: totalOpenTasks,
            TodayCompletedTasks: todayCompletedTasks,
            StreakDays: streak,
            TotalSessions: sessions.Count(s => s.Status == SessionStatus.Completed),
            DailyMinutes: dailyMinutes,
            WeeklyMinutes: weeklyMinutes,
            MonthlyMinutes: monthlyMinutes,
            SubjectBreakdown: subjectBreakdown,
            ChaptersThisWeek: chaptersThisWeek,
            AllChapterProgress: allChapterProgress
        );
    }
}

