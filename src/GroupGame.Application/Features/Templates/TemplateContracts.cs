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

/// <summary>Result of an idempotent template generation run.</summary>
public sealed record GenerateTemplateResult(Guid TemplateId, int Created, int Skipped, IReadOnlyList<Guid> GameIds);
