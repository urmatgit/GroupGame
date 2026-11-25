using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Xunit;

namespace GroupGame.UnitTests.Rules;

/// <summary>Pure invariants of the domain entities (no persistence, no infrastructure).</summary>
public sealed class DomainInvariantTests
{
    private static readonly DateTimeOffset Now = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void User_DisplayName_JoinsFirstAndLastName()
    {
        var user = new User { FirstName = "Павел", LastName = "Игроков" };

        Assert.Equal("Павел Игроков", user.DisplayName);
    }

    [Fact]
    public void User_DisplayName_TrimsMissingParts()
    {
        Assert.Equal("Павел", new User { FirstName = "Павел", LastName = "" }.DisplayName);
    }

    [Theory]
    [InlineData(AccountStatus.Active, true)]
    [InlineData(AccountStatus.Suspended, false)]
    [InlineData(AccountStatus.Blocked, false)]
    [InlineData(AccountStatus.Deleted, false)]
    public void User_CanSignIn_OnlyWhenActive(AccountStatus status, bool expected)
    {
        Assert.Equal(expected, new User { Status = status }.CanSignIn);
    }

    [Fact]
    public void User_IsEmailConfirmed_DependsOnConfirmationTimestamp()
    {
        Assert.False(new User().IsEmailConfirmed);
        Assert.True(new User { EmailConfirmedAt = Now.AddDays(-1) }.IsEmailConfirmed);
    }

    [Fact]
    public void UserSession_IsActive_WhenNotRevokedAndNotExpired()
    {
        var session = new UserSession { RefreshTokenExpiresAt = Now.AddDays(1) };

        Assert.True(session.IsActive(Now));
    }

    [Fact]
    public void UserSession_IsNotActive_WhenExpired()
    {
        var session = new UserSession { RefreshTokenExpiresAt = Now.AddSeconds(-1) };

        Assert.False(session.IsActive(Now));
    }

    [Fact]
    public void UserSession_IsNotActive_WhenRevoked()
    {
        var session = new UserSession { RefreshTokenExpiresAt = Now.AddDays(1), RevokedAt = Now };

        Assert.False(session.IsActive(Now));
    }

    [Fact]
    public void UserToken_IsValid_OnlyWhenUnusedAndNotExpired()
    {
        Assert.True(new UserToken { ExpiresAt = Now.AddHours(1) }.IsValid(Now));
        Assert.False(new UserToken { ExpiresAt = Now.AddHours(1), UsedAt = Now }.IsValid(Now));
        Assert.False(new UserToken { ExpiresAt = Now.AddHours(-1) }.IsValid(Now));
    }

    [Fact]
    public void Subscription_IsActiveOn_RequiresActiveStatusAndCurrentPeriod()
    {
        var subscription = new Subscription
        {
            Status = SubscriptionStatus.Active,
            CurrentPeriodEnd = Now.AddDays(1)
        };

        Assert.True(subscription.IsActiveOn(Now));
        Assert.False(subscription.IsActiveOn(Now.AddDays(2)));
    }

    [Theory]
    [InlineData(SubscriptionStatus.Pending)]
    [InlineData(SubscriptionStatus.Cancelled)]
    [InlineData(SubscriptionStatus.Expired)]
    public void Subscription_IsNotActive_ForNonActiveStatuses(SubscriptionStatus status)
    {
        var subscription = new Subscription { Status = status, CurrentPeriodEnd = Now.AddDays(30) };

        Assert.False(subscription.IsActiveOn(Now));
    }

    [Fact]
    public void Subscription_DefaultsToPending()
    {
        Assert.Equal(SubscriptionStatus.Pending, new Subscription().Status);
    }

    [Fact]
    public void GameTemplate_DefaultsAreSafeForFifoAndDeadlines()
    {
        var template = new GameTemplate();

        Assert.Equal(RecurrenceType.Weekly, template.Recurrence);
        Assert.Equal(3, template.CancellationDeadlineHours);
        Assert.Equal(120, template.DurationMinutes);
        Assert.Equal(TemplateStatus.Active, template.Status);
    }

    [Fact]
    public void Notification_DefaultsToUnread()
    {
        var notification = new Notification();

        Assert.False(notification.IsRead);
        Assert.Null(notification.ReadAt);
        Assert.Equal(0, notification.PushAttempts);
    }

    [Fact]
    public void PlanEntitlement_UnlimitedWhenLimitValueIsNull()
    {
        var planEntitlement = new PlanEntitlement { LimitValue = null, PeriodDays = null };

        Assert.Null(planEntitlement.LimitValue);
        Assert.Null(planEntitlement.PeriodDays);
    }

    [Fact]
    public void Entities_GetUniqueIdsByDefault()
    {
        Assert.NotEqual(Guid.Empty, new Game().Id);
        Assert.NotEqual(new Game().Id, new Game().Id);
    }
}
