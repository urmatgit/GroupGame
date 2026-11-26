using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Complaints;

/// <summary>Подать жалобу на пользователя или игру (ТЗ §14).</summary>
public sealed record CreateComplaintCommand(ComplaintTargetType TargetType, Guid? TargetUserId,
    Guid? TargetGameId, ComplaintCategory Category, string? Description) : ICommand<ComplaintDto>;

/// <summary>
/// Решение по жалобе: статус + resolution (предупреждение/ограничение/блокировки/отмена игры).
/// Применяет санкцию, уведомляет стороны и пишет AuditLog в одной транзакции.
/// </summary>
public sealed record ResolveComplaintCommand(Guid ComplaintId, ComplaintStatus Status,
    ModerationResolution Resolution, string? ResolutionNote, int? BlockDurationDays)
    : ICommand<AdminComplaintDetailDto>;

public sealed class CreateComplaintCommandHandler : ICommandHandler<CreateComplaintCommand, ComplaintDto>
{
    private const int MinDescriptionLength = 10;
    private const int MaxDescriptionLength = 2000;

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public CreateComplaintCommandHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<ComplaintDto> HandleAsync(CreateComplaintCommand command,
        CancellationToken cancellationToken)
    {
        var reporterUserId = _currentUser.RequireUserId();
        var description = (command.Description ?? string.Empty).Trim();
        if (description.Length < MinDescriptionLength)
        {
            throw AppExceptions.Validation(
                $"Описание жалобы обязательно и должно содержать минимум {MinDescriptionLength} символов.");
        }

        if (description.Length > MaxDescriptionLength)
        {
            throw AppExceptions.Validation(
                $"Описание жалобы не должно превышать {MaxDescriptionLength} символов.");
        }

        Guid? targetUserId = null;
        Guid? targetGameId = null;
        switch (command.TargetType)
        {
            case ComplaintTargetType.User:
            {
                if (command.TargetUserId is null || command.TargetUserId == Guid.Empty)
                {
                    throw AppExceptions.Validation("Для жалобы на пользователя укажите targetUserId.");
                }

                if (command.TargetUserId == reporterUserId)
                {
                    throw AppExceptions.Validation("Нельзя пожаловаться на самого себя.");
                }

                if (!await _db.Users.AnyAsync(user => user.Id == command.TargetUserId, cancellationToken))
                {
                    throw AppExceptions.NotFound("Пользователь, на которого подаётся жалоба, не найден.");
                }

                targetUserId = command.TargetUserId;
                break;
            }
            case ComplaintTargetType.Game:
            {
                if (command.TargetGameId is null || command.TargetGameId == Guid.Empty)
                {
                    throw AppExceptions.Validation("Для жалобы на игру укажите targetGameId.");
                }

                var game = await _db.Games.AsNoTracking()
                    .Where(item => item.Id == command.TargetGameId)
                    .Select(item => new { item.Id, item.OrganizerId })
                    .FirstOrDefaultAsync(cancellationToken)
                    ?? throw AppExceptions.NotFound("Игра, на которую подаётся жалоба, не найдена.");

                if (game.OrganizerId == reporterUserId)
                {
                    throw AppExceptions.Validation("Нельзя пожаловаться на собственную игру.");
                }

                targetGameId = game.Id;
                break;
            }
            default:
                throw AppExceptions.Validation("targetType должен быть User или Game.");
        }

        var duplicate = await _db.Complaints.AnyAsync(complaint => complaint.ReporterUserId == reporterUserId
                                                                   && complaint.TargetType == command.TargetType
                                                                   && complaint.TargetUserId == targetUserId
                                                                   && complaint.TargetGameId == targetGameId
                                                                   && (complaint.Status == ComplaintStatus.New
                                                                       || complaint.Status
                                                                       == ComplaintStatus.InReview),
            cancellationToken);
        if (duplicate)
        {
            throw AppExceptions.Conflict("Жалоба на этот объект уже рассматривается.");
        }

        var complaint = new Complaint
        {
            ReporterUserId = reporterUserId,
            TargetType = command.TargetType,
            TargetUserId = targetUserId,
            TargetGameId = targetGameId,
            Category = command.Category,
            Description = description,
            Status = ComplaintStatus.New,
            Resolution = ModerationResolution.None
        };

        _db.Complaints.Add(complaint);
        await _db.SaveChangesAsync(cancellationToken);

        return await ComplaintReads.GetForReporterAsync(_db, complaint.Id, reporterUserId, cancellationToken);
    }
}

public sealed class ResolveComplaintCommandHandler
    : ICommandHandler<ResolveComplaintCommand, AdminComplaintDetailDto>
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly INotificationService _notifications;
    private readonly IUnitOfWork _unitOfWork;

    public ResolveComplaintCommandHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IAuditLogger audit, INotificationService notifications, IUnitOfWork unitOfWork)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _audit = audit;
        _notifications = notifications;
        _unitOfWork = unitOfWork;
    }

    public async Task<AdminComplaintDetailDto> HandleAsync(ResolveComplaintCommand command,
        CancellationToken cancellationToken)
    {
        var actorRoles = _currentUser.Roles;
        var actorId = _currentUser.RequireUserId();

        if (command.Status is not (ComplaintStatus.InReview or ComplaintStatus.Resolved
            or ComplaintStatus.Rejected))
        {
            throw AppExceptions.Validation("status должен быть InReview, Resolved или Rejected.");
        }

        var complaint = await _db.Complaints
                            .FirstOrDefaultAsync(item => item.Id == command.ComplaintId, cancellationToken)
                        ?? throw AppExceptions.NotFound("Жалоба не найдена.");

        if (ModerationRules.IsFinalStatus(complaint.Status))
        {
            throw AppExceptions.Conflict("Жалоба уже закрыта: повторное решение запрещено.");
        }

        if (!ModerationRules.IsValidTransition(complaint.Status, command.Status))
        {
            throw AppExceptions.Conflict(
                $"Недопустимый переход статуса жалобы: {complaint.Status} → {command.Status}.");
        }

        if (!ModerationRules.IsResolutionConsistent(command.Status, command.Resolution))
        {
            throw AppExceptions.Validation(
                "Для статуса Rejected решение (resolution) должно быть None; для Resolved укажите решение.");
        }

        if (!ModerationRules.CanApply(actorRoles, command.Resolution))
        {
            throw AppExceptions.Forbidden(
                "Недостаточно прав для этого решения: постоянная блокировка доступна только администратору.");
        }

        if (ModerationRules.RequiresTargetUser(command.Resolution) && complaint.TargetUserId is null)
        {
            throw AppExceptions.Validation(
                "Решение-санкция применимо только к жалобе на пользователя (targetType=User).");
        }

        if (ModerationRules.RequiresTargetGame(command.Resolution) && complaint.TargetGameId is null)
        {
            throw AppExceptions.Validation(
                "Решение GameCancelled применимо только к жалобе на игру (targetType=Game).");
        }

        var now = _clock.UtcNow;
        var note = (command.ResolutionNote ?? string.Empty).Trim();
        if (note.Length > 2000) note = note[..2000];
        var reason = note.Length > 0 ? note : complaint.Description;

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var sanction = ModerationRules.GetSanctionPlan(command.Resolution);
            Guid? sanctionedUserId = null;

            if (sanction?.ActionType is not null && complaint.TargetUserId is { } targetUserId)
            {
                var target = await _db.Users
                                 .FirstOrDefaultAsync(user => user.Id == targetUserId, cancellationToken)
                             ?? throw AppExceptions.NotFound(
                                 "Пользователь, на которого подана жалоба, не найден.");

                _db.ModerationActions.Add(new ModerationAction
                {
                    UserId = target.Id,
                    Type = sanction.ActionType.Value,
                    Reason = reason,
                    ComplaintId = complaint.Id,
                    CreatedByUserId = actorId,
                    StartsAt = now,
                    EndsAt = sanction.IsTemporary
                        ? now.AddDays(ModerationRules.NormalizeBlockDays(command.BlockDurationDays))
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

            if (command.Resolution == ModerationResolution.GameCancelled)
            {
                await CancelGameAsync(complaint.TargetGameId!.Value, actorId, reason, now, cancellationToken);
            }

            complaint.Status = command.Status;
            complaint.Resolution = command.Resolution;
            complaint.ResolutionNote = note.Length == 0 ? null : note;
            if (ModerationRules.IsFinalStatus(command.Status))
            {
                complaint.ResolvedByUserId = actorId;
                complaint.ResolvedAt = now;
            }

            // Notify the reporter about the outcome (in-app mandatory, push respects preferences).
            var resolutionText = command.Status == ComplaintStatus.Rejected
                ? "Жалоба отклонена."
                : $"Решение: {TranslateResolution(command.Resolution)}.";
            await _notifications.NotifyAsync(complaint.ReporterUserId, NotificationType.ComplaintResolved,
                "Статус вашей жалобы обновлён",
                $"{resolutionText}{(note.Length > 0 ? " " + note : string.Empty)}",
                new { complaintId = complaint.Id }, cancellationToken);

            // Notify the reported side (a sanction gets its own notification type).
            if (sanction?.ActionType is not null && sanctionedUserId is { } notifiedUser)
            {
                var until = sanction.IsTemporary
                    ? $" до {now.AddDays(ModerationRules.NormalizeBlockDays(command.BlockDurationDays)):dd.MM.yyyy}"
                    : string.Empty;
                await _notifications.NotifyAsync(notifiedUser, NotificationType.ModerationAction,
                    "Действие модерации",
                    $"{TranslateResolution(command.Resolution)}{until}. {reason}",
                    new { complaintId = complaint.Id }, cancellationToken);
            }
            else if (complaint.TargetUserId is { } reportedUserId)
            {
                await _notifications.NotifyAsync(reportedUserId, NotificationType.ComplaintResolved,
                    "Жалоба рассмотрена", "Жалоба на вас рассмотрена модератором.",
                    new { complaintId = complaint.Id }, cancellationToken);
            }

            await _audit.LogAsync("complaint.resolve", "Complaint", complaint.Id,
                JsonSerializer.Serialize(new
                {
                    status = complaint.Status.ToString(),
                    resolution = complaint.Resolution.ToString(),
                    blockDurationDays = sanction?.IsTemporary == true
                        ? ModerationRules.NormalizeBlockDays(command.BlockDurationDays)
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

        return await ComplaintReads.GetDetailAsync(_db, command.ComplaintId, cancellationToken);
    }

    private async Task CancelGameAsync(Guid gameId, Guid actorId, string reason, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var game = await _db.Games.FirstOrDefaultAsync(item => item.Id == gameId, cancellationToken)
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
            .Where(participant => participant.GameId == game.Id
                                  && (participant.Status == ParticipantStatus.Main
                                      || participant.Status == ParticipantStatus.Waitlist))
            .Select(participant => participant.UserId)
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
