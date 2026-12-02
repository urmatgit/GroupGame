using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Users;

/// <summary>Собственный профиль текущего пользователя.</summary>
public sealed record GetMeQuery : IQuery<MeProfileDto>;

/// <summary>Публичный профиль пользователя (без приватных полей).</summary>
public sealed record GetPublicProfileQuery(Guid UserId) : IQuery<PublicUserProfileDto>;

/// <summary>Пагинированные отзывы/оценки о пользователе.</summary>
public sealed record GetUserRatingsQuery(Guid UserId, PageQuery Paging) : IQuery<PagedResult<UserRatingDto>>;

/// <summary>Мои игры: ?role=organizer|player|all&amp;scope=upcoming|past.</summary>
public sealed record GetMyGamesQuery(string? Role, string? Scope, PageQuery Paging)
    : IQuery<PagedResult<MyGameDto>>;

/// <summary>Сводка посещаемости текущего пользователя.</summary>
public sealed record GetAttendanceSummaryQuery : IQuery<AttendanceSummary>;

public sealed class GetMeQueryHandler : IQueryHandler<GetMeQuery, MeProfileDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetMeQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public Task<MeProfileDto> HandleAsync(GetMeQuery query, CancellationToken cancellationToken) =>
        UserReader.ReadMeAsync(_db, _currentUser.RequireUserId(), cancellationToken);
}

public sealed class GetPublicProfileQueryHandler : IQueryHandler<GetPublicProfileQuery, PublicUserProfileDto>
{
    private readonly IAppDbContext _db;

    public GetPublicProfileQueryHandler(IAppDbContext db) => _db = db;

    public Task<PublicUserProfileDto> HandleAsync(GetPublicProfileQuery query,
        CancellationToken cancellationToken) =>
        UserReader.ReadPublicProfileAsync(_db, query.UserId, cancellationToken);
}

public sealed class GetUserRatingsQueryHandler :
    IQueryHandler<GetUserRatingsQuery, PagedResult<UserRatingDto>>
{
    private readonly IAppDbContext _db;

    public GetUserRatingsQueryHandler(IAppDbContext db) => _db = db;

    public async Task<PagedResult<UserRatingDto>> HandleAsync(GetUserRatingsQuery query,
        CancellationToken cancellationToken)
    {
        var exists = await _db.Users.AsNoTracking()
            .AnyAsync(user => user.Id == query.UserId && user.Status != AccountStatus.Deleted,
                cancellationToken);
        if (!exists) throw AppExceptions.NotFound("Пользователь не найден.");

        var source = _db.Ratings.AsNoTracking()
            .Where(rating => rating.ToUserId == query.UserId && rating.IsVisible);

        var total = await source.CountAsync(cancellationToken);
        if (total == 0) return PagedResult<UserRatingDto>.Empty(query.Paging);

        var items = await source
            .OrderByDescending(rating => rating.CreatedAt)
            .Skip(query.Paging.Skip)
            .Take(query.Paging.PageSize)
            .Select(rating => new UserRatingDto(
                rating.Id,
                rating.GameId,
                rating.Game.Name,
                rating.Score,
                rating.Review != null && !rating.Review.IsHidden ? rating.Review.Text : null,
                rating.CreatedAt,
                new RatingAuthorDto(rating.FromUserId,
                    rating.FromUser.FirstName + " " + rating.FromUser.LastName,
                    rating.FromUser.PhotoUrl)))
            .ToListAsync(cancellationToken);

        return PagedResult<UserRatingDto>.Create(items, total, query.Paging);
    }
}

public sealed class GetMyGamesQueryHandler : IQueryHandler<GetMyGamesQuery, PagedResult<MyGameDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public GetMyGamesQueryHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<PagedResult<MyGameDto>> HandleAsync(GetMyGamesQuery query,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var now = _clock.UtcNow;

        var normalizedRole = (query.Role ?? "all").Trim().ToLowerInvariant();
        if (normalizedRole is not ("all" or "organizer" or "player"))
            throw AppExceptions.Validation("Параметр role должен быть organizer, player или all.");

        var normalizedScope = (query.Scope ?? "upcoming").Trim().ToLowerInvariant();
        if (normalizedScope is not ("upcoming" or "past"))
            throw AppExceptions.Validation("Параметр scope должен быть upcoming или past.");

        var source = _db.Games.AsNoTracking();

        source = normalizedRole switch
        {
            "organizer" => source.Where(game => game.OrganizerId == userId),
            "player" => source.Where(game => game.Participants.Any(participant =>
                participant.UserId == userId
                && (participant.Status == ParticipantStatus.Main
                    || participant.Status == ParticipantStatus.Waitlist))),
            _ => source.Where(game => game.OrganizerId == userId
                                      || game.Participants.Any(participant =>
                                          participant.UserId == userId
                                          && (participant.Status == ParticipantStatus.Main
                                              || participant.Status == ParticipantStatus.Waitlist)))
        };

        source = normalizedScope == "upcoming"
            ? source.Where(game => game.StartDateTimeUtc >= now
                                   && game.Status != GameStatus.Cancelled
                                   && game.Status != GameStatus.Completed)
            : source.Where(game => game.StartDateTimeUtc < now
                                   || game.Status == GameStatus.Cancelled
                                   || game.Status == GameStatus.Completed);

        var total = await source.CountAsync(cancellationToken);
        if (total == 0) return PagedResult<MyGameDto>.Empty(query.Paging);

        var items = await source
            .OrderBy(game => game.StartDateTimeUtc)
            .Skip(query.Paging.Skip)
            .Take(query.Paging.PageSize)
            .Select(game => new MyGameDto(
                game.Id,
                game.Name,
                game.Sport.Name,
                game.City != null ? game.City.Name : null,
                game.Venue != null ? game.Venue.Name : null,
                game.StartDateTimeUtc,
                game.EndDateTimeUtc,
                game.Status,
                game.OrganizerId == userId ? "organizer" : "player",
                game.Participants.Where(participant => participant.UserId == userId)
                    .Select(participant => (ParticipantStatus?)participant.Status)
                    .FirstOrDefault(),
                game.MaxPlayers,
                game.Participants.Where(participant => participant.Status == ParticipantStatus.Main).Sum(participant => 1 + participant.GuestCount),
                game.Participants.Count(participant => participant.Status == ParticipantStatus.Waitlist),
                game.MaxPlayers - game.Participants.Where(participant => participant.Status == ParticipantStatus.Main).Sum(participant => 1 + participant.GuestCount),
                game.PriceAmount,
                game.Currency))
            .ToListAsync(cancellationToken);

        return PagedResult<MyGameDto>.Create(items, total, query.Paging);
    }
}

public sealed class GetAttendanceSummaryQueryHandler : IQueryHandler<GetAttendanceSummaryQuery, AttendanceSummary>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetAttendanceSummaryQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public Task<AttendanceSummary> HandleAsync(GetAttendanceSummaryQuery query,
        CancellationToken cancellationToken) =>
        _db.GetAttendanceSummaryAsync(_currentUser.RequireUserId(), cancellationToken);
}
