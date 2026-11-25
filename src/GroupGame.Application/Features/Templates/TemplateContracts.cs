using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Templates;

/// <summary>Recurring game template returned by /api/game-templates.</summary>
public sealed record GameTemplateDto(
    Guid Id,
    Guid OrganizerId,
    string Name,
    Guid SportId,
    string? SportName,
    Guid? LevelId,
    string? LevelName,
    Guid? VenueId,
    string? VenueName,
    Guid? CityId,
    string? CityName,
    string? CustomAddress,
    string? Description,
    string? Rules,
    int DurationMinutes,
    TimeOnly StartTimeLocal,
    RecurrenceType Recurrence,
    IReadOnlyList<int> DaysOfWeek,
    DateOnly StartDate,
    DateOnly? EndDate,
    int? OccurrencesCount,
    int MaxPlayers,
    decimal PriceAmount,
    string Currency,
    string TimeZoneId,
    GameVisibility Visibility,
    int CancellationDeadlineHours,
    TemplateStatus Status,
    int GeneratedCount,
    DateTimeOffset? NextOccurrenceUtc,
    DateOnly? GeneratedUntil,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateGameTemplateRequest(
    Guid SportId,
    string Name,
    Guid? LevelId,
    Guid? VenueId,
    Guid? CityId,
    string? CustomAddress,
    string? Description,
    string? Rules,
    int DurationMinutes,
    TimeOnly StartTimeLocal,
    RecurrenceType Recurrence,
    IReadOnlyList<int>? DaysOfWeek,
    DateOnly StartDate,
    DateOnly? EndDate,
    int? OccurrencesCount,
    int MaxPlayers,
    decimal PriceAmount,
    string? Currency,
    string? TimeZoneId,
    GameVisibility Visibility = GameVisibility.Public,
    int? CancellationDeadlineHours = null);

public sealed record UpdateGameTemplateRequest(
    string? Name = null,
    Guid? LevelId = null,
    Guid? VenueId = null,
    Guid? CityId = null,
    string? CustomAddress = null,
    string? Description = null,
    string? Rules = null,
    int? DurationMinutes = null,
    TimeOnly? StartTimeLocal = null,
    RecurrenceType? Recurrence = null,
    IReadOnlyList<int>? DaysOfWeek = null,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    int? OccurrencesCount = null,
    int? MaxPlayers = null,
    decimal? PriceAmount = null,
    string? Currency = null,
    string? TimeZoneId = null,
    GameVisibility? Visibility = null,
    int? CancellationDeadlineHours = null);

public sealed record PauseGameTemplateRequest(bool Paused);

/// <summary>Result of an idempotent template generation run.</summary>
public sealed record GenerateTemplateResult(Guid TemplateId, int Created, int Skipped, IReadOnlyList<Guid> GameIds);
