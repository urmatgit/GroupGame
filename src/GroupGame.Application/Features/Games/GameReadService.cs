using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Games;

/// <summary>
/// Read side of the games feature: catalog (all filters/sorting executed by PostgreSQL), details card,
/// participants and history. Calculated fields (occupied/waitlist/free/status/myParticipation) are
/// always computed on the server, never accepted from a client.
/// </summary>
public sealed class GameReadService
{
    private const double DegreesPerRadian = Math.PI / 180.0;
    private const double KilometersPerLatitudeDegree = 111.32;

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public GameReadService(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<PagedResult<GameDto>> GetCatalogAsync(GameCatalogQuery query, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var paging = query.ToPaging();

        var source = _db.Games.AsNoTracking()
            .Include(game => game.Sport)
            .Include(game => game.Venue)
            .Include(game => game.City)
            .Include(game => game.Level)
            .Include(game => game.Organizer)
            .AsQueryable();

        // The public catalog never exposes drafts or non-public games; cancelled games are hidden
        // unless the client explicitly asks for that status.
        source = source.Where(game => game.Visibility == GameVisibility.Public);
        if (query.Status is { } status)
        {
            source = source.Where(game => game.Status == status);
        }
        else
        {
            source = source.Where(game =>
                game.Status != GameStatus.Draft &&
                game.Status != GameStatus.Cancelled &&
                game.EndDateTimeUtc > now);
        }

        if (query.CityId is { } cityId) source = source.Where(game => game.CityId == cityId);
        if (query.SportId is { } sportId) source = source.Where(game => game.SportId == sportId);
        if (query.LevelId is { } levelId) source = source.Where(game => game.LevelId == levelId);
        if (query.VenueId is { } venueId) source = source.Where(game => game.VenueId == venueId);
        if (query.DateFrom is { } dateFrom) source = source.Where(game => game.StartDateTimeUtc >= dateFrom);
        if (query.DateTo is { } dateTo) source = source.Where(game => game.StartDateTimeUtc <= dateTo);
        if (query.MaxPrice is { } maxPrice) source = source.Where(game => game.PriceAmount <= maxPrice);
        if (query.FreeOnly == true) source = source.Where(game => game.PriceAmount <= 0);
        if (query.MinFreePlaces is { } minFreePlaces)
        {
            source = source.Where(game =>
                game.MaxPlayers - game.Participants.Count(p => p.Status == ParticipantStatus.Main) >= minFreePlaces);
        }

        // Local time-of-day window (hours/minutes of the game's local start, stored UTC).
        if (query.TimeFrom is { } timeFrom)
        {
            var fromMinutes = timeFrom.Hour * 60 + timeFrom.Minute;
            source = source.Where(game => game.StartDateTimeUtc.Hour * 60 + game.StartDateTimeUtc.Minute >= fromMinutes);
        }

        if (query.TimeTo is { } timeTo)
        {
            var toMinutes = timeTo.Hour * 60 + timeTo.Minute;
            source = source.Where(game => game.StartDateTimeUtc.Hour * 60 + game.StartDateTimeUtc.Minute <= toMinutes);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            source = source.Where(game =>
                EF.Functions.ILike(game.Name, pattern) ||
                (game.Description != null && EF.Functions.ILike(game.Description, pattern)) ||
                (game.Venue != null && EF.Functions.ILike(game.Venue.Name, pattern)) ||
                (game.City != null && EF.Functions.ILike(game.City.Name, pattern)));
        }

        var hasCoordinates = query.Lat is { } lat && query.Lng is { } lng;
        if (hasCoordinates && query.RadiusKm is { } radiusKm)
        {
            var centerLat = query.Lat!.Value;
            var centerLng = query.Lng!.Value;
            var cosLat = Math.Cos(centerLat * DegreesPerRadian);
            var radiusDegrees = radiusKm / KilometersPerLatitudeDegree;
            var radiusSquared = radiusDegrees * radiusDegrees;

            source = source.Where(game =>
                game.Venue != null &&
                game.Venue.Latitude != null &&
                game.Venue.Longitude != null &&
                (game.Venue.Latitude.Value - centerLat) * (game.Venue.Latitude.Value - centerLat) +
                ((game.Venue.Longitude.Value - centerLng) * cosLat) * ((game.Venue.Longitude.Value - centerLng) * cosLat)
                <= radiusSquared);
        }

        var totalCount = await source.CountAsync(cancellationToken);

        var ordered = query.SortField switch
        {
            GameSortField.CreatedAt => source.OrderByDescending(game => game.CreatedAt)
                .ThenBy(game => game.StartDateTimeUtc),
            GameSortField.Popularity => source
                .OrderByDescending(game => game.Participants.Count(p => p.Status == ParticipantStatus.Main))
                .ThenBy(game => game.StartDateTimeUtc),
            GameSortField.Distance when hasCoordinates => ApplyDistanceOrder(source, query.Lat!.Value, query.Lng!.Value),
            _ => source.OrderBy(game => game.StartDateTimeUtc)
        };

        var games = await ordered
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        var items = await MapManyAsync(games, cancellationToken);
        return PagedResult<GameDto>.Create(items, totalCount, paging);
    }

    public async Task<GameDto> GetByIdAsync(Guid gameId, CancellationToken cancellationToken)
    {
        var game = await _db.Games.AsNoTracking()
            .Include(entity => entity.Sport)
            .Include(entity => entity.Venue)
            .Include(entity => entity.City)
            .Include(entity => entity.Level)
            .Include(entity => entity.Organizer)
            .FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
            ?? throw AppExceptions.NotFound("Игра не найдена.");

        var userId = _currentUser.UserId;
        var isParticipant = userId is { } id && await IsActiveParticipantAsync(gameId, id, cancellationToken);
        EnsureVisible(game, isParticipant);

        var mapped = await MapManyAsync(new[] { game }, cancellationToken);
        return mapped[0];
    }

    public async Task<GameParticipantsDto> GetParticipantsAsync(Guid gameId, CancellationToken cancellationToken)
    {
        var game = await _db.Games.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
            ?? throw AppExceptions.NotFound("Игра не найдена.");

        var userId = _currentUser.UserId;
        var isParticipant = userId is { } id && await IsActiveParticipantAsync(gameId, id, cancellationToken);
        EnsureVisible(game, isParticipant);

        var participants = await _db.GameParticipants.AsNoTracking()
            .Include(participant => participant.User)
            .Where(participant => participant.GameId == gameId &&
                                  (participant.Status == ParticipantStatus.Main ||
                                   participant.Status == ParticipantStatus.Waitlist))
            .ToListAsync(cancellationToken);

        var userIds = participants.Select(participant => participant.UserId).Distinct().ToList();
        var ratings = await LoadVisibleRatingsAsync(userIds, cancellationToken);

        GameParticipantDto Map(GameParticipant participant)
        {
            ratings.TryGetValue(participant.UserId, out var rating);
            return new GameParticipantDto(
                participant.UserId,
                participant.User?.DisplayName ?? string.Empty,
                participant.User?.PhotoUrl,
                participant.Status,
                participant.QueuePosition,
                participant.JoinedAt,
                participant.UserId == game.OrganizerId,
                rating.Average,
                rating.Count);
        }

        var main = participants
            .Where(participant => participant.Status == ParticipantStatus.Main)
            .OrderBy(participant => participant.JoinedAt)
            .Select(Map)
            .ToList();

        var waitlist = participants
            .Where(participant => participant.Status == ParticipantStatus.Waitlist)
            .OrderBy(participant => participant.QueuePosition ?? int.MaxValue)
            .ThenBy(participant => participant.JoinedAt)
            .Select(Map)
            .ToList();

        return new GameParticipantsDto(gameId, main, waitlist);
    }

    public async Task<IReadOnlyList<GameHistoryItemDto>> GetHistoryAsync(Guid gameId, CancellationToken cancellationToken)
    {
        var game = await _db.Games.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
            ?? throw AppExceptions.NotFound("Игра не найдена.");

        EnsureOrganizerOrAdmin(game);

        return await _db.GameHistory.AsNoTracking()
            .Where(history => history.GameId == gameId)
            .OrderByDescending(history => history.CreatedAt)
            .Select(history => new GameHistoryItemDto(
                history.Id,
                history.ChangeType,
                history.Description,
                history.ChangedByUserId,
                history.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<Game> RequireGameAsync(Guid gameId, CancellationToken cancellationToken, bool track = false)
    {
        var query = track ? _db.Games.AsQueryable() : _db.Games.AsNoTracking();
        return await query.FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
               ?? throw AppExceptions.NotFound("Игра не найдена.");
    }

    /// <summary>Throws 404 for games the current user must not see (private/draft).</summary>
    public void EnsureVisible(Game game, bool isParticipant)
    {
        var userId = _currentUser.UserId;
        var isOrganizer = userId is not null && game.OrganizerId == userId;
        var isStaff = _currentUser.IsInRole(SystemRoles.Administrator) ||
                      _currentUser.IsInRole(SystemRoles.Moderator);

        if (isOrganizer || isStaff) return;
        if (game.Visibility == GameVisibility.Private && !isParticipant)
        {
            throw AppExceptions.NotFound("Игра не найдена.");
        }

        if (game.Status == GameStatus.Draft)
        {
            throw AppExceptions.NotFound("Игра не найдена.");
        }
    }

    public void EnsureOrganizerOrAdmin(Game game)
    {
        var userId = _currentUser.UserId;
        var isOrganizer = userId is not null && game.OrganizerId == userId;
        var isStaff = _currentUser.IsInRole(SystemRoles.Administrator) ||
                      _currentUser.IsInRole(SystemRoles.Moderator);
        if (!isOrganizer && !isStaff)
        {
            throw AppExceptions.Forbidden("Действие доступно только организатору игры.");
        }
    }

    public async Task<bool> IsActiveParticipantAsync(Guid gameId, Guid userId, CancellationToken cancellationToken) =>
        await _db.GameParticipants.AsNoTracking().AnyAsync(participant =>
            participant.GameId == gameId &&
            participant.UserId == userId &&
            (participant.Status == ParticipantStatus.Main || participant.Status == ParticipantStatus.Waitlist),
            cancellationToken);

    public async Task<(int Occupied, int Waitlist)> LoadCountsAsync(Guid gameId, CancellationToken cancellationToken)
    {
        var counts = await _db.GameParticipants.AsNoTracking()
            .Where(participant => participant.GameId == gameId &&
                                  (participant.Status == ParticipantStatus.Main ||
                                   participant.Status == ParticipantStatus.Waitlist))
            .GroupBy(participant => participant.GameId)
            .Select(group => new
            {
                Main = group.Count(p => p.Status == ParticipantStatus.Main),
                Waitlist = group.Count(p => p.Status == ParticipantStatus.Waitlist)
            })
            .FirstOrDefaultAsync(cancellationToken);

        return (counts?.Main ?? 0, counts?.Waitlist ?? 0);
    }

    /// <summary>Maps an already materialised set of games (used by template instance listings).</summary>
    public Task<IReadOnlyList<GameDto>> MapAsync(IReadOnlyList<Game> games, CancellationToken cancellationToken) =>
        MapManyAsync(games, cancellationToken);

    private async Task<IReadOnlyList<GameDto>> MapManyAsync(IReadOnlyList<Game> games,
        CancellationToken cancellationToken)
    {
        if (games.Count == 0) return Array.Empty<GameDto>();

        var now = _clock.UtcNow;
        var ids = games.Select(game => game.Id).ToList();

        var counts = await _db.GameParticipants.AsNoTracking()
            .Where(participant => ids.Contains(participant.GameId) &&
                                  (participant.Status == ParticipantStatus.Main ||
                                   participant.Status == ParticipantStatus.Waitlist))
            .GroupBy(participant => participant.GameId)
            .Select(group => new
            {
                GameId = group.Key,
                Main = group.Count(p => p.Status == ParticipantStatus.Main),
                Waitlist = group.Count(p => p.Status == ParticipantStatus.Waitlist)
            })
            .ToListAsync(cancellationToken);

        var countMap = counts.ToDictionary(item => item.GameId);

        var participationMap = new Dictionary<Guid, GameMyParticipationDto>();
        if (_currentUser.UserId is { } userId)
        {
            var participations = await _db.GameParticipants.AsNoTracking()
                .Where(participant => ids.Contains(participant.GameId) &&
                                      participant.UserId == userId &&
                                      (participant.Status == ParticipantStatus.Main ||
                                       participant.Status == ParticipantStatus.Waitlist))
                .Select(participant => new
                {
                    participant.GameId,
                    participant.Status,
                    participant.QueuePosition,
                    participant.JoinedAt
                })
                .ToListAsync(cancellationToken);

            participationMap = participations.ToDictionary(
                item => item.GameId,
                item => new GameMyParticipationDto(item.Status, item.QueuePosition, item.JoinedAt));
        }

        var organizerIds = games.Select(game => game.OrganizerId).Distinct().ToList();
        var ratings = await LoadVisibleRatingsAsync(organizerIds, cancellationToken);

        var result = new List<GameDto>(games.Count);
        foreach (var game in games)
        {
            countMap.TryGetValue(game.Id, out var count);
            participationMap.TryGetValue(game.Id, out var participation);
            ratings.TryGetValue(game.OrganizerId, out var organizerRating);

            var meta = new GameCardMetadata(
                count?.Main ?? 0,
                count?.Waitlist ?? 0,
                organizerRating.Average,
                organizerRating.Count,
                participation);

            result.Add(GameMapper.ToDto(game, meta, now));
        }

        return result;
    }

    private async Task<Dictionary<Guid, (double? Average, int Count)>> LoadVisibleRatingsAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0) return new Dictionary<Guid, (double?, int)>();

        var ids = userIds.ToList();
        var rows = await _db.Ratings.AsNoTracking()
            .Where(rating => ids.Contains(rating.ToUserId) && rating.IsVisible)
            .GroupBy(rating => rating.ToUserId)
            .Select(group => new
            {
                UserId = group.Key,
                Average = group.Average(rating => (double)rating.Score),
                Count = group.Count()
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(row => row.UserId, row => ((double?)row.Average, row.Count));
    }

    private static IOrderedQueryable<Game> ApplyDistanceOrder(IQueryable<Game> source, double centerLat, double centerLng)
    {
        var cosLat = Math.Cos(centerLat * DegreesPerRadian);
        return source
            .Where(game => game.Venue != null && game.Venue.Latitude != null && game.Venue.Longitude != null)
            .OrderBy(game =>
                (game.Venue!.Latitude!.Value - centerLat) * (game.Venue!.Latitude!.Value - centerLat) +
                ((game.Venue!.Longitude!.Value - centerLng) * cosLat) *
                ((game.Venue!.Longitude!.Value - centerLng) * cosLat))
            .ThenBy(game => game.StartDateTimeUtc);
    }
}
