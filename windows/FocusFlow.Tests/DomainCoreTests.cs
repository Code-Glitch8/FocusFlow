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
    public void SessionClock_FreezesElapsedTimeWhenPaused()
    {
        var session = new FocusSessionEntity
        {
            Id = "paused-session",
            StartedAt = 1_000,
            EndedAt = 61_000,
            PlannedDurationMinutes = 25,
            Status = SessionStatus.Paused
        };

        var snapshot = SessionClock.ComputeSnapshot(session, 121_000);

        Assert.Equal(60_000, snapshot.FocusElapsedMs);
        Assert.Equal(1_440_000, snapshot.RemainingMs);
        Assert.False(snapshot.IsTimedFinished);
    }

    [Fact]
    public void SessionClock_ExcludesActiveBreakFromFocusElapsedTime()
    {
        var session = new FocusSessionEntity
        {
            Id = "break-session",
            StartedAt = 1_000,
            PlannedDurationMinutes = 25,
            Status = SessionStatus.OnBreak,
            BreakStartedAt = 61_000,
            BreakEndsAt = 361_000
        };

        var snapshot = SessionClock.ComputeSnapshot(session, 121_000);

        Assert.Equal(60_000, snapshot.FocusElapsedMs);
        Assert.Equal(60_000, snapshot.BreakElapsedMs);
        Assert.Equal(1_440_000, snapshot.RemainingMs);
        Assert.Equal(240_000, snapshot.BreakRemainingMs);
        Assert.True(snapshot.IsOnBreak);
    }

    [Fact]
    public void SessionClock_FreezesAnOnBreakSessionWhenPaused()
    {
        var session = new FocusSessionEntity
        {
            Id = "paused-break-session",
            StartedAt = 1_000,
            EndedAt = 121_000,
            PlannedDurationMinutes = 25,
            Status = SessionStatus.Paused,
            BreakStartedAt = 61_000,
            BreakEndsAt = 361_000
        };

        var snapshot = SessionClock.ComputeSnapshot(session, 301_000);

        Assert.Equal(60_000, snapshot.FocusElapsedMs);
        Assert.Equal(60_000, snapshot.BreakElapsedMs);
        Assert.False(snapshot.IsOnBreak);
        Assert.Equal(0, snapshot.BreakRemainingMs);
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

    [Theory]
    [InlineData("chrome", "chrome.exe")]
    [InlineData("Discord", "discord")]
    [InlineData("steam", "STEAM.EXE")]
    public void WindowsProcessPolicy_MatchesExplicitProcessNames(string processName, string rule)
    {
        Assert.True(WindowsProcessPolicy.ShouldBlock(processName, null, new[] { rule }));
    }

    [Fact]
    public void WindowsProcessPolicy_MatchesExecutablePath()
    {
        Assert.True(WindowsProcessPolicy.ShouldBlock(
            "Discord",
            @"C:\Users\Student\AppData\Local\Discord\Discord.exe",
            new[] { "Discord.exe" }));
    }

    [Fact]
    public void WindowsProcessPolicy_DoesNotBlockWhenNoExplicitAppsAreConfigured()
    {
        Assert.False(WindowsProcessPolicy.ShouldBlock("chrome", null, Array.Empty<string>()));
    }

    [Theory]
    [InlineData("explorer")]
    [InlineData("winlogon")]
    [InlineData("svchost")]
    [InlineData("lsass")]
    [InlineData("FocusFlow")]
    public void WindowsProcessPolicy_NeverBlocksProtectedProcesses(string processName)
    {
        Assert.False(WindowsProcessPolicy.ShouldBlock(processName, null, new[] { processName }));
    }

    [Fact]
    public void WindowsProcessPolicy_AllowedAppTakesPriorityOverBlockRule()
    {
        Assert.False(WindowsProcessPolicy.ShouldBlock(
            "chrome",
            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            new[] { "chrome" },
            new[] { "chrome.exe" }));
    }
}
