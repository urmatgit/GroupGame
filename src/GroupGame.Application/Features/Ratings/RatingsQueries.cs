using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Ratings;

/// <summary>Оценки игры; раскрываются после открытия окна рейтингов (или для staff).</summary>
public sealed record GetGameRatingsQuery(Guid GameId) : IQuery<IReadOnlyList<RatingDto>>;

public sealed class GetGameRatingsQueryHandler
    : IQueryHandler<GetGameRatingsQuery, IReadOnlyList<RatingDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly ISystemSettings _settings;

    public GetGameRatingsQueryHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        ISystemSettings settings)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _settings = settings;
    }

    public async Task<IReadOnlyList<RatingDto>> HandleAsync(GetGameRatingsQuery query,
        CancellationToken cancellationToken)
    {
        var game = await _db.Games.AsNoTracking()
                       .FirstOrDefaultAsync(entity => entity.Id == query.GameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        if (game.Status != GameStatus.Completed)
        {
            throw AppExceptions.Unprocessable("Оценки доступны только для завершённой игры.",
                ErrorCodes.Validation);
        }

        var windowHours = await _settings.GetIntAsync(SystemSettingKeys.RatingWindowHours, 48, cancellationToken);
        var now = _clock.UtcNow;
        var isStaff = _currentUser.IsInRole(SystemRoles.Administrator) ||
                      _currentUser.IsInRole(SystemRoles.Moderator);

        if (!game.RatingsAreOpen(now, windowHours) && !isStaff)
        {
            var openedAt = game.RatingsOpenAt ?? (game.CompletedAt ?? now).AddHours(windowHours);
            throw AppExceptions.Forbidden(
                $"Оценки и отзывы будут раскрыты {openedAt:u} (окно {windowHours} ч). Отзыв не заменяет жалобу.");
        }

        var ratings = await _db.Ratings.AsNoTracking()
            .Include(rating => rating.FromUser)
            .Include(rating => rating.ToUser)
            .Include(rating => rating.Review)
            .Where(rating => rating.GameId == query.GameId &&
                             (rating.Review == null || !rating.Review.IsHidden))
            .OrderByDescending(rating => rating.CreatedAt)
            .ToListAsync(cancellationToken);

        return ratings.Select(rating => new RatingDto(
            rating.Id,
            rating.GameId,
            rating.FromUserId,
            rating.FromUser?.DisplayName ?? string.Empty,
            rating.ToUserId,
            rating.ToUser?.DisplayName ?? string.Empty,
            rating.Score,
            rating.Review?.Text,
            rating.CreatedAt)).ToList();
    }
}
