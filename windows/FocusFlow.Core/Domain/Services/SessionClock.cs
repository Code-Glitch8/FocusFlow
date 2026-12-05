namespace FocusFlow.Core.Domain.Services;

using FocusFlow.Core.Domain.Models;

public static class SessionClock
{
    public static SessionTimeSnapshot ComputeSnapshot(FocusSessionEntity session, long nowMs)
    {
        var refTime = session.Status != SessionStatus.Active
            ? (session.EndedAt ?? nowMs)
            : nowMs;

        var breakStarted = session.BreakStartedAt;
        var breakEnds = session.BreakEndsAt;

        var currentBreakElapsed = (breakStarted.HasValue && breakEnds.HasValue)
            ? Math.Max(0L, Math.Min(refTime, breakEnds.Value) - breakStarted.Value)
            : 0L;

        var breakElapsedMs = session.BreakMsCompleted + currentBreakElapsed;
        var isOnBreak = session.Status == SessionStatus.Active &&
                        breakStarted.HasValue &&
                        breakEnds.HasValue &&
                        nowMs < breakEnds.Value;

        var breakRemainingMs = isOnBreak && breakEnds.HasValue
            ? Math.Max(0L, breakEnds.Value - nowMs)
            : 0L;

        var focusElapsedMs = Math.Max(0L, refTime - session.StartedAt - breakElapsedMs);
        var totalPlannedMs = session.PlannedDurationMinutes.HasValue
            ? session.PlannedDurationMinutes.Value * 60_000L
            : (long?)null;
        var remainingMs = totalPlannedMs.HasValue
            ? Math.Max(0L, totalPlannedMs.Value - focusElapsedMs)
            : (long?)null;
        var isTimedFinished = session.Status == SessionStatus.Active &&
                              remainingMs.HasValue &&
                              remainingMs.Value <= 0L;

        return new SessionTimeSnapshot(
            FocusElapsedMs: focusElapsedMs,
            BreakElapsedMs: breakElapsedMs,
            TotalPlannedMs: totalPlannedMs,
            RemainingMs: remainingMs,
            IsOnBreak: isOnBreak,
            BreakRemainingMs: breakRemainingMs,
            IsTimedFinished: isTimedFinished
        );
    }

    public static long ComputeExactEndedAt(FocusSessionEntity session, long nowMs)
    {
        var snapshot = ComputeSnapshot(session, nowMs);
        var totalPlannedMs = snapshot.TotalPlannedMs ?? nowMs;
        var overshoot = Math.Max(0L, snapshot.FocusElapsedMs - totalPlannedMs);
        return Math.Max(session.StartedAt, nowMs - overshoot);
    }

    public static string FormatClock(long ms)
    {
        var totalSeconds = Math.Max(0L, ms / 1000L);
        var hours = totalSeconds / 3600L;
        var minutes = (totalSeconds % 3600L) / 60L;
        var seconds = totalSeconds % 60L;
        return hours > 0L
            ? $"{hours}:{minutes:D2}:{seconds:D2}"
            : $"{minutes:D2}:{seconds:D2}";
    }

    public static string FormatMinutesCompact(int minutes)
    {
        var safe = Math.Max(0, minutes);
        var hrs = safe / 60;
        var mins = safe % 60;
        return hrs > 0 && mins > 0 ? $"{hrs}h {mins}m"
            : hrs > 0 ? $"{hrs}h"
            : $"{mins}m";
    }
}