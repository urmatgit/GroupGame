using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Games;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Attendance;

public sealed record AttendanceMarkRequest(Guid UserId, AttendanceStatus Status, string? Comment = null);

public sealed record MarkAttendanceRequest(IReadOnlyList<AttendanceMarkRequest> Marks);

public sealed record AttendanceItemDto(Guid UserId, string DisplayName, AttendanceStatus Status,
    string? Comment, DateTimeOffset MarkedAt);

public sealed record AttendanceSummaryDto(Guid GameId, IReadOnlyList<AttendanceItemDto> Marks);

/// <summary>
/// Attendance is recorded only after the game is completed and only by the organizer (or staff).
/// Upsert keeps the operation idempotent thanks to the unique index (GameId, UserId).
/// </summary>
public sealed class AttendanceService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly INotificationService _notifications;
    private readonly IAuditLogger _auditLogger;

    public AttendanceService(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        INotificationService notifications, IAuditLogger auditLogger)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _notifications = notifications;
        _auditLogger = auditLogger;
    }

    public async Task<AttendanceSummaryDto> MarkAsync(Guid gameId, MarkAttendanceRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = _currentUser.RequireUserId();
        var game = await _db.Games.FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        EnsureOrganizerOrStaff(game);

        if (game.Status != GameStatus.Completed)
        {
            throw AppExceptions.Unprocessable("Посещаемость отмечается только после завершения игры.",
                ErrorCodes.Validation);
        }

        if (request.Marks is null || request.Marks.Count == 0)
        {
            throw AppExceptions.Validation("Передайте хотя бы одну отметку посещаемости.");
        }

        var duplicate = request.Marks.GroupBy(mark => mark.UserId).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw AppExceptions.Validation("Участник указан в отметках несколько раз.");
        }

        var mainParticipants = await _db.GameParticipants.AsNoTracking()
            .Include(participant => participant.User)
            .Where(participant => participant.GameId == gameId && participant.Status == ParticipantStatus.Main)
            .ToListAsync(cancellationToken);
        var participantMap = mainParticipants.ToDictionary(participant => participant.UserId);

        foreach (var mark in request.Marks)
        {
            if (!participantMap.ContainsKey(mark.UserId))
            {
                throw AppExceptions.Unprocessable("Отмечать можно только участников основного списка этой игры.", "INVALID_ATTENDANCE_MARK");
            }
        }

        var now = _clock.UtcNow;
        var existing = await _db.GameAttendances
            .Where(attendance => attendance.GameId == gameId)
            .ToListAsync(cancellationToken);
        var existingMap = existing.ToDictionary(attendance => attendance.UserId);

        var changed = new List<(Guid UserId, AttendanceStatus Status)>();
        foreach (var mark in request.Marks)
        {
            if (!existingMap.TryGetValue(mark.UserId, out var attendance))
            {
                attendance = new GameAttendance { GameId = gameId, UserId = mark.UserId };
                _db.GameAttendances.Add(attendance);
                existingMap[mark.UserId] = attendance;
            }
            else if (attendance.Status == mark.Status && attendance.Comment == mark.Comment)
            {
                continue;
            }

            attendance.Status = mark.Status;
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

        return await GetSummaryAsync(gameId, cancellationToken);
    }

    public async Task<AttendanceSummaryDto> GetSummaryAsync(Guid gameId, CancellationToken cancellationToken)
    {
        var attendances = await _db.GameAttendances.AsNoTracking()
            .Include(attendance => attendance.User)
            .Where(attendance => attendance.GameId == gameId)
            .OrderBy(attendance => attendance.MarkedAt)
            .ToListAsync(cancellationToken);

        var items = attendances.Select(attendance => new AttendanceItemDto(
            attendance.UserId,
            attendance.User?.DisplayName ?? string.Empty,
            attendance.Status,
            attendance.Comment,
            attendance.MarkedAt)).ToList();

        return new AttendanceSummaryDto(gameId, items);
    }

    private void EnsureOrganizerOrStaff(Game game)
    {
        var userId = _currentUser.UserId;
        var isOrganizer = userId is not null && game.OrganizerId == userId;
        var isStaff = _currentUser.IsInRole(SystemRoles.Administrator) || _currentUser.IsInRole(SystemRoles.Moderator);
        if (!isOrganizer && !isStaff)
        {
            throw AppExceptions.Forbidden("Отмечать посещаемость может только организатор игры.");
        }
    }
}
