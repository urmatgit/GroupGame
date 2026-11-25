using System.Text.Json;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Notifications;
using GroupGame.Domain.Enums;
using Xunit;

namespace GroupGame.UnitTests.Notifications;

/// <summary>Unit tests for notification DTO mapping (deep-link data, device platform validation).</summary>
public sealed class NotificationMappingTests
{
    [Fact]
    public void ParseData_ReturnsNullForEmptyPayload()
    {
        Assert.Null(NotificationMappings.ParseData(null));
        Assert.Null(NotificationMappings.ParseData("   "));
    }

    [Fact]
    public void ParseData_ReturnsJsonObjectForDeepLink()
    {
        var data = NotificationMappings.ParseData("{\"gameId\":\"a7e1c0e2-0000-4000-8000-000000000001\"}");

        Assert.NotNull(data);
        Assert.Equal(JsonValueKind.Object, data!.Value.ValueKind);
        Assert.True(data.Value.TryGetProperty("gameId", out var gameId));
        Assert.Equal("a7e1c0e2-0000-4000-8000-000000000001", gameId.GetString());
    }

    [Fact]
    public void ParseData_ReturnsNullForBrokenJson()
    {
        Assert.Null(NotificationMappings.ParseData("{not-json"));
    }

    [Fact]
    public void ToDto_MapsEveryTypeAndChannel()
    {
        var preferences = NotificationPreferenceRules.Create(false, true, new[]
        {
            new NotificationPreferenceRow(NotificationType.GameCancelled, NotificationChannel.Email, false)
        });

        var dto = NotificationMappings.ToDto(preferences);

        Assert.False(dto.PushEnabled);
        Assert.True(dto.EmailEnabled);
        Assert.Equal(Enum.GetValues<NotificationType>().Length, dto.PerType.Count);

        var cancelled = dto.PerType[nameof(NotificationType.GameCancelled)];
        Assert.True(cancelled.Push);
        Assert.False(cancelled.Email);
        Assert.True(cancelled.InApp);

        var defaultType = dto.PerType[nameof(NotificationType.NewRating)];
        Assert.True(defaultType.Push);
        Assert.True(defaultType.Email);
        Assert.True(defaultType.InApp);
    }

    [Theory]
    [InlineData("ios", "ios")]
    [InlineData("Android", "android")]
    [InlineData(" WEB ", "web")]
    public void NormalizePlatform_AcceptsKnownPlatforms(string raw, string expected)
    {
        Assert.Equal(expected, NotificationMappings.NormalizePlatform(raw));
    }

    [Fact]
    public void NormalizePlatform_AllowsEmpty()
    {
        Assert.Null(NotificationMappings.NormalizePlatform(null));
        Assert.Null(NotificationMappings.NormalizePlatform("  "));
    }

    [Fact]
    public void NormalizePlatform_RejectsUnknownPlatform()
    {
        var exception = Assert.Throws<AppException>(() => NotificationMappings.NormalizePlatform("symbian"));
        Assert.Equal(ErrorCodes.Validation, exception.Code);
    }

    [Fact]
    public void ToDto_MapsPersistedNotification()
    {
        var notification = new GroupGame.Domain.Entities.Notification
        {
            UserId = Guid.NewGuid(),
            Type = NotificationType.ModerationAction,
            Title = "Действие модерации",
            Message = "Предупреждение",
            IsRead = true,
            CreatedAt = DateTimeOffset.UtcNow,
            ReadAt = DateTimeOffset.UtcNow,
            DataJson = "{\"complaintId\":\"a7e1c0e2-0000-4000-8000-000000000002\"}"
        };

        var dto = NotificationMappings.ToDto(notification);

        Assert.Equal(notification.Id, dto.Id);
        Assert.Equal(NotificationType.ModerationAction, dto.Type);
        Assert.True(dto.IsRead);
        Assert.NotNull(dto.Data);
    }
}
