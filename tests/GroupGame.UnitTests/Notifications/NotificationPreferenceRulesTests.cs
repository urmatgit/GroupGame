using GroupGame.Application.Features.Notifications;
using GroupGame.Domain.Enums;
using Xunit;

namespace GroupGame.UnitTests.Notifications;

/// <summary>Unit tests for the notification preference rules (ТЗ §16, BUSINESS_RULES R40–R42).</summary>
public sealed class NotificationPreferenceRulesTests
{
    [Fact]
    public void DefaultPreferences_EnableEveryChannelForEveryType()
    {
        var preferences = UserNotificationPreferences.Default;

        Assert.True(preferences.PushEnabled);
        Assert.True(preferences.EmailEnabled);
        foreach (var type in NotificationPreferenceRules.AllTypes)
        {
            Assert.True(preferences.IsEnabled(type, NotificationChannel.Push));
            Assert.True(preferences.IsEnabled(type, NotificationChannel.Email));
            Assert.True(preferences.IsEnabled(type, NotificationChannel.InApp));
        }
    }

    [Fact]
    public void Create_WithoutRows_FallsBackToEnabled()
    {
        var preferences = NotificationPreferenceRules.Create(true, true,
            Array.Empty<NotificationPreferenceRow>());

        Assert.Equal(ChannelPreference.Enabled, preferences.For(NotificationType.GameCancelled));
    }

    [Fact]
    public void Create_AppliesPersistedRowsPerChannel()
    {
        var rows = new[]
        {
            new NotificationPreferenceRow(NotificationType.GameCancelled, NotificationChannel.Push, false),
            new NotificationPreferenceRow(NotificationType.GameCancelled, NotificationChannel.Email, false),
            new NotificationPreferenceRow(NotificationType.GameCancelled, NotificationChannel.InApp, true)
        };

        var preferences = NotificationPreferenceRules.Create(true, true, rows);

        Assert.False(preferences.IsEnabled(NotificationType.GameCancelled, NotificationChannel.Push));
        Assert.False(preferences.IsEnabled(NotificationType.GameCancelled, NotificationChannel.Email));
        Assert.True(preferences.IsEnabled(NotificationType.GameCancelled, NotificationChannel.InApp));
        Assert.True(preferences.IsEnabled(NotificationType.Reminder24h, NotificationChannel.Push));
    }

    [Fact]
    public void GlobalPushSwitch_DisablesPushButKeepsInAppAndEmail()
    {
        var preferences = NotificationPreferenceRules.Create(false, true,
            Array.Empty<NotificationPreferenceRow>());

        Assert.False(preferences.IsEnabled(NotificationType.JoinConfirmed, NotificationChannel.Push));
        Assert.True(preferences.IsEnabled(NotificationType.JoinConfirmed, NotificationChannel.Email));
        Assert.True(preferences.IsEnabled(NotificationType.JoinConfirmed, NotificationChannel.InApp));
    }

    [Fact]
    public void GlobalEmailSwitch_DisablesEmailOnly()
    {
        var preferences = NotificationPreferenceRules.Create(true, false,
            Array.Empty<NotificationPreferenceRow>());

        Assert.False(preferences.IsEnabled(NotificationType.NewRating, NotificationChannel.Email));
        Assert.True(preferences.IsEnabled(NotificationType.NewRating, NotificationChannel.Push));
        Assert.True(preferences.IsEnabled(NotificationType.NewRating, NotificationChannel.InApp));
    }

    [Fact]
    public void ShouldQueuePush_RequiresPlatformAndUserAndTypeSwitches()
    {
        var enabled = UserNotificationPreferences.Default;
        var disabledType = NotificationPreferenceRules.Create(true, true, new[]
        {
            new NotificationPreferenceRow(NotificationType.GameFull, NotificationChannel.Push, false)
        });
        var pushOff = NotificationPreferenceRules.Create(false, true,
            Array.Empty<NotificationPreferenceRow>());

        Assert.True(NotificationPreferenceRules.ShouldQueuePush(true, enabled, NotificationType.GameFull));
        Assert.False(NotificationPreferenceRules.ShouldQueuePush(false, enabled, NotificationType.GameFull));
        Assert.False(NotificationPreferenceRules.ShouldQueuePush(true, disabledType, NotificationType.GameFull));
        Assert.False(NotificationPreferenceRules.ShouldQueuePush(true, pushOff, NotificationType.GameFull));
    }

    [Fact]
    public void Merge_PartialUpdate_PreservesOtherChannels()
    {
        var current = NotificationPreferenceRules.Create(true, true, new[]
        {
            new NotificationPreferenceRow(NotificationType.Reminder24h, NotificationChannel.Push, false)
        });

        var updates = new Dictionary<NotificationType, ChannelPreference?>
        {
            [NotificationType.Reminder24h] = new ChannelPreference(true, false, true)
        };

        var merged = NotificationPreferenceRules.Merge(current, pushEnabled: null, emailEnabled: null, updates);

        Assert.True(merged.For(NotificationType.Reminder24h).Push);
        Assert.False(merged.For(NotificationType.Reminder24h).Email);
        Assert.True(merged.For(NotificationType.Reminder24h).InApp);
        Assert.True(merged.PushEnabled);
        Assert.True(merged.EmailEnabled);
    }

    [Fact]
    public void Merge_GlobalFlagsOverrideCurrentState()
    {
        var merged = NotificationPreferenceRules.Merge(UserNotificationPreferences.Default,
            pushEnabled: false, emailEnabled: false,
            new Dictionary<NotificationType, ChannelPreference?>());

        Assert.False(merged.PushEnabled);
        Assert.False(merged.EmailEnabled);
    }

    [Theory]
    [InlineData("joinConfirmed", NotificationType.JoinConfirmed)]
    [InlineData("GameCancelled", NotificationType.GameCancelled)]
    [InlineData("reminder3h", NotificationType.Reminder3h)]
    public void TryParseType_AcceptsCamelCaseAndPascalCase(string raw, NotificationType expected)
    {
        Assert.True(NotificationPreferenceRules.TryParseType(raw, out var parsed));
        Assert.Equal(expected, parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("42")]
    public void TryParseType_RejectsUnknownValues(string raw)
    {
        Assert.False(NotificationPreferenceRules.TryParseType(raw, out _));
    }

    [Fact]
    public void TryParseChannel_AcceptsKnownChannels()
    {
        Assert.True(NotificationPreferenceRules.TryParseChannel("push", out var push));
        Assert.Equal(NotificationChannel.Push, push);
        Assert.False(NotificationPreferenceRules.TryParseChannel("sms", out _));
    }

    [Fact]
    public void AllTypes_CoverEveryDomainNotificationType()
    {
        var domainTypes = Enum.GetValues<NotificationType>();
        Assert.Equal(domainTypes.Length, NotificationPreferenceRules.AllTypes.Count);
        Assert.All(domainTypes, type => Assert.Contains(type, NotificationPreferenceRules.AllTypes));
    }
}
