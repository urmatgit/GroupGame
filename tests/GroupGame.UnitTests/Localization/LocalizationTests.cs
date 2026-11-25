using GroupGame.Application.Common;
using GroupGame.Application.Features.Notifications;
using GroupGame.Domain.Enums;
using Xunit;

namespace GroupGame.UnitTests.Localization;

/// <summary>Многоязычность: определение языка, локализация ошибок API и уведомлений.</summary>
public sealed class LocalizationTests
{
    [Theory]
    [InlineData("ru", "ru")]
    [InlineData("ru-RU", "ru")]
    [InlineData("en", "en")]
    [InlineData("en-US", "en")]
    [InlineData("ky", "ky")]
    [InlineData("ky-KG", "ky")]
    [InlineData("kg", "ky")]
    [InlineData("de", "ru")]
    [InlineData(null, "ru")]
    public void Normalize_ResolvesSupportedLanguage(string? input, string expected) =>
        Assert.Equal(expected, UserLanguages.Normalize(input));

    [Theory]
    [InlineData("en-US,en;q=0.9,ru;q=0.8", "en")]
    [InlineData("ky-KG,ru;q=0.5", "ky")]
    [InlineData("de-DE,ru;q=0.7", "ru")]
    [InlineData("", "ru")]
    [InlineData(null, "ru")]
    public void FromAcceptLanguage_PicksFirstSupported(string? header, string expected) =>
        Assert.Equal(expected, UserLanguages.FromAcceptLanguage(header));

    [Theory]
    [InlineData("ru", "ru-RU")]
    [InlineData("en", "en-US")]
    [InlineData("ky", "ky-KG")]
    public void ToLocaleTag_MapsLanguages(string language, string expected) =>
        Assert.Equal(expected, UserLanguages.ToLocaleTag(language));

    [Fact]
    public void ErrorLocalization_TranslatesKnownCodes()
    {
        Assert.Contains("booked", ErrorLocalization.Detail(ErrorCodes.VenueTimeConflict, "en", "fallback"));
        Assert.Contains("ээленген", ErrorLocalization.Detail(ErrorCodes.VenueTimeConflict, "ky", "fallback"));
        Assert.Equal("fallback", ErrorLocalization.Detail(ErrorCodes.VenueTimeConflict, "ru", "fallback"));
        Assert.Equal("fallback", ErrorLocalization.Detail("UNKNOWN_CODE", "en", "fallback"));
    }

    [Fact]
    public void NotificationLocalization_TranslatesParticipantJoined()
    {
        var parameters = new Dictionary<string, string?>
        {
            ["gameName"] = "Волейбол на закате",
            ["participantName"] = "Иван Кузнецов",
            ["participantStatus"] = "Main"
        };

        Assert.True(NotificationLocalization.TryLocalize(NotificationType.ParticipantJoined, "en", parameters,
            out var title, out var message));
        Assert.Equal("New participant", title);
        Assert.Contains("Иван Кузнецов", message);
        Assert.Contains("Волейбол на закате", message);

        Assert.True(NotificationLocalization.TryLocalize(NotificationType.ParticipantJoined, "ky", parameters,
            out var kyTitle, out var kyMessage));
        Assert.Equal("Жаңы катышуучу", kyTitle);
        Assert.Contains("Иван Кузнецов", kyMessage);

        // Русский не переводим — используется исходный текст handler'а.
        Assert.False(NotificationLocalization.TryLocalize(NotificationType.ParticipantJoined, "ru", parameters,
            out _, out _));
    }

    [Fact]
    public void NotificationLocalization_DropsMissingGameName()
    {
        Assert.True(NotificationLocalization.TryLocalize(NotificationType.JoinConfirmed, "en",
            new Dictionary<string, string?>(), out _, out var message));
        Assert.DoesNotContain("{", message);
        Assert.DoesNotContain("“”", message);
        Assert.False(string.IsNullOrWhiteSpace(message));
    }
}
