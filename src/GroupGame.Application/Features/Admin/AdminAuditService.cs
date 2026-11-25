using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>Read-only AuditLog browser for the admin panel (ТЗ §18): filters + pagination, newest first.</summary>
public sealed class AdminAuditService
{
    private readonly IAppDbContext _db;

    public AdminAuditService(IAppDbContext db) => _db = db;

    public async Task<PagedResult<AuditLogDto>> GetAsync(PageQuery page, Guid? actorUserId, string? entityType,
        string? action, Guid? entityId, DateTimeOffset? from, DateTimeOffset? to,
        CancellationToken cancellationToken = default)
    {
        var query = _db.AuditLogs.AsNoTracking();
        if (actorUserId is not null) query = query.Where(a => a.ActorUserId == actorUserId);
        if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(a => a.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(action))
        {
            var lowered = action.Trim().ToLowerInvariant();
            query = query.Where(a => EF.Functions.ILike(a.Action, $"%{lowered}%"));
        }

        if (entityId is not null) query = query.Where(a => a.EntityId == entityId);
        if (from is not null) query = query.Where(a => a.CreatedAt >= from);
        if (to is not null) query = query.Where(a => a.CreatedAt <= to);

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        var actorIds = rows.Where(r => r.ActorUserId is not null)
            .Select(r => r.ActorUserId!.Value)
            .Distinct()
            .ToArray();
        var actorNames = actorIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await _db.Users.AsNoTracking()
                .Where(u => actorIds.Contains(u.Id))
                .Select(u => new { u.Id, Name = u.FirstName + " " + u.LastName })
                .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);

        var items = rows.Select(row => new AuditLogDto(row.Id, row.ActorUserId,
            row.ActorUserId is null ? null : actorNames.GetValueOrDefault(row.ActorUserId.Value),
            row.ActorRole, row.Action, row.EntityType, row.EntityId, row.DetailsJson, row.IpAddress,
            row.CreatedAt)).ToList();

        return PagedResult<AuditLogDto>.Create(items, total, page);
    }
}
