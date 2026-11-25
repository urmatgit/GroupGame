using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Complaints;

/// <summary>
/// User-facing complaints (ТЗ §14): a user reports another user or a game; the reporter can follow the
/// status in «Мои жалобы». Moderation happens in <see cref="ComplaintModerationService"/>.
/// </summary>
public sealed class ComplaintService
{
    private const int MinDescriptionLength = 10;
    private const int MaxDescriptionLength = 2000;

    private readonly IAppDbContext _db;

    public ComplaintService(IAppDbContext db) => _db = db;

    public async Task<ComplaintDto> CreateAsync(Guid reporterUserId, CreateComplaintRequest request,
        CancellationToken cancellationToken = default)
    {
        var description = (request.Description ?? string.Empty).Trim();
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
        switch (request.TargetType)
        {
            case ComplaintTargetType.User:
            {
                if (request.TargetUserId is null || request.TargetUserId == Guid.Empty)
                {
                    throw AppExceptions.Validation("Для жалобы на пользователя укажите targetUserId.");
                }

                if (request.TargetUserId == reporterUserId)
                {
                    throw AppExceptions.Validation("Нельзя пожаловаться на самого себя.");
                }

                if (!await _db.Users.AnyAsync(u => u.Id == request.TargetUserId, cancellationToken))
                {
                    throw AppExceptions.NotFound("Пользователь, на которого подаётся жалоба, не найден.");
                }

                targetUserId = request.TargetUserId;
                break;
            }
            case ComplaintTargetType.Game:
            {
                if (request.TargetGameId is null || request.TargetGameId == Guid.Empty)
                {
                    throw AppExceptions.Validation("Для жалобы на игру укажите targetGameId.");
                }

                var game = await _db.Games.AsNoTracking()
                    .Where(g => g.Id == request.TargetGameId)
                    .Select(g => new { g.Id, g.OrganizerId })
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

        var duplicate = await _db.Complaints.AnyAsync(c => c.ReporterUserId == reporterUserId
                                                           && c.TargetType == request.TargetType
                                                           && c.TargetUserId == targetUserId
                                                           && c.TargetGameId == targetGameId
                                                           && (c.Status == ComplaintStatus.New
                                                               || c.Status == ComplaintStatus.InReview),
            cancellationToken);
        if (duplicate)
        {
            throw AppExceptions.Conflict("Жалоба на этот объект уже рассматривается.");
        }

        var complaint = new Complaint
        {
            ReporterUserId = reporterUserId,
            TargetType = request.TargetType,
            TargetUserId = targetUserId,
            TargetGameId = targetGameId,
            Category = request.Category,
            Description = description,
            Status = ComplaintStatus.New,
            Resolution = ModerationResolution.None
        };

        _db.Complaints.Add(complaint);
        await _db.SaveChangesAsync(cancellationToken);

        return await GetByIdForReporterAsync(reporterUserId, complaint.Id, cancellationToken);
    }

    public async Task<PagedResult<ComplaintDto>> GetMyAsync(Guid reporterUserId, PageQuery page,
        ComplaintStatus? status, CancellationToken cancellationToken = default)
    {
        var query = _db.Complaints.AsNoTracking().Where(c => c.ReporterUserId == reporterUserId);
        if (status is not null) query = query.Where(c => c.Status == status);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(ComplaintMappings.ToDto)
            .ToListAsync(cancellationToken);

        return PagedResult<ComplaintDto>.Create(items, total, page);
    }

    private async Task<ComplaintDto> GetByIdForReporterAsync(Guid reporterUserId, Guid complaintId,
        CancellationToken cancellationToken)
    {
        var dto = await _db.Complaints.AsNoTracking()
            .Where(c => c.Id == complaintId && c.ReporterUserId == reporterUserId)
            .Select(ComplaintMappings.ToDto)
            .FirstOrDefaultAsync(cancellationToken);

        return dto ?? throw AppExceptions.NotFound("Жалоба не найдена.");
    }
}
