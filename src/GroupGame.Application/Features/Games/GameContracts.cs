using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Games;

/// <summary>Compact organizer card embedded into every game DTO (rating is computed from visible ratings).</summary>
public sealed record GameOrganizerDto(Guid Id, string DisplayName, string? PhotoUrl, double? Rating, int RatingCount);

/// <summary>The current user's participation state inside a game card.</summary>
public sealed record GameMyParticipationDto(ParticipantStatus Status, int? QueuePosition, DateTimeOffset JoinedAt);

/// <summary>Game card returned by the catalog and by the details endpoint (all calculated fields are server-side).</summary>
public sealed record GamePhotoDto(Guid Id, string Url, bool IsCover);

public sealed record GameTeamMemberDto(Guid UserId, string DisplayName, string? PhotoUrl);

/// <summary>Турнирная команда: капитан, список игроков и лимит размера.</summary>
public sealed record GameTeamDto(
    Guid Id,
    string Name,
    Guid CaptainUserId,
    string CaptainName,
    int MemberCount,
    int MaxMembers,
    bool IsFull,
    IReadOnlyList<GameTeamMemberDto> Members);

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
    int MinParticipants,
    int MaxPlayersPerBooking,
    int OccupiedPlaces,
    int WaitlistCount,
    int FreePlaces,
    decimal PriceAmount,
    string Currency,
    bool IsFree,
    string? Description,
    string? Rules,
    string? CoverImageUrl,
    IReadOnlyList<GamePhotoDto> Photos,
    GameFormat Format,
    int? MaxTeams,
    int? MaxTeamSize,
    bool AllowPlayerTeams,
    IReadOnlyList<GameTeamDto> Teams,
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
    int GuestCount,
    DateTimeOffset JoinedAt,
    bool IsOrganizer,
    double? Rating,
    int RatingCount,
    string? LevelName,
    int? Reliability);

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
    /// <summary>Фильтр по формату события: Game/Training/Leisure/Meetup.</summary>
    public GameFormat? Format { get; set; }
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
            game.MinParticipants,
            game.MaxPlayersPerBooking,
            meta.OccupiedPlaces,
            meta.WaitlistCount,
            free,
            game.PriceAmount,
            game.Currency,
            game.IsFree,
            game.Description,
            game.Rules,
            game.CoverImageUrl,
            game.Photos.OrderBy(photo => photo.SortOrder)
                .Select(photo => new GamePhotoDto(photo.Id, photo.Url, photo.Url == game.CoverImageUrl))
                .ToList(),
            game.Format,
            game.MaxTeams,
            game.MaxTeamSize,
            game.AllowPlayerTeams,
            GameTeams.Parse(game.TeamsJson, game.MaxTeamSize),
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
