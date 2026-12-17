using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Users;

public sealed record UserSportDto(
    Guid SportId,
    string SportCode,
    string SportName,
    Guid? LevelId,
    string? LevelName);

public sealed record UpdateUserSportItem(Guid SportId, Guid? LevelId);

public sealed record UpdatePhotoResponse(string PhotoUrl);

/// <summary>Полный собственный профиль (<c>GET /api/users/me</c>).</summary>
public sealed record MeProfileDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string DisplayName,
    string? PhotoUrl,
    string? PhoneNumber,
    Guid? CityId,
    string? CityName,
    string PreferredLanguage,
    AccountStatus AccountStatus,
    IReadOnlyList<string> Roles,
    bool EmailConfirmed,
    bool PhoneConfirmed,
    int Reliability,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt,
    IReadOnlyList<UserSportDto> Sports,
    double? Rating,
    int RatingCount,
    AttendanceSummary Attendance);

/// <summary>Публичное представление пользователя: без email, телефона и приватных настроек.</summary>
public sealed record PublicUserProfileDto(
    Guid Id,
    string DisplayName,
    string? PhotoUrl,
    Guid? CityId,
    string? CityName,
    DateTimeOffset CreatedAt,
    IReadOnlyList<UserSportDto> Sports,
    double? Rating,
    int RatingCount,
    AttendanceSummary Attendance);

public sealed record RatingAuthorDto(Guid Id, string DisplayName, string? PhotoUrl);

public sealed record UserRatingDto(
    Guid Id,
    Guid GameId,
    string GameName,
    int Score,
    string? Comment,
    DateTimeOffset CreatedAt,
    RatingAuthorDto FromUser);

public sealed record MyGameDto(
    Guid Id,
    string Name,
    string SportName,
    string? CityName,
    string? VenueName,
    DateTimeOffset StartDateTimeUtc,
    DateTimeOffset EndDateTimeUtc,
    GameStatus Status,
    string Role,
    ParticipantStatus? MyParticipantStatus,
    int MaxPlayers,
    int OccupiedPlaces,
    int WaitlistCount,
    int FreePlaces,
    decimal PriceAmount,
    string Currency);
