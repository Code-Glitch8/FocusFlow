using FocusFlow.Core.Domain.Models;
using FocusFlow.Core.Domain.Services;
using Xunit;

namespace FocusFlow.Tests;

public sealed class DomainCoreTests
{
    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(1000, "00:01")]
    [InlineData(61000, "01:01")]
    [InlineData(3661000, "1:01:01")]
    public void SessionClock_FormatsClockValues(long milliseconds, string expected)
    {
        Assert.Equal(expected, SessionClock.FormatClock(milliseconds));
    }

    [Theory]
    [InlineData(0, "0m")]
    [InlineData(45, "45m")]
    [InlineData(60, "1h")]
    [InlineData(90, "1h 30m")]
    public void SessionClock_FormatsCompactMinutes(int minutes, string expected)
    {
        Assert.Equal(expected, SessionClock.FormatMinutesCompact(minutes));
    }

    [Fact]
    public void SessionClock_ComputesRemainingTimeForActiveTimedSession()
    {
        var session = new FocusSessionEntity
        {
            Id = "test-session",
            StartedAt = 1_000,
            PlannedDurationMinutes = 25,
            Status = SessionStatus.Active
        };

        var snapshot = SessionClock.ComputeSnapshot(session, 61_000);

        Assert.Equal(60_000, snapshot.FocusElapsedMs);
        Assert.Equal(1_440_000, snapshot.RemainingMs);
        Assert.False(snapshot.IsTimedFinished);
    }

    [Fact]
    public void EarnedBreakCalculator_LongBreakTakesPriorityWhenBothThresholdsAreReached()
    {
        var result = EarnedBreakCalculator.CheckBreakEligibility(3, new BreakConfig());

        Assert.True(result.HasBreak);
        Assert.Equal(15, result.BreakMinutes);
        Assert.True(result.IsLongBreak);
    }

    [Fact]
    public void EarnedBreakCalculator_DoesNotOfferBreakBeforeThreshold()
    {
        var result = EarnedBreakCalculator.CheckBreakEligibility(0, new BreakConfig());

        Assert.False(result.HasBreak);
        Assert.Equal(0, result.BreakMinutes);
        Assert.False(result.IsLongBreak);
    }
}
