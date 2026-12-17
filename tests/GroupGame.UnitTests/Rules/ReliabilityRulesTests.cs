using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using Xunit;

namespace GroupGame.UnitTests.Rules;

public sealed class ReliabilityRulesTests
{
    private static ReliabilityState Run(params AttendanceStatus[] history) =>
        ReliabilityRules.Recalculate(history);

    [Fact]
    public void ExampleFromRequirement_MatchesExpectedSequence()
    {
        var expected = new (AttendanceStatus Status, int Reliability)[]
        {
            (AttendanceStatus.NoShow, 90),
            (AttendanceStatus.NoShow, 80),
            (AttendanceStatus.Attended, 80),
            (AttendanceStatus.Attended, 80),
            (AttendanceStatus.Attended, 90),
            (AttendanceStatus.Attended, 90),
            (AttendanceStatus.Attended, 90),
            (AttendanceStatus.Attended, 100),
            (AttendanceStatus.NoShow, 90),
            (AttendanceStatus.NoShow, 80),
            (AttendanceStatus.NoShow, 70),
        };

        var history = new List<AttendanceStatus>();
        foreach (var (status, reliability) in expected)
        {
            history.Add(status);
            var state = ReliabilityRules.Recalculate(history);
            Assert.Equal(reliability, state.Reliability);
        }

        var final = ReliabilityRules.Recalculate(history);
        Assert.True(final.BlacklistTriggered);
        Assert.Equal(70, final.Reliability);
    }

    [Fact]
    public void ThreeConsecutiveNoShows_TriggerBlacklist()
    {
        var state = Run(AttendanceStatus.NoShow, AttendanceStatus.NoShow, AttendanceStatus.NoShow);

        Assert.Equal(70, state.Reliability);
        Assert.True(state.BlacklistTriggered);
        Assert.Equal(3, state.ConsecutiveNoShow);
    }

    [Fact]
    public void AttendedStreak_DoesNotResetOnExcused()
    {
        var state = Run(AttendanceStatus.Attended, AttendanceStatus.Excused, AttendanceStatus.Attended);

        Assert.Equal(100, state.Reliability);
        Assert.Equal(2, state.ConsecutiveAttended);
        Assert.False(state.BlacklistTriggered);
    }

    [Fact]
    public void NoShow_ResetsAttendedStreak()
    {
        var state = Run(AttendanceStatus.Attended, AttendanceStatus.Attended, AttendanceStatus.NoShow,
            AttendanceStatus.Attended, AttendanceStatus.Attended);

        Assert.Equal(90, state.Reliability);
        Assert.Equal(2, state.ConsecutiveAttended);
    }

    [Fact]
    public void RecoveredReliability_DoesNotTriggerBlacklistAgain()
    {
        var state = Run(
            AttendanceStatus.NoShow, AttendanceStatus.NoShow, AttendanceStatus.NoShow,
            AttendanceStatus.Attended, AttendanceStatus.Attended, AttendanceStatus.Attended);

        Assert.Equal(80, state.Reliability);
        Assert.Equal(0, state.ConsecutiveNoShow);
        Assert.False(state.BlacklistTriggered);
    }

    [Fact]
    public void NewNoShowAfterRecovery_TriggersBlacklistAgain()
    {
        var state = Run(
            AttendanceStatus.NoShow, AttendanceStatus.NoShow, AttendanceStatus.NoShow,
            AttendanceStatus.Attended, AttendanceStatus.Attended, AttendanceStatus.Attended,
            AttendanceStatus.NoShow);

        Assert.Equal(70, state.Reliability);
        Assert.True(state.BlacklistTriggered);
    }

    [Fact]
    public void Reliability_NeverExceeds100_AndNeverBelow0()
    {
        var attended = Enumerable.Repeat(AttendanceStatus.Attended, 50).ToArray();
        Assert.Equal(100, ReliabilityRules.Recalculate(attended).Reliability);

        var noShows = Enumerable.Repeat(AttendanceStatus.NoShow, 20).ToArray();
        var state = ReliabilityRules.Recalculate(noShows);
        Assert.Equal(0, state.Reliability);
        Assert.True(state.BlacklistTriggered);
    }
}
