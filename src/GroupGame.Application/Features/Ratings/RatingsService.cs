using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Games;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Ratings;

public sealed record RatingInputDto(Guid ToUserId, int Score, string? Comment = null);

public sealed record SubmitRatingsRequest(IReadOnlyList<RatingInputDto> Ratings);

public sealed record RatingDto(
    Guid Id,
    Guid GameId,
    Guid FromUserId,
    string FromDisplayName,
    Guid ToUserId,
    string ToDisplayName,
    int Score,
    string? Comment,
    DateTimeOffset CreatedAt);

public sealed record SubmitRatingsResult(Guid GameId, int Created, DateTimeOffset VisibleAt);

public sealed record ReportGameRequest(ComplaintCategory Category, string Description);

public sealed record ReportGameResult(Guid Id, ComplaintStatus Status, DateTimeOffset CreatedAt);

/// <summary>
/// Peer ratings after a completed game. Only real participants can rate, never themselves and never
/// twice per pair; scores stay hidden until the configurable rating window opens (anti-retaliation).
/// </summary>
public sealed class RatingsService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly ISystemSettings _settings;

    public RatingsService(IAppDbContext db, ICurrentUser currentUser, IClock clock, ISystemSettings settings)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _settings = settings;
    }

    public async Task<SubmitRatingsResult> SubmitAsync(Guid gameId, SubmitRatingsRequest request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var game = await _db.Games.AsNoTracking()
                       .FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        if (game.Status != GameStatus.Completed)
        {
            throw AppExceptions.Unprocessable("Оценивать игру можно только после её завершения.",
                ErrorCodes.Validation);
        }

        if (request.Ratings is null || request.Ratings.Count == 0)
        {
            throw AppExceptions.Validation("Передайте хотя бы одну оценку.");
        }

        var attendance = await _db.GameAttendances.AsNoTracking()
            .Where(item => item.GameId == gameId && item.Status == AttendanceStatus.Attended)
            .Select(item => item.UserId)
            .ToListAsync(cancellationToken);
        var attended = attendance.ToHashSet();

        if (userId != game.OrganizerId && !attended.Contains(userId))
        {
            throw AppExceptions.Forbidden("Оценивать игру могут только подтверждённые участники.");
        }

        var duplicates = request.Ratings.GroupBy(rating => rating.ToUserId).FirstOrDefault(group => group.Count() > 1);
        if (duplicates is not null)
        {
            throw AppExceptions.Validation("Нельзя оценить одного участника дважды в одной игре.");
        }

        var existingTargets = await _db.Ratings.AsNoTracking()
            .Where(rating => rating.GameId == gameId && rating.FromUserId == userId)
            .Select(rating => rating.ToUserId)
            .ToListAsync(cancellationToken);
        var alreadyRated = existingTargets.ToHashSet();

        var now = _clock.UtcNow;
        var windowHours = await _settings.GetIntAsync(SystemSettingKeys.RatingWindowHours, 48, cancellationToken);
        var visibleAt = game.RatingsOpenAt ?? (game.CompletedAt ?? now).AddHours(windowHours);

        var created = 0;
        foreach (var input in request.Ratings)
        {
            if (input.ToUserId == userId)
            {
                throw AppExceptions.Validation("Нельзя оценить себя.");
            }

            if (input.Score is < 1 or > 5)
            {
                throw AppExceptions.Validation("Оценка должна быть целым числом от 1 до 5.");
            }

            if (input.ToUserId != game.OrganizerId && !attended.Contains(input.ToUserId))
            {
                throw AppExceptions.Validation("Оценить можно только подтверждённого участника игры.");
            }

            if (alreadyRated.Contains(input.ToUserId))
            {
                throw AppExceptions.Conflict("Вы уже оценили этого участника в этой игре.", ErrorCodes.Conflict);
            }

            var rating = new Rating
            {
                GameId = gameId,
                FromUserId = userId,
                ToUserId = input.ToUserId,
                Score = input.Score,
                // A score submitted after the reveal window is visible immediately; otherwise it stays
                // hidden until the ratings-window job opens it.
                IsVisible = now >= visibleAt,
                VisibleAt = visibleAt,
                CreatedAt = now
            };

            if (!string.IsNullOrWhiteSpace(input.Comment))
            {
                rating.Review = new Review
                {
                    Text = input.Comment.Trim(),
                    IsHidden = false,
                    CreatedAt = now
                };
            }

            _db.Ratings.Add(rating);
            alreadyRated.Add(input.ToUserId);
            created++;
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw AppExceptions.Conflict("Оценки уже отправлены.", ErrorCodes.Conflict);
        }

        return new SubmitRatingsResult(gameId, created, visibleAt);
    }

    public async Task<IReadOnlyList<RatingDto>> GetGameRatingsAsync(Guid gameId, CancellationToken cancellationToken)
    {
        var game = await _db.Games.AsNoTracking()
                       .FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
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
            .Where(rating => rating.GameId == gameId &&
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

    /// <summary>POST /api/games/{id}/reports — a complaint about the game itself.</summary>
    public async Task<ReportGameResult> ReportGameAsync(Guid gameId, ReportGameRequest request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var gameExists = await _db.Games.AsNoTracking().AnyAsync(entity => entity.Id == gameId, cancellationToken);
        if (!gameExists) throw AppExceptions.NotFound("Игра не найдена.");

        if (string.IsNullOrWhiteSpace(request.Description))
        {
            throw AppExceptions.Validation("Опишите проблему.");
        }

        if (request.Description.Length > 4000)
        {
            throw AppExceptions.Validation("Описание жалобы не должно превышать 4000 символов.");
        }

        var complaint = new Complaint
        {
            ReporterUserId = userId,
            TargetType = ComplaintTargetType.Game,
            TargetGameId = gameId,
            Category = request.Category,
            Description = request.Description.Trim(),
            Status = ComplaintStatus.New,
            CreatedAt = _clock.UtcNow,
            UpdatedAt = _clock.UtcNow
        };

        _db.Complaints.Add(complaint);
        await _db.SaveChangesAsync(cancellationToken);

        return new ReportGameResult(complaint.Id, complaint.Status, complaint.CreatedAt);
    }
}
