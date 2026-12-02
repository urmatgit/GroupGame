using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Games;

/// <summary>
/// Чтения игр: каталог (все фильтры/сортировки выполняет PostgreSQL), карточка, участники и история.
/// Расчётные поля (occupied/waitlist/free/status/myParticipation) всегда считает сервер.
/// </summary>
public sealed record GetGamesQuery(GameCatalogQuery Filter) : IQuery<PagedResult<GameDto>>;

/// <summary>Карточка игры с доступом по видимости (Private/Draft скрыты от посторонних).</summary>
public sealed record GetGameQuery(Guid GameId) : IQuery<GameDto>;

/// <summary>Участники основного списка и резерва игры.</summary>
public sealed record GetGameParticipantsQuery(Guid GameId) : IQuery<GameParticipantsDto>;

/// <summary>История изменений игры (только организатор/админ).</summary>
public sealed record GetGameHistoryQuery(Guid GameId) : IQuery<IReadOnlyList<GameHistoryItemDto>>;

public sealed class GetGamesQueryHandler : IQueryHandler<GetGamesQuery, PagedResult<GameDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public GetGamesQueryHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public Task<PagedResult<GameDto>> HandleAsync(GetGamesQuery query, CancellationToken cancellationToken) =>
        GameViewFactory.QueryCatalogAsync(_db, _currentUser, _clock, query.Filter, cancellationToken);
}

public sealed class GetGameQueryHandler : IQueryHandler<GetGameQuery, GameDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public GetGameQueryHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public Task<GameDto> HandleAsync(GetGameQuery query, CancellationToken cancellationToken) =>
        GameViewFactory.LoadDtoAsync(_db, _currentUser, _clock, query.GameId, cancellationToken);
}

public sealed class GetGameParticipantsQueryHandler
    : IQueryHandler<GetGameParticipantsQuery, GameParticipantsDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetGameParticipantsQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<GameParticipantsDto> HandleAsync(GetGameParticipantsQuery query,
        CancellationToken cancellationToken)
    {
        var game = await GameViewFactory.RequireGameAsync(_db, query.GameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        var userId = _currentUser.UserId;
        var isParticipant = userId is { } id &&
                            await GameViewFactory.IsActiveParticipantAsync(_db, query.GameId, id, cancellationToken);
        GameViewFactory.EnsureVisible(game, _currentUser, isParticipant);

        var participants = await _db.GameParticipants.AsNoTracking()
            .Include(participant => participant.User)
            .Where(participant => participant.GameId == query.GameId &&
                                  (participant.Status == ParticipantStatus.Main ||
                                   participant.Status == ParticipantStatus.Waitlist))
            .ToListAsync(cancellationToken);

        var userIds = participants.Select(participant => participant.UserId).Distinct().ToList();
        var ratings = await GameViewFactory.LoadVisibleRatingsAsync(_db, userIds, cancellationToken);
        var levels = await _db.UserSports.AsNoTracking()
            .Where(link => userIds.Contains(link.UserId) && link.SportId == game.SportId)
            .Select(link => new { link.UserId, LevelName = link.Level != null ? link.Level.Name : null })
            .ToListAsync(cancellationToken);
        var attendance = await _db.GameAttendances.AsNoTracking()
            .Where(mark => userIds.Contains(mark.UserId))
            .GroupBy(mark => mark.UserId)
            .Select(group => new
            {
                UserId = group.Key,
                Attended = group.Count(mark => mark.Status == AttendanceStatus.Attended),
                NoShow = group.Count(mark => mark.Status == AttendanceStatus.NoShow)
            })
            .ToListAsync(cancellationToken);

        GameParticipantDto Map(GameParticipant participant)
        {
            ratings.TryGetValue(participant.UserId, out var rating);
            var level = levels.FirstOrDefault(item => item.UserId == participant.UserId)?.LevelName;
            var stats = attendance.FirstOrDefault(item => item.UserId == participant.UserId);
            int? reliability = stats is { Attended: > 0 } || stats is { NoShow: > 0 }
                ? (int)Math.Round(stats.Attended * 100.0 / (stats.Attended + stats.NoShow))
                : null;
            return new GameParticipantDto(
                participant.UserId,
                participant.User?.DisplayName ?? string.Empty,
                participant.User?.PhotoUrl,
                participant.Status,
                participant.QueuePosition,
                participant.GuestCount,
                participant.JoinedAt,
                participant.UserId == game.OrganizerId,
                rating.Average,
                rating.Count,
                level,
                reliability);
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

        return new GameParticipantsDto(query.GameId, main, waitlist);
    }
}

public sealed class GetGameHistoryQueryHandler : IQueryHandler<GetGameHistoryQuery, IReadOnlyList<GameHistoryItemDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetGameHistoryQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<GameHistoryItemDto>> HandleAsync(GetGameHistoryQuery query,
        CancellationToken cancellationToken)
    {
        var game = await GameViewFactory.RequireGameAsync(_db, query.GameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        GameViewFactory.EnsureOrganizerOrAdmin(game, _currentUser);

        return await _db.GameHistory.AsNoTracking()
            .Where(history => history.GameId == query.GameId)
            .OrderByDescending(history => history.CreatedAt)
            .Select(history => new GameHistoryItemDto(
                history.Id,
                history.ChangeType,
                history.Description,
                history.ChangedByUserId,
                history.CreatedAt))
            .ToListAsync(cancellationToken);
    }
}

/// <summary>
/// Общие чтения/проверки доступа игрового среза, используемые и query-, и command-обработчиками
/// (аналог <c>VenueQueries</c>/<c>VenueAvailabilityGuard</c> у площадок).
/// </summary>
internal static class GameViewFactory
{
    private const double DegreesPerRadian = Math.PI / 180.0;
    private const double KilometersPerLatitudeDegree = 111.32;

    public static async Task<Game?> RequireGameAsync(IAppDbContext db, Guid gameId,
        CancellationToken cancellationToken) =>
        await db.Games.AsNoTracking()
            .Include(game => game.Sport)
            .Include(game => game.Venue)
            .Include(game => game.City)
            .Include(game => game.Level)
            .Include(game => game.Organizer)
            .Include(game => game.Photos)
            .FirstOrDefaultAsync(game => game.Id == gameId, cancellationToken);

    public static async Task<GameDto> LoadDtoAsync(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        Guid gameId, CancellationToken cancellationToken)
    {
        var game = await RequireGameAsync(db, gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        var userId = currentUser.UserId;
        var isParticipant = userId is { } id && await IsActiveParticipantAsync(db, gameId, id, cancellationToken);
        EnsureVisible(game, currentUser, isParticipant);

        var mapped = await MapManyAsync(db, currentUser, clock, new[] { game }, cancellationToken);
        return mapped[0];
    }

    public static Task<IReadOnlyList<GameDto>> MapAsync(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IReadOnlyList<Game> games, CancellationToken cancellationToken) =>
        MapManyAsync(db, currentUser, clock, games, cancellationToken);

    public static void EnsureVisible(Game game, ICurrentUser currentUser, bool isParticipant)
    {
        var userId = currentUser.UserId;
        var isOrganizer = userId is not null && game.OrganizerId == userId;
        var isStaff = currentUser.IsInRole(SystemRoles.Administrator) ||
                      currentUser.IsInRole(SystemRoles.Moderator);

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

    public static void EnsureOrganizerOrAdmin(Game game, ICurrentUser currentUser)
    {
        var userId = currentUser.UserId;
        var isOrganizer = userId is not null && game.OrganizerId == userId;
        var isStaff = currentUser.IsInRole(SystemRoles.Administrator) ||
                      currentUser.IsInRole(SystemRoles.Moderator);
        if (!isOrganizer && !isStaff)
        {
            throw AppExceptions.Forbidden("Действие доступно только организатору игры.");
        }
    }

    public static async Task<bool> IsActiveParticipantAsync(IAppDbContext db, Guid gameId, Guid userId,
        CancellationToken cancellationToken) =>
        await db.GameParticipants.AsNoTracking().AnyAsync(participant =>
            participant.GameId == gameId &&
            participant.UserId == userId &&
            (participant.Status == ParticipantStatus.Main || participant.Status == ParticipantStatus.Waitlist),
            cancellationToken);

    public static async Task<(int Occupied, int Waitlist)> LoadCountsAsync(IAppDbContext db, Guid gameId,
        CancellationToken cancellationToken)
    {
        var counts = await db.GameParticipants.AsNoTracking()
            .Where(participant => participant.GameId == gameId &&
                                  (participant.Status == ParticipantStatus.Main ||
                                   participant.Status == ParticipantStatus.Waitlist))
            .GroupBy(participant => participant.GameId)
            .Select(group => new
            {
                Main = group.Where(p => p.Status == ParticipantStatus.Main).Sum(p => 1 + p.GuestCount),
                Waitlist = group.Count(p => p.Status == ParticipantStatus.Waitlist)
            })
            .FirstOrDefaultAsync(cancellationToken);

        return (counts?.Main ?? 0, counts?.Waitlist ?? 0);
    }

    /// <summary>Страница каталога: фильтры и сортировка транслируются в SQL, затем страница маппится.</summary>
    public static async Task<PagedResult<GameDto>> QueryCatalogAsync(IAppDbContext db, ICurrentUser currentUser,
        IClock clock, GameCatalogQuery query, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var paging = query.ToPaging();

        var source = db.Games.AsNoTracking()
            .Include(game => game.Sport)
            .Include(game => game.Venue)
            .Include(game => game.City)
            .Include(game => game.Level)
            .Include(game => game.Organizer)
            .Include(game => game.Photos)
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
        if (query.Format is { } format) source = source.Where(game => game.Format == format);
        if (query.LevelId is { } levelId) source = source.Where(game => game.LevelId == levelId);
        if (query.VenueId is { } venueId) source = source.Where(game => game.VenueId == venueId);
        if (query.DateFrom is { } dateFrom) source = source.Where(game => game.StartDateTimeUtc >= dateFrom);
        if (query.DateTo is { } dateTo) source = source.Where(game => game.StartDateTimeUtc <= dateTo);
        if (query.MaxPrice is { } maxPrice) source = source.Where(game => game.PriceAmount <= maxPrice);
        if (query.FreeOnly == true) source = source.Where(game => game.PriceAmount <= 0);
        if (query.MinFreePlaces is { } minFreePlaces)
        {
            source = source.Where(game =>
                game.MaxPlayers - game.Participants.Where(p => p.Status == ParticipantStatus.Main).Sum(p => 1 + p.GuestCount) >= minFreePlaces);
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

        var hasCoordinates = query.Lat is not null && query.Lng is not null;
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
                .OrderByDescending(game => game.Participants.Where(p => p.Status == ParticipantStatus.Main).Sum(p => 1 + p.GuestCount))
                .ThenBy(game => game.StartDateTimeUtc),
            GameSortField.Distance when hasCoordinates => ApplyDistanceOrder(source, query.Lat!.Value, query.Lng!.Value),
            _ => source.OrderBy(game => game.StartDateTimeUtc)
        };

        var games = await ordered
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        var items = await MapManyAsync(db, currentUser, clock, games, cancellationToken);
        return PagedResult<GameDto>.Create(items, totalCount, paging);
    }

    public static async Task<Dictionary<Guid, (double? Average, int Count)>> LoadVisibleRatingsAsync(
        IAppDbContext db, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0) return new Dictionary<Guid, (double?, int)>();

        var ids = userIds.ToList();
        var rows = await db.Ratings.AsNoTracking()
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

    private static async Task<IReadOnlyList<GameDto>> MapManyAsync(IAppDbContext db, ICurrentUser currentUser,
        IClock clock, IReadOnlyList<Game> games, CancellationToken cancellationToken)
    {
        if (games.Count == 0) return Array.Empty<GameDto>();

        var now = clock.UtcNow;
        var ids = games.Select(game => game.Id).ToList();

        var counts = await db.GameParticipants.AsNoTracking()
            .Where(participant => ids.Contains(participant.GameId) &&
                                  (participant.Status == ParticipantStatus.Main ||
                                   participant.Status == ParticipantStatus.Waitlist))
            .GroupBy(participant => participant.GameId)
            .Select(group => new
            {
                GameId = group.Key,
                Main = group.Where(p => p.Status == ParticipantStatus.Main).Sum(p => 1 + p.GuestCount),
                Waitlist = group.Count(p => p.Status == ParticipantStatus.Waitlist)
            })
            .ToListAsync(cancellationToken);

        var countMap = counts.ToDictionary(item => item.GameId);

        var participationMap = new Dictionary<Guid, GameMyParticipationDto>();
        if (currentUser.UserId is { } userId)
        {
            var participations = await db.GameParticipants.AsNoTracking()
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
        var ratings = await LoadVisibleRatingsAsync(db, organizerIds, cancellationToken);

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
