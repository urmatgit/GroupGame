using GroupGame.Application.Features.Identity;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace GroupGame.UnitTests.Identity;

public sealed class LoginAttemptTrackerTests
{
    private const string Email = "PLAYER@GROUPGAME.LOCAL";

    private static LoginAttemptTracker Create(TestClock clock) =>
        new(new MemoryCache(new MemoryCacheOptions()), clock);

    [Fact]
    public void LocksAccountAfterMaxFailures()
    {
        var clock = new TestClock();
        var tracker = Create(clock);

        for (var attempt = 1; attempt < LoginAttemptTracker.MaxFailures; attempt++)
        {
            Assert.False(tracker.RegisterFailure(Email));
            Assert.False(tracker.IsLockedOut(Email));
        }

        Assert.True(tracker.RegisterFailure(Email));
        Assert.True(tracker.IsLockedOut(Email));
    }

    [Fact]
    public void LockExpiresAfterLockoutDuration()
    {
        var clock = new TestClock();
        var tracker = Create(clock);

        for (var i = 0; i < LoginAttemptTracker.MaxFailures; i++) tracker.RegisterFailure(Email);
        Assert.True(tracker.IsLockedOut(Email));

        clock.Advance(LoginAttemptTracker.LockoutDuration + TimeSpan.FromSeconds(1));

        Assert.False(tracker.IsLockedOut(Email));
    }

    [Fact]
    public void SuccessfulLoginResetsFailures()
    {
        var clock = new TestClock();
        var tracker = Create(clock);

        for (var i = 0; i < LoginAttemptTracker.MaxFailures - 1; i++) tracker.RegisterFailure(Email);
        tracker.RegisterSuccess(Email);

        for (var i = 0; i < LoginAttemptTracker.MaxFailures - 1; i++)
        {
            Assert.False(tracker.RegisterFailure(Email));
        }

        Assert.False(tracker.IsLockedOut(Email));
    }

    [Fact]
    public void FailureWindowResetsOldAttempts()
    {
        var clock = new TestClock();
        var tracker = Create(clock);

        for (var i = 0; i < LoginAttemptTracker.MaxFailures - 1; i++) tracker.RegisterFailure(Email);

        clock.Advance(LoginAttemptTracker.FailureWindow + TimeSpan.FromSeconds(1));

        for (var i = 0; i < LoginAttemptTracker.MaxFailures - 1; i++)
        {
            Assert.False(tracker.RegisterFailure(Email));
        }

        Assert.False(tracker.IsLockedOut(Email));
    }

    [Fact]
    public void UnknownEmailIsNeverLockedOut()
    {
        var tracker = Create(new TestClock());

        Assert.False(tracker.IsLockedOut(string.Empty));
        Assert.False(tracker.RegisterFailure(string.Empty));
    }
}
