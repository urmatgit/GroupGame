using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Games;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Attendance;

public sealed record AttendanceMarkRequest(Guid UserId, AttendanceStatus Status, string? Comment = null, bool Paid = true);

public sealed record AttendanceItemDto(Guid UserId, string DisplayName, AttendanceStatus Status,
    string? Comment, DateTimeOffset MarkedAt, bool Paid = true);

public sealed record AttendanceSummaryDto(Guid GameId, IReadOnlyList<AttendanceItemDto> Marks);

/// <summary>
/// Отметка посещаемости завершённой игры организатором/админом. Upsert идемпотентен благодаря
/// уникальному индексу (GameId, UserId).
/// </summary>
public sealed record MarkGameAttendanceCommand(
    Guid GameId,
    IReadOnlyList<AttendanceMarkRequest>? Marks = null) : ICommand<AttendanceSummaryDto>;

public sealed class MarkGameAttendanceHandler : ICommandHandler<MarkGameAttendanceCommand, AttendanceSummaryDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly INotificationService _notifications;
    private readonly IAuditLogger _auditLogger;

    public MarkGameAttendanceHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        INotificationService notifications, IAuditLogger auditLogger)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _notifications = notifications;
        _auditLogger = auditLogger;
    }

    public async Task<AttendanceSummaryDto> HandleAsync(MarkGameAttendanceCommand command,
        CancellationToken cancellationToken)
    {
        var gameId = command.GameId;
        var actorId = _currentUser.RequireUserId();
        var game = await _db.Games.FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        AttendanceAccess.EnsureOrganizerOrStaff(game, _currentUser);

        if (game.Status != GameStatus.Completed)
        {
            throw AppExceptions.Unprocessable("Посещаемость отмечается только после завершения игры.",
                ErrorCodes.Validation);
        }

        if (command.Marks is null || command.Marks.Count == 0)
        {
            throw AppExceptions.Validation("Передайте хотя бы одну отметку посещаемости.");
        }

        var duplicate = command.Marks.GroupBy(mark => mark.UserId).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw AppExceptions.Validation("Участник указан в отметках несколько раз.");
        }

        var mainParticipants = await _db.GameParticipants.AsNoTracking()
            .Include(participant => participant.User)
            .Where(participant => participant.GameId == gameId && participant.Status == ParticipantStatus.Main)
            .ToListAsync(cancellationToken);
        var participantMap = mainParticipants.ToDictionary(participant => participant.UserId);

        foreach (var mark in command.Marks)
        {
            if (!participantMap.ContainsKey(mark.UserId))
            {
                throw AppExceptions.Unprocessable("Отмечать можно только участников основного списка этой игры.",
                    "INVALID_ATTENDANCE_MARK");
            }
        }

        var now = _clock.UtcNow;
        var existing = await _db.GameAttendances
            .Where(attendance => attendance.GameId == gameId)
            .ToListAsync(cancellationToken);
        var existingMap = existing.ToDictionary(attendance => attendance.UserId);

        var changed = new List<(Guid UserId, AttendanceStatus Status)>();
        foreach (var mark in command.Marks)
        {
            if (!existingMap.TryGetValue(mark.UserId, out var attendance))
            {
                attendance = new GameAttendance { GameId = gameId, UserId = mark.UserId };
                _db.GameAttendances.Add(attendance);
                existingMap[mark.UserId] = attendance;
            }
            else if (attendance.Status == mark.Status && attendance.Comment == mark.Comment
                     && attendance.IsPaid == mark.Paid)
            {
                continue;
            }

            attendance.Status = mark.Status;
            attendance.IsPaid = mark.Paid;
            attendance.Comment = string.IsNullOrWhiteSpace(mark.Comment) ? null : mark.Comment.Trim();
            attendance.MarkedByUserId = actorId;
            attendance.MarkedAt = now;
            changed.Add((mark.UserId, mark.Status));
        }

        if (changed.Count > 0)
        {
            _db.GameHistory.Add(new GameHistory
            {
                GameId = gameId,
                ChangeType = GameChangeType.ParticipantReported,
                Description = $"Отмечена посещаемость участников: {changed.Count}",
                ChangedByUserId = actorId,
                CreatedAt = now
            });
        }

        await _db.SaveChangesAsync(cancellationToken);

        await RecalculateReliabilityAsync(changed, now, cancellationToken);

        foreach (var item in changed)
        {
            var title = item.Status switch
            {
                AttendanceStatus.Attended => "Посещение отмечено",
                AttendanceStatus.NoShow => "Отмечена неявка",
                _ => "Отмечена уважительная причина"
            };

            await _notifications.NotifyAsync(item.UserId, NotificationType.AttendanceMarked, title,
                $"Организатор отметил ваше участие в игре «{game.Name}»: {item.Status}.",
                new { gameId }, cancellationToken);
        }

        if (_currentUser.IsInRole(SystemRoles.Administrator) || _currentUser.IsInRole(SystemRoles.Moderator))
        {
            await _auditLogger.LogAsync("ATTENDANCE_MARKED", nameof(Game), gameId,
                GameWriteSupport.ToJson(new { marks = changed.Count }), cancellationToken);
        }

        return await AttendanceMappings.LoadSummaryAsync(_db, gameId, cancellationToken);
    }

    /// <summary>
    /// Пересчитывает надёжность по полной истории посещаемости игрока (детерминированно,
    /// чтобы исправление отметки организатором давало корректный результат).
    /// </summary>
    private async Task RecalculateReliabilityAsync(
        IReadOnlyList<(Guid UserId, AttendanceStatus Status)> changed, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (changed.Count == 0) return;
        foreach (var userId in changed.Select(item => item.UserId).Distinct())
        {
            // Автоблокировка срабатывает только на новую неявку: после снятия блокировки
            // админом восстановление посещениями не должно блокировать игрока снова.
            var markedNoShow = changed.Any(item =>
                item.UserId == userId && item.Status == AttendanceStatus.NoShow);
            var user = await _db.Users.FirstOrDefaultAsync(entity => entity.Id == userId, cancellationToken);
            if (user is null) continue;

            var history = await _db.GameAttendances.AsNoTracking()
                .Where(item => item.UserId == userId &&
                               (item.Status == AttendanceStatus.Attended || item.Status == AttendanceStatus.NoShow))
                .OrderBy(item => item.Game.StartDateTimeUtc)
                .ThenBy(item => item.MarkedAt)
                .Select(item => item.Status)
                .ToListAsync(cancellationToken);
            var state = ReliabilityRules.Recalculate(history);

            user.Reliability = state.Reliability;
            user.ConsecutiveAttended = state.ConsecutiveAttended;
            user.ConsecutiveNoShow = state.ConsecutiveNoShow;
            user.UpdatedAt = now;

            // Надёжность изменилась у игрока, стоящего в резерве другой игры — пересортировываем очередь.
            var waitingGameIds = await _db.GameParticipants
                .Where(item => item.UserId == userId && item.Status == ParticipantStatus.Waitlist)
                .Select(item => item.GameId)
                .ToListAsync(cancellationToken);
            foreach (var waitingGameId in waitingGameIds)
            {
                var waiting = await _db.GameParticipants
                    .Include(item => item.User)
                    .Where(item => item.GameId == waitingGameId)
                    .ToListAsync(cancellationToken);
                ParticipationRules.NormalizeQueuePositions(waiting);
            }

            if (!markedNoShow || !state.BlacklistTriggered || user.IsBlacklisted) continue;

            var reason = state.ConsecutiveNoShow >= ReliabilityRules.ConsecutiveNoShowLimit
                ? $"Надёжность {state.Reliability}: {state.ConsecutiveNoShow} неявки подряд"
                : $"Надёжность {state.Reliability} ниже {ReliabilityRules.BlacklistThreshold}";
            user.IsBlacklisted = true;
            user.BlacklistedAt = now;
            user.BlacklistReason = reason;

            var hasAutomaticEntry = await _db.BlacklistEntries.AnyAsync(entry =>
                entry.BlockedUserId == userId && entry.IsAutomatic, cancellationToken);
            if (!hasAutomaticEntry)
            {
                _db.BlacklistEntries.Add(new BlacklistEntry
                {
                    OwnerUserId = null,
                    BlockedUserId = userId,
                    IsAutomatic = true,
                    Reason = reason,
                    CreatedAt = now
                });
            }

            await _auditLogger.LogAsync("RELIABILITY_BLACKLISTED", nameof(User), userId,
                GameWriteSupport.ToJson(new { reliability = state.Reliability, reason }), cancellationToken);
            await _notifications.NotifyAsync(userId, NotificationType.ModerationAction,
                "Вы в чёрном списке", $"Игрок заблокирован автоматически. {reason}.",
                new { reason = "reliability" }, cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Общие чтения/проверки посещаемости, разделяемые командой и запросом.</summary>
internal static class AttendanceAccess
{
    public static void EnsureOrganizerOrStaff(Game game, ICurrentUser currentUser)
    {
        var userId = currentUser.UserId;
        var isOrganizer = userId is not null && game.OrganizerId == userId;
        var isStaff = currentUser.IsInRole(SystemRoles.Administrator) ||
                      currentUser.IsInRole(SystemRoles.Moderator);
        if (!isOrganizer && !isStaff)
        {
            throw AppExceptions.Forbidden("Действие с посещаемостью доступно только организатору игры.");
        }
    }
}

internal static class AttendanceMappings
{
    public static async Task<AttendanceSummaryDto> LoadSummaryAsync(IAppDbContext db, Guid gameId,
        CancellationToken cancellationToken)
    {
        var attendances = await db.GameAttendances.AsNoTracking()
            .Include(attendance => attendance.User)
            .Where(attendance => attendance.GameId == gameId)
            .OrderBy(attendance => attendance.MarkedAt)
            .ToListAsync(cancellationToken);

        var items = attendances.Select(attendance => new AttendanceItemDto(
            attendance.UserId,
            attendance.User?.DisplayName ?? string.Empty,
            attendance.Status,
            attendance.Comment,
            attendance.MarkedAt,
            attendance.IsPaid)).ToList();

        return new AttendanceSummaryDto(gameId, items);
    }
}
