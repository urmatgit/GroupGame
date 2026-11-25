using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Complaints;

/// <summary>
/// Moderation queue and complaint resolution (ТЗ §14, BUSINESS_RULES R33–R35).
/// A decision applies the sanction (<see cref="ModerationAction"/> + account status), optionally cancels
/// the reported game, notifies both sides, writes <c>AuditLog</c> and is transactional.
/// </summary>
public sealed class ComplaintModerationService
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly INotificationService _notifications;
    private readonly IUnitOfWork _unitOfWork;

    public ComplaintModerationService(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IAuditLogger audit, INotificationService notifications, IUnitOfWork unitOfWork)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _audit = audit;
        _notifications = notifications;
        _unitOfWork = unitOfWork;
    }

    // ---------------------------------------------------------------- queue

    public async Task<PagedResult<ComplaintDto>> GetQueueAsync(PageQuery page, ComplaintStatus? status,
        ComplaintCategory? category, ComplaintTargetType? targetType, string? search, DateTimeOffset? from,
        DateTimeOffset? to, CancellationToken cancellationToken = default)
    {
        var query = _db.Complaints.AsNoTracking();
        if (status is not null) query = query.Where(c => c.Status == status);
        if (category is not null) query = query.Where(c => c.Category == category);
        if (targetType is not null) query = query.Where(c => c.TargetType == targetType);
        if (from is not null) query = query.Where(c => c.CreatedAt >= from);
        if (to is not null) query = query.Where(c => c.CreatedAt <= to);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var lowered = search.Trim().ToLowerInvariant();
            query = query.Where(c => EF.Functions.ILike(c.Description, $"%{lowered}%")
                                     || (c.TargetUser != null &&
                                         (EF.Functions.ILike(c.TargetUser.FirstName, $"%{lowered}%")
                                          || EF.Functions.ILike(c.TargetUser.LastName, $"%{lowered}%")))
                                     || (c.TargetGame != null && EF.Functions.ILike(c.TargetGame.Name, $"%{lowered}%")));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(c => c.Status == ComplaintStatus.New || c.Status == ComplaintStatus.InReview ? 0 : 1)
            .ThenByDescending(c => c.CreatedAt)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(ComplaintMappings.ToDto)
            .ToListAsync(cancellationToken);

        return PagedResult<ComplaintDto>.Create(items, total, page);
    }

    // ---------------------------------------------------------------- detail with context

    public async Task<AdminComplaintDetailDto> GetDetailAsync(Guid complaintId,
        CancellationToken cancellationToken = default)
    {
        var complaint = await _db.Complaints.AsNoTracking()
            .Where(c => c.Id == complaintId)
            .Select(ComplaintMappings.ToDto)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw AppExceptions.NotFound("Жалоба не найдена.");

        ComplaintUserBriefDto? targetUser = null;
        if (complaint.TargetUserId is not null)
        {
            var user = await _db.Users.AsNoTracking()
                .Where(u => u.Id == complaint.TargetUserId)
                .Select(u => new ComplaintUserBriefDto(u.Id, u.FirstName + " " + u.LastName, u.PhotoUrl,
                    u.Status,
                    _db.Ratings.Where(r => r.ToUserId == u.Id && r.IsVisible)
                        .Select(r => (double?)r.Score).Average(),
                    _db.Ratings.Count(r => r.ToUserId == u.Id && r.IsVisible)))
                .FirstOrDefaultAsync(cancellationToken);
            targetUser = user;
        }

        ComplaintGameBriefDto? targetGame = null;
        if (complaint.TargetGameId is not null)
        {
            targetGame = await _db.Games.AsNoTracking()
                .Where(g => g.Id == complaint.TargetGameId)
                .Select(g => new ComplaintGameBriefDto(g.Id, g.Name, g.Status, g.StartDateTimeUtc,
                    g.OrganizerId, g.Organizer.FirstName + " " + g.Organizer.LastName,
                    g.City == null ? null : g.City.Name, g.Venue == null ? null : g.Venue.Name))
                .FirstOrDefaultAsync(cancellationToken);
        }

        var statsQuery = _db.Complaints.AsNoTracking().Where(c => c.Id != complaintId);
        statsQuery = complaint.TargetUserId is not null
            ? statsQuery.Where(c => c.TargetUserId == complaint.TargetUserId)
            : complaint.TargetGameId is not null
                ? statsQuery.Where(c => c.TargetGameId == complaint.TargetGameId)
                : statsQuery.Where(c => false);

        var stats = new ComplaintTargetStatsDto(
            await statsQuery.CountAsync(cancellationToken),
            await statsQuery.CountAsync(c => c.Status == ComplaintStatus.New || c.Status == ComplaintStatus.InReview,
                cancellationToken),
            await statsQuery.CountAsync(c => c.Status == ComplaintStatus.Resolved, cancellationToken));

        var actions = await GetModerationActionsAsync(complaint.TargetUserId, complaint.TargetGameId,
            cancellationToken);

        return new AdminComplaintDetailDto(complaint, targetUser, targetGame, stats, actions);
    }

    private async Task<IReadOnlyList<ComplaintModerationActionDto>> GetModerationActionsAsync(Guid? targetUserId,
        Guid? targetGameId, CancellationToken cancellationToken)
    {
        var query = _db.ModerationActions.AsNoTracking();
        query = targetUserId is not null
            ? query.Where(a => a.UserId == targetUserId)
            : targetGameId is not null
                ? query.Where(a => a.ComplaintId != null
                                   && _db.Complaints.Any(c => c.Id == a.ComplaintId && c.TargetGameId == targetGameId))
                : query.Where(a => false);

        return await query
            .OrderByDescending(a => a.CreatedAt)
            .Take(50)
            .Select(a => new ComplaintModerationActionDto(a.Id, a.UserId,
                a.User.FirstName + " " + a.User.LastName, a.Type, a.Reason, a.ComplaintId, a.StartsAt,
                a.EndsAt, a.IsActive, a.CreatedAt, a.CreatedByUserId))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Admin «Блокировки» section: every applied moderation sanction with filters and pagination.</summary>
    public async Task<PagedResult<ComplaintModerationActionDto>> GetModerationActionsAsync(PageQuery page,
        Guid? userId, ModerationActionType? type, bool? activeOnly, CancellationToken cancellationToken = default)
    {
        var query = _db.ModerationActions.AsNoTracking();
        if (userId is not null) query = query.Where(a => a.UserId == userId);
        if (type is not null) query = query.Where(a => a.Type == type);
        if (activeOnly == true) query = query.Where(a => a.IsActive);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(a => new ComplaintModerationActionDto(a.Id, a.UserId,
                a.User.FirstName + " " + a.User.LastName, a.Type, a.Reason, a.ComplaintId, a.StartsAt,
                a.EndsAt, a.IsActive, a.CreatedAt, a.CreatedByUserId))
            .ToListAsync(cancellationToken);

        return PagedResult<ComplaintModerationActionDto>.Create(items, total, page);
    }

    // ---------------------------------------------------------------- resolution

    public async Task<AdminComplaintDetailDto> ResolveAsync(Guid complaintId, ResolveComplaintRequest request,
        CancellationToken cancellationToken = default)
    {
        var actorRoles = _currentUser.Roles;
        var actorId = _currentUser.RequireUserId();

        if (request.Status is not (ComplaintStatus.InReview or ComplaintStatus.Resolved
            or ComplaintStatus.Rejected))
        {
            throw AppExceptions.Validation(
                "status должен быть InReview, Resolved или Rejected.");
        }

        var complaint = await _db.Complaints.FirstOrDefaultAsync(c => c.Id == complaintId, cancellationToken)
                        ?? throw AppExceptions.NotFound("Жалоба не найдена.");

        if (ModerationRules.IsFinalStatus(complaint.Status))
        {
            throw AppExceptions.Conflict("Жалоба уже закрыта: повторное решение запрещено.");
        }

        if (!ModerationRules.IsValidTransition(complaint.Status, request.Status))
        {
            throw AppExceptions.Conflict($"Недопустимый переход статуса жалобы: {complaint.Status} → {request.Status}.");
        }

        if (!ModerationRules.IsResolutionConsistent(request.Status, request.Resolution))
        {
            throw AppExceptions.Validation(
                "Для статуса Rejected решение (resolution) должно быть None; для Resolved укажите решение.");
        }

        if (!ModerationRules.CanApply(actorRoles, request.Resolution))
        {
            throw AppExceptions.Forbidden(
                "Недостаточно прав для этого решения: постоянная блокировка доступна только администратору.");
        }

        if (ModerationRules.RequiresTargetUser(request.Resolution) && complaint.TargetUserId is null)
        {
            throw AppExceptions.Validation(
                "Решение-санкция применимо только к жалобе на пользователя (targetType=User).");
        }

        if (ModerationRules.RequiresTargetGame(request.Resolution) && complaint.TargetGameId is null)
        {
            throw AppExceptions.Validation(
                "Решение GameCancelled применимо только к жалобе на игру (targetType=Game).");
        }

        var now = _clock.UtcNow;
        var note = (request.ResolutionNote ?? string.Empty).Trim();
        if (note.Length > 2000) note = note[..2000];
        var reason = note.Length > 0 ? note : complaint.Description;

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var sanction = ModerationRules.GetSanctionPlan(request.Resolution);
            Guid? sanctionedUserId = null;

            if (sanction?.ActionType is not null && complaint.TargetUserId is { } targetUserId)
            {
                var target = await _db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, cancellationToken)
                             ?? throw AppExceptions.NotFound("Пользователь, на которого подана жалоба, не найден.");

                _db.ModerationActions.Add(new ModerationAction
                {
                    UserId = target.Id,
                    Type = sanction.ActionType.Value,
                    Reason = reason,
                    ComplaintId = complaint.Id,
                    CreatedByUserId = actorId,
                    StartsAt = now,
                    EndsAt = sanction.IsTemporary
                        ? now.AddDays(ModerationRules.NormalizeBlockDays(request.BlockDurationDays))
                        : null,
                    IsActive = true,
                    CreatedAt = now
                });

                if (sanction.AccountStatus is not null && target.Status != AccountStatus.Deleted)
                {
                    target.Status = sanction.AccountStatus.Value;
                    target.UpdatedAt = now;
                }

                sanctionedUserId = target.Id;
            }

            if (request.Resolution == ModerationResolution.GameCancelled)
            {
                await CancelGameAsync(complaint.TargetGameId!.Value, actorId, reason, now, cancellationToken);
            }

            complaint.Status = request.Status;
            complaint.Resolution = request.Resolution;
            complaint.ResolutionNote = note.Length == 0 ? null : note;
            if (ModerationRules.IsFinalStatus(request.Status))
            {
                complaint.ResolvedByUserId = actorId;
                complaint.ResolvedAt = now;
            }

            // Notify the reporter about the outcome (in-app mandatory, push respects preferences).
            var resolutionText = request.Status == ComplaintStatus.Rejected
                ? "Жалоба отклонена."
                : $"Решение: {TranslateResolution(request.Resolution)}.";
            await _notifications.NotifyAsync(complaint.ReporterUserId, NotificationType.ComplaintResolved,
                "Статус вашей жалобы обновлён",
                $"{resolutionText}{(note.Length > 0 ? " " + note : string.Empty)}",
                new { complaintId = complaint.Id }, cancellationToken);

            // Notify the reported side (a sanction gets its own notification type).
            if (sanction?.ActionType is not null && sanctionedUserId is { } notifiedUser)
            {
                var until = sanction.IsTemporary
                    ? $" до {now.AddDays(ModerationRules.NormalizeBlockDays(request.BlockDurationDays)):dd.MM.yyyy}"
                    : string.Empty;
                await _notifications.NotifyAsync(notifiedUser, NotificationType.ModerationAction,
                    "Действие модерации",
                    $"{TranslateResolution(request.Resolution)}{until}. {reason}",
                    new { complaintId = complaint.Id }, cancellationToken);
            }
            else if (complaint.TargetUserId is { } reportedUserId)
            {
                await _notifications.NotifyAsync(reportedUserId, NotificationType.ComplaintResolved,
                    "Жалоба рассмотрена",
                    "Жалоба на вас рассмотрена модератором.", new { complaintId = complaint.Id },
                    cancellationToken);
            }

            await _audit.LogAsync("complaint.resolve", "Complaint", complaint.Id,
                JsonSerializer.Serialize(new
                {
                    status = complaint.Status.ToString(),
                    resolution = complaint.Resolution.ToString(),
                    blockDurationDays = sanction?.IsTemporary == true
                        ? ModerationRules.NormalizeBlockDays(request.BlockDurationDays)
                        : (int?)null,
                    note
                }, AuditJson), cancellationToken);

            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        return await GetDetailAsync(complaintId, cancellationToken);
    }

    private async Task CancelGameAsync(Guid gameId, Guid actorId, string reason, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var game = await _db.Games.FirstOrDefaultAsync(g => g.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        if (game.Status == GameStatus.Cancelled)
        {
            throw AppExceptions.Conflict("Игра уже отменена.");
        }

        if (game.Status == GameStatus.Completed)
        {
            throw AppExceptions.Conflict("Нельзя отменить завершённую игру.");
        }

        game.Status = GameStatus.Cancelled;
        game.CancelledAt = now;
        game.CancelReason = reason;
        game.CancelledByUserId = actorId;
        game.UpdatedAt = now;

        _db.GameHistory.Add(new GameHistory
        {
            GameId = game.Id,
            ChangeType = GameChangeType.Cancelled,
            Description = $"Игра отменена модератором по жалобе: {reason}",
            ChangedByUserId = actorId,
            CreatedAt = now
        });

        var recipients = await _db.GameParticipants.AsNoTracking()
            .Where(p => p.GameId == game.Id
                        && (p.Status == ParticipantStatus.Main || p.Status == ParticipantStatus.Waitlist))
            .Select(p => p.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (game.OrganizerId != actorId && !recipients.Contains(game.OrganizerId))
        {
            recipients.Add(game.OrganizerId);
        }

        await _notifications.NotifyManyAsync(recipients, NotificationType.GameCancelled,
            "Игра отменена", $"Игра «{game.Name}» отменена модератором. {reason}",
            new { gameId = game.Id }, cancellationToken);
    }

    private static string TranslateResolution(ModerationResolution resolution) => resolution switch
    {
        ModerationResolution.Warning => "предупреждение",
        ModerationResolution.Restriction => "ограничение",
        ModerationResolution.TemporaryBlock => "временная блокировка",
        ModerationResolution.PermanentBlock => "постоянная блокировка",
        ModerationResolution.GameCancelled => "игра отменена",
        _ => "решение принято"
    };
}
