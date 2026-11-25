using GroupGame.Application.Features.Subscriptions;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Xunit;

namespace GroupGame.UnitTests.Subscriptions;

public sealed class EntitlementPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 5, 1, 10, 0, 0, TimeSpan.Zero);

    private static Subscription Subscription(SubscriptionStatus status, DateTimeOffset periodEnd) => new()
    {
        Status = status,
        CurrentPeriodStart = Now.AddDays(-1),
        CurrentPeriodEnd = periodEnd
    };

    [Fact]
    public void FreeUserWithoutSubscription_HasNoEntitlements()
    {
        Assert.False(EntitlementPolicy.IsSubscriptionActive(null, Now));
    }

    [Fact]
    public void ActiveSubscriptionIsActive()
    {
        Assert.True(EntitlementPolicy.IsSubscriptionActive(
            Subscription(SubscriptionStatus.Active, Now.AddDays(10)), Now));
    }

    [Theory]
    [InlineData(SubscriptionStatus.Cancelled)]
    [InlineData(SubscriptionStatus.Expired)]
    [InlineData(SubscriptionStatus.Pending)]
    public void NonActiveSubscription_IsNotActive(SubscriptionStatus status)
    {
        var subscription = Subscription(status, Now.AddDays(10));

        Assert.False(EntitlementPolicy.IsSubscriptionActive(subscription, Now));
    }

    [Fact]
    public void ExpiredPeriodIsNotActive()
    {
        var subscription = Subscription(SubscriptionStatus.Active, Now.AddMinutes(-1));

        Assert.False(EntitlementPolicy.IsSubscriptionActive(subscription, Now));
    }

    [Fact]
    public void NullLimitMeansUnlimited()
    {
        Assert.False(EntitlementPolicy.IsLimitReached(null, 10_000));
        Assert.Null(EntitlementPolicy.Remaining(null, 10_000));
    }

    [Theory]
    [InlineData(3, 0, false)]
    [InlineData(3, 2, false)]
    [InlineData(3, 3, true)]
    [InlineData(3, 4, true)]
    public void LimitIsReachedWhenUsageMeetsLimit(int limit, int used, bool expected)
    {
        Assert.Equal(expected, EntitlementPolicy.IsLimitReached(limit, used));
    }

    [Theory]
    [InlineData(3, 0, 3)]
    [InlineData(3, 2, 1)]
    [InlineData(3, 5, 0)]
    public void RemainingNeverGoesNegative(int limit, int used, int expected)
    {
        Assert.Equal(expected, EntitlementPolicy.Remaining(limit, used));
    }
}
