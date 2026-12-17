using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Identity;

/// <summary>Метаданные устройства, сохраняемые в сессии для экрана «Активные сессии».</summary>
public sealed record RequestContext(string? DeviceName = null, string? IpAddress = null, string? UserAgent = null);

/// <summary>Компактная карточка пользователя внутри <see cref="AuthResponse"/>.</summary>
public sealed record AuthUserDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string? PhotoUrl,
    Guid? CityId,
    string? CityName,
    AccountStatus AccountStatus,
    IReadOnlyList<string> Roles,
    string PreferredLanguage,
    bool EmailConfirmed,
    bool PhoneConfirmed,
    int Reliability,
    DateTimeOffset CreatedAt,
    double AttendanceRate,
    int NoShowCount,
    int GamesPlayed);

public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    AuthUserDto User);

public sealed record SessionDto(
    Guid Id,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastUsedAt,
    DateTimeOffset ExpiresAt,
    string? DeviceName,
    string? IpAddress,
    string? UserAgent,
    bool IsActive,
    DateTimeOffset? RevokedAt);
