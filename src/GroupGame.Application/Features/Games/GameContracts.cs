using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Games;

/// <summary>Compact organizer card embedded into every game DTO (rating is computed from visible ratings).</summary>
public sealed record GameOrganizerDto(Guid Id, string DisplayName, string? PhotoUrl, double? Rating, int RatingCount);

/// <summary>The current user's participation state inside a game card.</summary>
public sealed record GameMyParticipationDto(ParticipantStatus Status, int? QueuePosition, DateTimeOffset JoinedAt);

/// <summary>Game card returned by the catalog and by the details endpoint (all calculated fields are server-side).</summary>
public sealed record GameDto(
    Guid Id,
    string Name,
    Guid SportId,
    string SportName,
    Guid? LevelId,
    string? LevelName,
    Guid? VenueId,
    string? VenueName,
    string? Address,
    Guid? CityId,
    string? CityName,
    double? Latitude,
    double? Longitude,
    DateTimeOffset StartDateTimeUtc,
    DateTimeOffset EndDateTimeUtc,
    string TimeZoneId,
    string StartLocal,
    int DurationMinutes,
    int MaxPlayers,
    int OccupiedPlaces,
    int WaitlistCount,
    int FreePlaces,
    decimal PriceAmount,
    string Currency,
    bool IsFree,
    string? Description,
    string? Rules,
    GameVisibility Visibility,
    GameStatus Status,
    int CancellationDeadlineHours,
    DateTimeOffset CancellationDeadline,
    GameOrganizerDto Organizer,
    GameMyParticipationDto? MyParticipation,
    bool CanJoin,
    bool CanLeave,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record GameParticipantDto(
    Guid UserId,
    string DisplayName,
    string? PhotoUrl,
    ParticipantStatus Status,
    int? QueuePosition,
    DateTimeOffset JoinedAt,
    bool IsOrganizer,
    double? Rating,
    int RatingCount);

public sealed record GameParticipantsDto(
    Guid GameId,
    IReadOnlyList<GameParticipantDto> Main,
    IReadOnlyList<GameParticipantDto> Waitlist);

public sealed record GameHistoryItemDto(
    Guid Id,
    GameChangeType ChangeType,
    string Description,
    Guid? ChangedByUserId,
    DateTimeOffset CreatedAt);

/// <summary>State of the current user's participation after join/leave/promotion.</summary>
public sealed record ParticipationDto(
    Guid GameId,
    Guid UserId,
    ParticipantStatus Status,
    int? QueuePosition,
    DateTimeOffset JoinedAt,
    int OccupiedPlaces,
    int WaitlistCount,
    int FreePlaces,
    GameStatus GameStatus,
    bool PromotedFromWaitlist = false);

/// <summary>Query string of the games catalog; every filter is translated to SQL.</summary>
public sealed class GameCatalogQuery
{
    public int? Page { get; set; }
    public int? PageSize { get; set; }
    public Guid? CityId { get; set; }
    public Guid? SportId { get; set; }
    public Guid? LevelId { get; set; }
    public Guid? VenueId { get; set; }
    public DateTimeOffset? DateFrom { get; set; }
    public DateTimeOffset? DateTo { get; set; }
    public TimeOnly? TimeFrom { get; set; }
    public TimeOnly? TimeTo { get; set; }
    public int? MinFreePlaces { get; set; }
    public decimal? MaxPrice { get; set; }
    public bool? FreeOnly { get; set; }
    public GameStatus? Status { get; set; }
    /// <summary>Raw sort key from the query string ("startAt", "distance", "createdAt", "popularity"), case-insensitive.</summary>
    public string? Sort { get; set; }

    /// <summary>Parsed sort field; unknown values fall back to the default (start time ascending).</summary>
    public GameSortField? SortField =>
        Enum.TryParse<GameSortField>(Sort, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : null;
    public double? Lat { get; set; }
    public double? Lng { get; set; }
    public double? RadiusKm { get; set; }
    public string? Search { get; set; }

    public Common.PageQuery ToPaging() => Common.PageQuery.Of(Page, PageSize);
}

/// <summary>Body of POST /api/games. OrganizerId is never accepted from the client — it comes from the JWT.</summary>
public sealed record CreateGameRequest(
    Guid SportId,
    string Name,
    Guid? LevelId,
    Guid? VenueId,
    string? CustomAddress,
    DateTimeOffset StartDateTimeUtc,
    int DurationMinutes,
    string? TimeZoneId,
    int MaxPlayers,
    decimal PriceAmount,
    string? Currency,
    string? Description,
    string? Rules,
    GameVisibility Visibility = GameVisibility.Public,
    int? CancellationDeadlineHours = null,
    Guid? CityId = null);

/// <summary>Body of PUT /api/games/{id}: only supplied fields are changed.</summary>
public sealed record UpdateGameRequest(
    string? Name = null,
    Guid? LevelId = null,
    Guid? VenueId = null,
    string? CustomAddress = null,
    DateTimeOffset? StartDateTimeUtc = null,
    int? DurationMinutes = null,
    string? TimeZoneId = null,
    int? MaxPlayers = null,
    decimal? PriceAmount = null,
    string? Currency = null,
    string? Description = null,
    string? Rules = null,
    GameVisibility? Visibility = null,
    int? CancellationDeadlineHours = null,
    Guid? CityId = null);

public sealed record CancelGameRequest(string Reason);

/// <summary>Body of POST /api/games/{id}/leave. Force is honoured only for the organizer/administrator.</summary>
public sealed record LeaveGameRequest(string? Reason = null, bool Force = false);

public sealed record RemoveParticipantRequest(string Reason);

/// <summary>Optional body of POST /api/games/{id}/participants/{userId}/promote.</summary>
public sealed record PromoteParticipantRequest(string? Reason = null);

/// <summary>Result of a job/scheduled recalculation, kept for tests and diagnostics.</summary>
public sealed record GameRecalculationResult(int Changed, IReadOnlyList<Guid> GameIds)
{
    public static GameRecalculationResult None { get; } = new(0, Array.Empty<Guid>());
}

/// <summary>Metadata resolved once per game mapping (counts + organizer rating).</summary>
internal sealed record GameCardMetadata(
    int OccupiedPlaces,
    int WaitlistCount,
    double? OrganizerRating,
    int OrganizerRatingCount,
    GameMyParticipationDto? MyParticipation);

internal static class GameMapper
{
    public static GameDto ToDto(Game game, GameCardMetadata meta, DateTimeOffset now)
    {
        var timeZone = ResolveTimeZone(game.TimeZoneId);
        var startLocal = TimeZoneInfo.ConvertTime(game.StartDateTimeUtc, timeZone);
        var free = Math.Max(0, game.MaxPlayers - meta.OccupiedPlaces);

        return new GameDto(
            game.Id,
            game.Name,
            game.SportId,
            game.Sport?.Name ?? string.Empty,
            game.LevelId,
            game.Level?.Name,
            game.VenueId,
            game.Venue?.Name,
            game.Venue?.Address ?? game.CustomAddress,
            game.CityId ?? game.Venue?.CityId,
            game.City?.Name,
            game.Venue?.Latitude,
            game.Venue?.Longitude,
            game.StartDateTimeUtc,
            game.EndDateTimeUtc,
            game.TimeZoneId,
            startLocal.ToString("yyyy-MM-ddTHH:mm:ss"),
            game.DurationMinutes,
            game.MaxPlayers,
            meta.OccupiedPlaces,
            meta.WaitlistCount,
            free,
            game.PriceAmount,
            game.Currency,
            game.IsFree,
            game.Description,
            game.Rules,
            game.Visibility,
            game.Status,
            game.CancellationDeadlineHours,
            game.CancellationDeadline,
            new GameOrganizerDto(
                game.OrganizerId,
                game.Organizer?.DisplayName ?? string.Empty,
                game.Organizer?.PhotoUrl,
                meta.OrganizerRating,
                meta.OrganizerRatingCount),
            meta.MyParticipation,
            game.AcceptsParticipants(now),
            meta.MyParticipation is { Status: ParticipantStatus.Main or ParticipantStatus.Waitlist },
            game.CreatedAt,
            game.UpdatedAt);
    }

    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId)) return TimeZoneInfo.Utc;
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (Exception)
        {
            return TimeZoneInfo.Utc;
        }
    }
}
