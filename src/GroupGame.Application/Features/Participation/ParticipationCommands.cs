using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Games;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Participation;

/// <summary>
/// Самая чувствительная к гонкам часть платформы: запись, отмена и продвижение из резерва.
/// Каждая мутация выполняется в одной транзакции, которая сначала берёт advisory lock по игре,
/// поэтому два одновременных запроса никогда не займут одно и то же последнее место.
/// </summary>
public sealed record JoinGameRequest(int Guests = 0);

public sealed record JoinGameCommand(Guid GameId, int Guests = 0) : ICommand<ParticipationDto>;

/// <summary>Отмена собственного участия; после дедлайна — только организатор/админ с force и причиной.</summary>
public sealed record LeaveGameCommand(Guid GameId, string? Reason = null, bool Force = false)
    : ICommand<ParticipationDto>;

/// <summary>Исключение участника организатором.</summary>
public sealed record RemoveGameParticipantCommand(
    Guid GameId,
    Guid UserId,
    string? Reason = null) : ICommand<ParticipationDto>;

/// <summary>Ручное продвижение участника из резерва организатором.</summary>
public sealed record PromoteGameParticipantCommand(
    Guid GameId,
    Guid UserId,
    string? Reason = null) : ICommand<ParticipationDto>;

public sealed class JoinGameHandler : ICommandHandler<JoinGameCommand, ParticipationDto>
{
    private readonly IAppDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly INotificationService _notifications;

    public JoinGameHandler(IAppDbContext db, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock,
        INotificationService notifications)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _notifications = notifications;
    }

    public async Task<ParticipationDto> HandleAsync(JoinGameCommand command, CancellationToken cancellationToken)
    {
        var gameId = command.GameId;
        var userId = _currentUser.RequireUserId();

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        await _unitOfWork.AcquireGameLockAsync(gameId, cancellationToken);

        var user = await _db.Users.FirstOrDefaultAsync(entity => entity.Id == userId, cancellationToken)
                   ?? throw AppExceptions.Unauthorized();

        if (user.Status != AccountStatus.Active)
        {
            throw AppExceptions.Forbidden(
                "Аккаунт не активен: запись на игры недоступна.", ErrorCodes.AccountNotActive);
        }

        if (user.IsBlacklisted)
        {
            throw AppExceptions.Forbidden(
                "Вы в чёрном списке из-за низкой надёжности и не можете записываться на игры.",
                ErrorCodes.Blacklisted);
        }

        if (!user.IsContactConfirmed)
        {
            throw AppExceptions.Forbidden(
                "Подтвердите email или телефон, чтобы записаться на игру.",
                ErrorCodes.ContactNotConfirmed);
        }

        var now = _clock.UtcNow;
        var game = await _db.Games.FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        if (!game.AcceptsParticipants(now))
        {
            throw AppExceptions.Unprocessable(
                "Запись в эту игру недоступна: игра отменена, завершена или уже началась.",
                ErrorCodes.GameNotJoinable);
        }

        await ParticipationOperations.EnsureNotBlacklistedAsync(_db, game.OrganizerId, userId, cancellationToken);

        var participants = await ParticipationOperations.LoadParticipantsAsync(_db, gameId, cancellationToken);
        var existing = participants.FirstOrDefault(participant => participant.UserId == userId &&
                                                                  participant.Status is ParticipantStatus.Main
                                                                      or ParticipantStatus.Waitlist);
        if (existing is not null)
        {
            throw AppExceptions.Conflict("Вы уже записаны в эту игру.", ErrorCodes.AlreadyJoined);
        }

        if (command.Guests < 0)
            throw AppExceptions.Validation("Количество дополнительных игроков не может быть отрицательным.");
        if (command.Guests + 1 > game.MaxPlayersPerBooking)
            throw AppExceptions.Validation(
                $"Организатор разрешает записать вместе с собой не более {game.MaxPlayersPerBooking} игроков.");

        var occupiedSeats = participants
            .Where(participant => participant.Status == ParticipantStatus.Main)
            .Sum(participant => 1 + participant.GuestCount);
        var seats = 1 + command.Guests;
        ParticipantStatus status;
        GameParticipant? displaced = null;
        if (occupiedSeats + seats <= game.MaxPlayers)
        {
            status = ParticipantStatus.Main;
        }
        else if (command.Guests == 0)
        {
            // Новичок с надёжностью 100 вытесняет в резерв игрока с самой низкой надёжностью.
            displaced = ParticipationRules.SelectDisplacedByReliability(participants, game.OrganizerId,
                user.Reliability);
            status = displaced is null ? ParticipantStatus.Waitlist : ParticipantStatus.Main;
        }
        else
        {
            throw AppExceptions.Conflict(
                $"Недостаточно свободных мест для группы из {seats} игроков.",
                ErrorCodes.SlotUnavailable);
        }

        if (displaced is not null)
        {
            displaced.Status = ParticipantStatus.Waitlist;
            displaced.GuestCount = 0;
            displaced.QueuePosition = null;
        }

        // The unique index (GameId, UserId) means a previous leave leaves a Cancelled/Removed row:
        // re-joining reactivates it instead of inserting a duplicate.
        var participant = participants.FirstOrDefault(item => item.UserId == userId);
        var fromStatus = participant?.Status;
        if (participant is null)
        {
            participant = new GameParticipant { GameId = gameId, UserId = userId, User = user };
            _db.GameParticipants.Add(participant);
            participants.Add(participant);
        }

        participant.Status = status;
        participant.GuestCount = status == ParticipantStatus.Main ? command.Guests : 0;
        participant.QueuePosition = null;
        participant.JoinedAt = now;
        participant.LeftAt = null;
        participant.CancellationReason = null;
        participant.CancelledByUserId = null;
        participant.IsLateCancellation = false;

        if (displaced is not null)
        {
            occupiedSeats = Math.Max(0, occupiedSeats - 1);
        }
        if (status == ParticipantStatus.Main) occupiedSeats += seats;

        // Резерв всегда упорядочен: надёжность по убыванию, затем время записи по возрастанию.
        ParticipationRules.NormalizeQueuePositions(participants);

        var seatsLabel = seats > 1 ? $" ({seats} игрока вместе)" : string.Empty;
        GameWriteSupport.AddHistory(_db, _clock, gameId, GameChangeType.ParticipantReported,
            status == ParticipantStatus.Main
                ? displaced is not null
                    ? $"Участник записан в основной список{seatsLabel} (замена по надёжности)"
                    : $"Участник записан в основной список{seatsLabel}"
                : "Участник записан в резерв",
            userId);

        if (displaced is not null)
        {
            _db.GameParticipantHistory.Add(new GameParticipantHistory
            {
                GameId = gameId,
                UserId = displaced.UserId,
                FromStatus = ParticipantStatus.Main,
                ToStatus = ParticipantStatus.Waitlist,
                QueuePosition = displaced.QueuePosition,
                ChangedByUserId = userId,
                Reason = "Понижен в резерв: место занял игрок с более высокой надёжностью",
                CreatedAt = now
            });
            GameWriteSupport.AddHistory(_db, _clock, gameId, GameChangeType.ParticipantReported,
                "Участник переведён в резерв: место занял игрок с более высокой надёжностью", userId);
        }

        _db.GameParticipantHistory.Add(new GameParticipantHistory
        {
            GameId = gameId,
            UserId = userId,
            FromStatus = fromStatus,
            ToStatus = status,
            QueuePosition = participant.QueuePosition,
            ChangedByUserId = userId,
            Reason = "Запись на игру",
            CreatedAt = now
        });

        game.Status = game.CalculateStatus(occupiedSeats);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A unique (GameId, UserId) violation means a parallel request already joined the same user.
            throw AppExceptions.Conflict("Вы уже записаны в эту игру.", ErrorCodes.AlreadyJoined);
        }

        if (status == ParticipantStatus.Main)
        {
            await _notifications.NotifyAsync(userId, NotificationType.JoinConfirmed, "Вы записаны на игру",
                seats > 1
                    ? $"Вы записались в игру «{game.Name}» вместе с {command.Guests} игроками (всего {seats})."
                    : $"Вы записаны в основной список игры «{game.Name}».", new { gameId }, cancellationToken);

            if (game.Status == GameStatus.Full && displaced is null)
            {
                await _notifications.NotifyAsync(game.OrganizerId, NotificationType.GameFull, "Игра заполнена",
                    $"Свободных мест в игре «{game.Name}» больше нет.", new { gameId }, cancellationToken);
            }
        }
        else
        {
            await _notifications.NotifyAsync(userId, NotificationType.WaitlistJoined, "Вы в резерве",
                $"Свободных мест нет — вы в резерве игры «{game.Name}» (позиция {participant.QueuePosition}).",
                new { gameId }, cancellationToken);
        }

        if (displaced is not null)
        {
            await _notifications.NotifyAsync(displaced.UserId, NotificationType.WaitlistJoined,
                "Вы переведены в резерв",
                $"Место в основном списке игры «{game.Name}» занял игрок с более высокой надёжностью. " +
                $"Вы в резерве (позиция {displaced.QueuePosition}).",
                new { gameId, reason = "reliability_replacement" }, cancellationToken);
        }

        // Организатор должен узнать о каждой новой записи: уведомление открывает карточку этой игры.
        if (game.OrganizerId != userId)
        {
            var newParticipantName = ParticipationOperations.DisplayNameOf(user);
            await _notifications.NotifyAsync(game.OrganizerId, NotificationType.ParticipantJoined,
                "Новая запись на игру",
                status == ParticipantStatus.Main
                    ? displaced is not null
                        ? $"Новая запись: {newParticipantName} — основной список игры «{game.Name}» (заменил(а) {ParticipationOperations.DisplayNameOf(displaced.User)} с более низкой надёжностью)."
                        : $"Новая запись: {newParticipantName} — основной список игры «{game.Name}»."
                    : $"Новая запись: {newParticipantName} — резерв игры «{game.Name}» (позиция {participant.QueuePosition}).",
                new
                {
                    gameId,
                    participantUserId = userId,
                    participantName = newParticipantName,
                    participationStatus = status.ToString()
                }, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return ParticipationOperations.ToDto(game, participant, participants);
    }
}

public sealed class LeaveGameHandler : ICommandHandler<LeaveGameCommand, ParticipationDto>
{
    private readonly IAppDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly INotificationService _notifications;
    private readonly IAuditLogger _auditLogger;

    public LeaveGameHandler(IAppDbContext db, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock,
        INotificationService notifications, IAuditLogger auditLogger)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _notifications = notifications;
        _auditLogger = auditLogger;
    }

    public async Task<ParticipationDto> HandleAsync(LeaveGameCommand command, CancellationToken cancellationToken)
    {
        var gameId = command.GameId;
        var userId = _currentUser.RequireUserId();

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        await _unitOfWork.AcquireGameLockAsync(gameId, cancellationToken);

        var now = _clock.UtcNow;
        var game = await _db.Games.FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        if (game.Status is GameStatus.Cancelled or GameStatus.Completed)
        {
            throw AppExceptions.Unprocessable("Игра отменена или завершена — отмена участия недоступна.",
                ErrorCodes.GameNotJoinable);
        }

        var participants = await ParticipationOperations.LoadParticipantsAsync(_db, gameId, cancellationToken);
        var participant = participants.FirstOrDefault(item => item.UserId == userId &&
                                                              item.Status is ParticipantStatus.Main
                                                                  or ParticipantStatus.Waitlist)
                          ?? throw AppExceptions.NotFound("Вы не участвуете в этой игре.");

        var isOrganizer = game.OrganizerId == userId;
        var isAdmin = _currentUser.IsInRole(SystemRoles.Administrator);
        var selfCancellationAllowed = game.IsSelfCancellationAllowed(now);

        if (!selfCancellationAllowed && !command.Force)
        {
            throw AppExceptions.Unprocessable(
                $"Отмена участия возможна не позднее чем за {game.CancellationDeadlineHours} ч до начала игры.",
                ErrorCodes.CancellationDeadlinePassed);
        }

        if (command.Force)
        {
            if (!isOrganizer && !isAdmin)
            {
                throw AppExceptions.Forbidden(
                    "Принудительная отмена участия доступна только организатору или администратору.");
            }

            if (string.IsNullOrWhiteSpace(command.Reason))
            {
                throw AppExceptions.Validation("При принудительной отмене укажите причину.");
            }
        }

        var wasMain = participant.Status == ParticipantStatus.Main;
        var fromStatus = participant.Status;
        participant.Status = ParticipantStatus.Cancelled;
        participant.QueuePosition = null;
        participant.GuestCount = 0;
        participant.LeftAt = now;
        participant.CancellationReason = string.IsNullOrWhiteSpace(command.Reason) ? null : command.Reason.Trim();
        participant.CancelledByUserId = userId;
        participant.IsLateCancellation = !selfCancellationAllowed;

        _db.GameParticipantHistory.Add(new GameParticipantHistory
        {
            GameId = gameId,
            UserId = userId,
            FromStatus = fromStatus,
            ToStatus = ParticipantStatus.Cancelled,
            ChangedByUserId = userId,
            Reason = participant.CancellationReason ?? (selfCancellationAllowed
                ? "Отмена участия"
                : "Поздняя отмена участия"),
            CreatedAt = now
        });

        // Exactly one waitlist promotion when a main-list place is freed before the start.
        var promoted = wasMain
            ? await ParticipationOperations.PromoteFirstSuitableAsync(_db, game, participants, now, userId,
                cancellationToken)
            : null;

        ParticipationRules.NormalizeQueuePositions(participants);
        ParticipationOperations.RecalculateStatus(game, participants);

        await _db.SaveChangesAsync(cancellationToken);

        if (promoted is not null)
        {
            await _notifications.NotifyAsync(promoted.UserId, NotificationType.PromotedFromWaitlist,
                "Вы в основном списке",
                $"Освободилось место: вы переведены из резерва в основной список игры «{game.Name}».",
                new { gameId }, cancellationToken);
        }

        // Организатор получает уведомление об отмене участия (с информацией, кто занял место).
        if (game.OrganizerId != userId)
        {
            var involvedIds = new List<Guid> { userId };
            if (promoted is not null) involvedIds.Add(promoted.UserId);
            var involved = await _db.Users.AsNoTracking()
                .Where(item => involvedIds.Contains(item.Id))
                .Select(item => new { item.Id, item.FirstName, item.LastName, item.Email })
                .ToListAsync(cancellationToken);

            string NameOf(Guid id)
            {
                var row = involved.FirstOrDefault(item => item.Id == id);
                if (row is null) return "Участник";
                var full = $"{row.FirstName} {row.LastName}".Trim();
                return string.IsNullOrWhiteSpace(full) ? row.Email : full;
            }

            var leavingName = NameOf(userId);
            var message = $"Отмена участия: {leavingName} — игра «{game.Name}»."
                          + (participant.IsLateCancellation ? " (поздняя отмена)" : string.Empty)
                          + (promoted is not null
                              ? $" Место занято: {NameOf(promoted.UserId)} (из резерва)."
                              : string.Empty);

            await _notifications.NotifyAsync(game.OrganizerId, NotificationType.ParticipantLeft,
                "Отмена участия", message,
                new { gameId, participantUserId = userId, participantName = leavingName }, cancellationToken);
        }

        if (isAdmin)
        {
            await _auditLogger.LogAsync("PARTICIPATION_FORCE_CANCELLED", nameof(Game), gameId,
                GameWriteSupport.ToJson(new { userId, reason = participant.CancellationReason }), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return ParticipationOperations.ToDto(game, participant, participants);
    }
}

public sealed class RemoveGameParticipantHandler : ICommandHandler<RemoveGameParticipantCommand, ParticipationDto>
{
    private readonly IAppDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly INotificationService _notifications;
    private readonly IAuditLogger _auditLogger;

    public RemoveGameParticipantHandler(IAppDbContext db, IUnitOfWork unitOfWork, ICurrentUser currentUser,
        IClock clock, INotificationService notifications, IAuditLogger auditLogger)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _notifications = notifications;
        _auditLogger = auditLogger;
    }

    public async Task<ParticipationDto> HandleAsync(RemoveGameParticipantCommand command,
        CancellationToken cancellationToken)
    {
        var gameId = command.GameId;
        var targetUserId = command.UserId;
        var actorId = _currentUser.RequireUserId();
        if (string.IsNullOrWhiteSpace(command.Reason))
        {
            throw AppExceptions.Validation("Укажите причину исключения участника.");
        }

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        await _unitOfWork.AcquireGameLockAsync(gameId, cancellationToken);

        var now = _clock.UtcNow;
        var game = await _db.Games.FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");
        ParticipationOperations.EnsureOrganizerOrAdmin(game, actorId, _currentUser);

        if (targetUserId == game.OrganizerId)
        {
            throw AppExceptions.Validation("Нельзя исключить организатора игры.");
        }

        var participants = await ParticipationOperations.LoadParticipantsAsync(_db, gameId, cancellationToken);
        var participant = participants.FirstOrDefault(item => item.UserId == targetUserId &&
                                                              item.Status is ParticipantStatus.Main
                                                                  or ParticipantStatus.Waitlist)
                          ?? throw AppExceptions.NotFound("Участник не найден в этой игре.");

        var wasMain = participant.Status == ParticipantStatus.Main;
        var fromStatus = participant.Status;
        participant.Status = ParticipantStatus.Removed;
        participant.QueuePosition = null;
        participant.GuestCount = 0;
        participant.LeftAt = now;
        participant.CancellationReason = command.Reason!.Trim();
        participant.CancelledByUserId = actorId;
        participant.IsLateCancellation = !game.IsSelfCancellationAllowed(now);

        _db.GameParticipantHistory.Add(new GameParticipantHistory
        {
            GameId = gameId,
            UserId = targetUserId,
            FromStatus = fromStatus,
            ToStatus = ParticipantStatus.Removed,
            ChangedByUserId = actorId,
            Reason = participant.CancellationReason,
            CreatedAt = now
        });

        var promoted = wasMain && game.StartDateTimeUtc > now && game.AcceptsParticipants(now)
            ? await ParticipationOperations.PromoteFirstSuitableAsync(_db, game, participants, now, targetUserId,
                cancellationToken)
            : null;

        ParticipationRules.NormalizeQueuePositions(participants);
        ParticipationOperations.RecalculateStatus(game, participants);

        await _db.SaveChangesAsync(cancellationToken);

        await _notifications.NotifyAsync(targetUserId, NotificationType.RemovedFromGame, "Участие отменено",
            $"Организатор исключил вас из игры «{game.Name}». Причина: {participant.CancellationReason}.",
            new { gameId }, cancellationToken);

        if (promoted is not null)
        {
            await _notifications.NotifyAsync(promoted.UserId, NotificationType.PromotedFromWaitlist,
                "Вы в основном списке",
                $"Освободилось место: вы переведены из резерва в основной список игры «{game.Name}».",
                new { gameId }, cancellationToken);
        }

        if (_currentUser.IsInRole(SystemRoles.Administrator))
        {
            await _auditLogger.LogAsync("PARTICIPANT_REMOVED", nameof(Game), gameId,
                GameWriteSupport.ToJson(new { targetUserId, reason = command.Reason }), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return ParticipationOperations.ToDto(game, participant, participants);
    }
}

public sealed class PromoteGameParticipantHandler
    : ICommandHandler<PromoteGameParticipantCommand, ParticipationDto>
{
    private readonly IAppDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly INotificationService _notifications;

    public PromoteGameParticipantHandler(IAppDbContext db, IUnitOfWork unitOfWork, ICurrentUser currentUser,
        IClock clock, INotificationService notifications)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _notifications = notifications;
    }

    public async Task<ParticipationDto> HandleAsync(PromoteGameParticipantCommand command,
        CancellationToken cancellationToken)
    {
        var gameId = command.GameId;
        var targetUserId = command.UserId;
        var actorId = _currentUser.RequireUserId();

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        await _unitOfWork.AcquireGameLockAsync(gameId, cancellationToken);

        var now = _clock.UtcNow;
        var game = await _db.Games.FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");
        ParticipationOperations.EnsureOrganizerOrAdmin(game, actorId, _currentUser);

        if (!game.AcceptsParticipants(now))
        {
            throw AppExceptions.Unprocessable("Игра уже началась, отменена или завершена.",
                ErrorCodes.GameNotJoinable);
        }

        var participants = await ParticipationOperations.LoadParticipantsAsync(_db, gameId, cancellationToken);
        var target = participants.FirstOrDefault(item => item.UserId == targetUserId &&
                                                         item.Status == ParticipantStatus.Waitlist)
                     ?? throw AppExceptions.Unprocessable("Пользователь не находится в резерве этой игры.",
                         ErrorCodes.Validation);

        var occupiedSeats = participants
            .Where(item => item.Status == ParticipantStatus.Main)
            .Sum(item => 1 + item.GuestCount);
        if (occupiedSeats + 1 + target.GuestCount > game.MaxPlayers)
        {
            throw AppExceptions.Conflict("Свободных мест нет — продвижение невозможно.",
                ErrorCodes.SlotUnavailable);
        }

        var fromStatus = target.Status;
        target.Status = ParticipantStatus.Main;
        target.QueuePosition = null;

        _db.GameParticipantHistory.Add(new GameParticipantHistory
        {
            GameId = gameId,
            UserId = targetUserId,
            FromStatus = fromStatus,
            ToStatus = ParticipantStatus.Main,
            ChangedByUserId = actorId,
            Reason = string.IsNullOrWhiteSpace(command.Reason)
                ? "Ручное продвижение организатором"
                : command.Reason.Trim(),
            CreatedAt = now
        });

        ParticipationRules.NormalizeQueuePositions(participants);
        ParticipationOperations.RecalculateStatus(game, participants);

        await _db.SaveChangesAsync(cancellationToken);

        await _notifications.NotifyAsync(targetUserId, NotificationType.PromotedFromWaitlist,
            "Вы в основном списке",
            $"Организатор перевёл вас из резерва в основной список игры «{game.Name}».",
            new { gameId }, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ParticipationOperations.ToDto(game, target, participants, promotedFromWaitlist: true);
    }
}

/// <summary>Общие операции участия, разделяемые командами (аналог статического guard-хелпера площадок).</summary>
internal static class ParticipationOperations
{
    /// <summary>Человекочитаемое имя участника для текста уведомления организатору.</summary>
    public static string DisplayNameOf(User user)
    {
        var full = $"{user.FirstName} {user.LastName}".Trim();
        return string.IsNullOrWhiteSpace(full) ? user.Email : full;
    }

    public static async Task<List<GameParticipant>> LoadParticipantsAsync(IAppDbContext db, Guid gameId,
        CancellationToken cancellationToken) =>
        await db.GameParticipants
            .Include(participant => participant.User)
            .Where(participant => participant.GameId == gameId)
            .ToListAsync(cancellationToken);

    public static async Task EnsureNotBlacklistedAsync(IAppDbContext db, Guid organizerId, Guid userId,
        CancellationToken cancellationToken)
    {
        if (organizerId == userId) return;
        var blocked = await db.BlacklistEntries.AsNoTracking().AnyAsync(entry =>
            entry.OwnerUserId == organizerId && entry.BlockedUserId == userId, cancellationToken);
        if (blocked)
        {
            throw AppExceptions.Unprocessable("Организатор ограничил ваше участие в своих играх.",
                ErrorCodes.Blacklisted);
        }
    }

    /// <summary>
    /// Promotes the first waitlist user that is not blacklisted by the organizer. Mutates at most one
    /// participant row, which is exactly what the "exactly one promotion" acceptance criterion requires.
    /// </summary>
    public static async Task<GameParticipant?> PromoteFirstSuitableAsync(IAppDbContext db, Game game,
        List<GameParticipant> participants, DateTimeOffset now, Guid actorId, CancellationToken cancellationToken)
    {
        if (!game.AcceptsParticipants(now)) return null;
        var occupiedSeats = participants
            .Where(participant => participant.Status == ParticipantStatus.Main)
            .Sum(participant => 1 + participant.GuestCount);
        if (occupiedSeats >= game.MaxPlayers)
        {
            return null;
        }

        var blockedIds = await db.BlacklistEntries.AsNoTracking()
            .Where(entry => entry.OwnerUserId == game.OrganizerId || entry.IsAutomatic)
            .Select(entry => entry.BlockedUserId)
            .ToListAsync(cancellationToken);

        var promoted = ParticipationRules.SelectNextForPromotion(participants, blockedIds);
        if (promoted is null) return null;

        participants.RemoveAll(participant => participant.Status == ParticipantStatus.Cancelled ||
                                              participant.Status == ParticipantStatus.Removed);
        var fromStatus = promoted.Status;
        promoted.Status = ParticipantStatus.Main;
        promoted.QueuePosition = null;
        promoted.GuestCount = 0;

        db.GameParticipantHistory.Add(new GameParticipantHistory
        {
            GameId = game.Id,
            UserId = promoted.UserId,
            FromStatus = fromStatus,
            ToStatus = ParticipantStatus.Main,
            ChangedByUserId = actorId,
            Reason = "Продвижение из резерва после освобождения места",
            CreatedAt = now
        });

        db.GameHistory.Add(new GameHistory
        {
            GameId = game.Id,
            ChangeType = GameChangeType.ParticipantPromoted,
            Description = "Участник переведён из резерва в основной список",
            ChangedByUserId = actorId,
            CreatedAt = now
        });

        return promoted;
    }

    public static int OccupiedSeats(IEnumerable<GameParticipant> participants) =>
        participants.Where(participant => participant.Status == ParticipantStatus.Main)
            .Sum(participant => 1 + participant.GuestCount);

    public static void RecalculateStatus(Game game, List<GameParticipant> participants)
    {
        game.Status = game.CalculateStatus(OccupiedSeats(participants));
    }

    public static void EnsureOrganizerOrAdmin(Game game, Guid actorId, ICurrentUser currentUser)
    {
        var isOrganizer = game.OrganizerId == actorId;
        var isStaff = currentUser.IsInRole(SystemRoles.Administrator) ||
                      currentUser.IsInRole(SystemRoles.Moderator);
        if (!isOrganizer && !isStaff)
        {
            throw AppExceptions.Forbidden("Действие доступно только организатору игры.");
        }
    }

    public static ParticipationDto ToDto(Game game, GameParticipant participant,
        List<GameParticipant> participants, bool promotedFromWaitlist = false)
    {
        var occupiedSeats = OccupiedSeats(participants);
        var waitlistCount = participants.Count(item => item.Status == ParticipantStatus.Waitlist);
        return new ParticipationDto(
            game.Id,
            participant.UserId,
            participant.Status,
            participant.QueuePosition,
            participant.JoinedAt,
            occupiedSeats,
            waitlistCount,
            Math.Max(0, game.MaxPlayers - occupiedSeats),
            game.Status,
            promotedFromWaitlist);
    }
}
