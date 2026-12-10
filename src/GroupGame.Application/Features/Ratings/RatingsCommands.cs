using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Games;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Ratings;

public sealed record RatingInputDto(Guid ToUserId, int Score, string? Comment = null);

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

public sealed record ReportGameResult(Guid Id, ComplaintStatus Status, DateTimeOffset CreatedAt);

/// <summary>
/// Оценка участников/организатора завершённой игры. Оценивают только подтверждённые участники,
/// нельзя себя и дважды одну пару; оценки скрыты до открытия настраиваемого окна (анти-реванш).
/// </summary>
public sealed record SubmitGameRatingsCommand(
    Guid GameId,
    IReadOnlyList<RatingInputDto>? Ratings = null) : ICommand<SubmitRatingsResult>;

/// <summary>Жалоба на игру (создаёт Complaint с целью Game).</summary>
public sealed record ReportGameCommand(
    Guid GameId,
    ComplaintCategory Category = ComplaintCategory.Other,
    string? Description = null) : ICommand<ReportGameResult>;

public sealed class SubmitGameRatingsHandler : ICommandHandler<SubmitGameRatingsCommand, SubmitRatingsResult>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly ISystemSettings _settings;

    public SubmitGameRatingsHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        ISystemSettings settings)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _settings = settings;
    }

    public async Task<SubmitRatingsResult> HandleAsync(SubmitGameRatingsCommand command,
        CancellationToken cancellationToken)
    {
        var gameId = command.GameId;
        var userId = _currentUser.RequireUserId();
        var author = await _db.Users.AsNoTracking()
                         .FirstOrDefaultAsync(entity => entity.Id == userId, cancellationToken)
                     ?? throw AppExceptions.Unauthorized();
        if (!author.IsEmailConfirmed)
        {
            throw AppExceptions.Forbidden(
                "Подтвердите email, чтобы оценивать организатора и участников игры.",
                ErrorCodes.EmailNotConfirmed);
        }

        var game = await _db.Games.AsNoTracking()
                       .FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        if (game.Status != GameStatus.Completed)
        {
            throw AppExceptions.Unprocessable("Оценивать игру можно только после её завершения.",
                ErrorCodes.Validation);
        }

        if (command.Ratings is null || command.Ratings.Count == 0)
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

        var duplicates = command.Ratings.GroupBy(rating => rating.ToUserId)
            .FirstOrDefault(group => group.Count() > 1);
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
        foreach (var input in command.Ratings)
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
}

public sealed class ReportGameHandler : ICommandHandler<ReportGameCommand, ReportGameResult>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public ReportGameHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ReportGameResult> HandleAsync(ReportGameCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var gameExists = await _db.Games.AsNoTracking()
            .AnyAsync(entity => entity.Id == command.GameId, cancellationToken);
        if (!gameExists) throw AppExceptions.NotFound("Игра не найдена.");

        if (string.IsNullOrWhiteSpace(command.Description))
        {
            throw AppExceptions.Validation("Опишите проблему.");
        }

        if (command.Description.Length > 4000)
        {
            throw AppExceptions.Validation("Описание жалобы не должно превышать 4000 символов.");
        }

        var complaint = new Complaint
        {
            ReporterUserId = userId,
            TargetType = ComplaintTargetType.Game,
            TargetGameId = command.GameId,
            Category = command.Category,
            Description = command.Description.Trim(),
            Status = ComplaintStatus.New,
            CreatedAt = _clock.UtcNow,
            UpdatedAt = _clock.UtcNow
        };

        _db.Complaints.Add(complaint);
        await _db.SaveChangesAsync(cancellationToken);

        return new ReportGameResult(complaint.Id, complaint.Status, complaint.CreatedAt);
    }
}
