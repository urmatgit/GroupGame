using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Complaints;

/// <summary>
/// Общие чтения жалоб для запросов и команд (карточка модерации с контекстом).
/// Вынесены отдельно, чтобы карточка после решения возвращала ровно тот же контракт, что и GET.
/// </summary>
internal static class ComplaintReads
{
    public static async Task<AdminComplaintDetailDto> GetDetailAsync(IAppDbContext db, Guid complaintId,
        CancellationToken cancellationToken)
    {
        var complaint = await db.Complaints.AsNoTracking()
            .Where(item => item.Id == complaintId)
            .Select(ComplaintMappings.ToDto)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw AppExceptions.NotFound("Жалоба не найдена.");

        ComplaintUserBriefDto? targetUser = null;
        if (complaint.TargetUserId is not null)
        {
            targetUser = await db.Users.AsNoTracking()
                .Where(user => user.Id == complaint.TargetUserId)
                .Select(user => new ComplaintUserBriefDto(user.Id, user.FirstName + " " + user.LastName,
                    user.PhotoUrl, user.Status,
                    db.Ratings.Where(rating => rating.ToUserId == user.Id && rating.IsVisible)
                        .Select(rating => (double?)rating.Score).Average(),
                    db.Ratings.Count(rating => rating.ToUserId == user.Id && rating.IsVisible)))
                .FirstOrDefaultAsync(cancellationToken);
        }

        ComplaintGameBriefDto? targetGame = null;
        if (complaint.TargetGameId is not null)
        {
            targetGame = await db.Games.AsNoTracking()
                .Where(game => game.Id == complaint.TargetGameId)
                .Select(game => new ComplaintGameBriefDto(game.Id, game.Name, game.Status,
                    game.StartDateTimeUtc, game.OrganizerId,
                    game.Organizer.FirstName + " " + game.Organizer.LastName,
                    game.City == null ? null : game.City.Name,
                    game.Venue == null ? null : game.Venue.Name))
                .FirstOrDefaultAsync(cancellationToken);
        }

        var statsQuery = db.Complaints.AsNoTracking().Where(item => item.Id != complaintId);
        statsQuery = complaint.TargetUserId is not null
            ? statsQuery.Where(item => item.TargetUserId == complaint.TargetUserId)
            : complaint.TargetGameId is not null
                ? statsQuery.Where(item => item.TargetGameId == complaint.TargetGameId)
                : statsQuery.Where(_ => false);

        var stats = new ComplaintTargetStatsDto(
            await statsQuery.CountAsync(cancellationToken),
            await statsQuery.CountAsync(item => item.Status == ComplaintStatus.New
                                                || item.Status == ComplaintStatus.InReview,
                cancellationToken),
            await statsQuery.CountAsync(item => item.Status == ComplaintStatus.Resolved, cancellationToken));

        var actions = await GetModerationActionsForTargetAsync(db, complaint.TargetUserId,
            complaint.TargetGameId, cancellationToken);

        return new AdminComplaintDetailDto(complaint, targetUser, targetGame, stats, actions);
    }

    public static async Task<ComplaintDto> GetForReporterAsync(IAppDbContext db, Guid complaintId,
        Guid reporterUserId, CancellationToken cancellationToken)
    {
        var dto = await db.Complaints.AsNoTracking()
            .Where(item => item.Id == complaintId && item.ReporterUserId == reporterUserId)
            .Select(ComplaintMappings.ToDto)
            .FirstOrDefaultAsync(cancellationToken);

        return dto ?? throw AppExceptions.NotFound("Жалоба не найдена.");
    }

    private static async Task<IReadOnlyList<ComplaintModerationActionDto>> GetModerationActionsForTargetAsync(
        IAppDbContext db, Guid? targetUserId, Guid? targetGameId, CancellationToken cancellationToken)
    {
        var query = db.ModerationActions.AsNoTracking();
        query = targetUserId is not null
            ? query.Where(action => action.UserId == targetUserId)
            : targetGameId is not null
                ? query.Where(action => action.ComplaintId != null
                                        && db.Complaints.Any(complaint =>
                                            complaint.Id == action.ComplaintId
                                            && complaint.TargetGameId == targetGameId))
                : query.Where(_ => false);

        return await query
            .OrderByDescending(action => action.CreatedAt)
            .Take(50)
            .Select(action => new ComplaintModerationActionDto(action.Id, action.UserId,
                action.User.FirstName + " " + action.User.LastName, action.Type, action.Reason,
                action.ComplaintId, action.StartsAt, action.EndsAt, action.IsActive, action.CreatedAt,
                action.CreatedByUserId))
            .ToListAsync(cancellationToken);
    }
}
