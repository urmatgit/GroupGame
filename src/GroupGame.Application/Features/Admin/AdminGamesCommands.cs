using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>Отмена игры модератором: статус, история, уведомления и AuditLog в одной транзакции.</summary>
public sealed record CancelAdminGameCommand(Guid GameId, string? Reason) : ICommand<AdminGameDetailDto>;

public sealed class CancelAdminGameCommandHandler
    : ICommandHandler<CancelAdminGameCommand, AdminGameDetailDto>
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly INotificationService _notifications;
    private readonly IUnitOfWork _unitOfWork;

    public CancelAdminGameCommandHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IAuditLogger audit, INotificationService notifications, IUnitOfWork unitOfWork)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _audit = audit;
        _notifications = notifications;
        _unitOfWork = unitOfWork;
    }

    public async Task<AdminGameDetailDto> HandleAsync(CancelAdminGameCommand command,
        CancellationToken cancellationToken)
    {
        var reason = (command.Reason ?? string.Empty).Trim();
        if (reason.Length < 3)
        {
            throw AppExceptions.Validation("Укажите причину отмены (минимум 3 символа).");
        }

        if (reason.Length > 500) reason = reason[..500];

        var actorId = _currentUser.RequireUserId();
        var now = _clock.UtcNow;

        var game = await _db.Games
                       .FirstOrDefaultAsync(item => item.Id == command.GameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        if (game.Status == GameStatus.Cancelled)
        {
            throw AppExceptions.Conflict("Игра уже отменена.");
        }

        if (game.Status == GameStatus.Completed)
        {
            throw AppExceptions.Conflict("Нельзя отменить завершённую игру.");
        }

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            game.Status = GameStatus.Cancelled;
            game.CancelledAt = now;
            game.CancelReason = reason;
            game.CancelledByUserId = actorId;
            game.UpdatedAt = now;

            _db.GameHistory.Add(new GameHistory
            {
                GameId = game.Id,
                ChangeType = GameChangeType.Cancelled,
                Description = $"Игра отменена модератором: {reason}",
                ChangedByUserId = actorId,
                CreatedAt = now
            });

            var recipients = await _db.GameParticipants.AsNoTracking()
                .Where(participant => participant.GameId == game.Id
                                      && (participant.Status == ParticipantStatus.Main
                                          || participant.Status == ParticipantStatus.Waitlist))
                .Select(participant => participant.UserId)
                .Distinct()
                .ToListAsync(cancellationToken);
            if (!recipients.Contains(game.OrganizerId)) recipients.Add(game.OrganizerId);

            await _notifications.NotifyManyAsync(recipients, NotificationType.GameCancelled,
                "Игра отменена", $"Игра «{game.Name}» отменена модератором. {reason}",
                new { gameId = game.Id }, cancellationToken);

            await _audit.LogAsync("game.cancel", "Game", game.Id,
                JsonSerializer.Serialize(new { reason, participants = recipients.Count }, AuditJson),
                cancellationToken);

            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        return await AdminGameReads.GetGameAsync(_db, command.GameId, cancellationToken);
    }
}
