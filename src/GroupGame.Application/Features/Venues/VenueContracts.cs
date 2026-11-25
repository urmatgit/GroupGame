using GroupGame.Domain.Entities;

namespace GroupGame.Application.Features.Venues;

/// <summary>Контракты личных площадок организатора (docs/API.md §Площадки).</summary>
public sealed record CreateOrganizerVenueRequest(
    Guid CityId,
    string Name,
    string Address,
    double? Latitude = null,
    double? Longitude = null,
    string? Description = null,
    string? ContactInfo = null);

public sealed record UpdateOrganizerVenueRequest(
    Guid? CityId = null,
    string? Name = null,
    string? Address = null,
    double? Latitude = null,
    double? Longitude = null,
    string? Description = null,
    string? ContactInfo = null,
    bool? IsActive = null);

public sealed record VenueConflictDto(
    Guid GameId,
    string GameName,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc);

/// <summary>
/// Результат проверки занятости площадки на интервале [StartUtc, EndUtc).
/// Используется и серверной валидацией при создании/изменении игры, и UI (запрет выбора занятого зала).
/// </summary>
public sealed record VenueAvailabilityDto(
    Guid VenueId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    bool IsAvailable,
    IReadOnlyList<VenueConflictDto> Conflicts);

internal static class VenueValidation
{
    public const int MinDurationMinutes = 15;
    public const int MaxDurationMinutes = 24 * 60;

    public static string RequireName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw GroupGame.Application.Common.AppExceptions.Validation("Название площадки обязательно.");
        var trimmed = name.Trim();
        if (trimmed.Length > 200)
            throw GroupGame.Application.Common.AppExceptions.Validation("Название площадки не должно превышать 200 символов.");
        return trimmed;
    }

    public static string RequireAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
            throw GroupGame.Application.Common.AppExceptions.Validation("Адрес площадки обязателен.");
        var trimmed = address.Trim();
        if (trimmed.Length > 300)
            throw GroupGame.Application.Common.AppExceptions.Validation("Адрес площадки не должен превышать 300 символов.");
        return trimmed;
    }

    public static string? OptionalText(string? value, int maxLength, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw GroupGame.Application.Common.AppExceptions.Validation(
                $"Поле «{fieldName}» не должно превышать {maxLength} символов.");
        return trimmed;
    }

    public static void ValidateCoordinates(double? latitude, double? longitude)
    {
        if (latitude is { } lat && lat is < -90 or > 90)
            throw GroupGame.Application.Common.AppExceptions.Validation("Широта должна быть в диапазоне -90..90.");
        if (longitude is { } lon && lon is < -180 or > 180)
            throw GroupGame.Application.Common.AppExceptions.Validation("Долгота должна быть в диапазоне -180..180.");
    }

    public static int EnsureDuration(int durationMinutes)
    {
        if (durationMinutes is < MinDurationMinutes or > MaxDurationMinutes)
            throw GroupGame.Application.Common.AppExceptions.Validation(
                $"Продолжительность должна быть от {MinDurationMinutes} до {MaxDurationMinutes} минут.");
        return durationMinutes;
    }
}
