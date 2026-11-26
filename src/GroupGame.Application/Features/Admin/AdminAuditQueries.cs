using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>Журнал действий администраторов и модераторов с фильтрами и пагинацией (ТЗ §18).</summary>
public sealed record GetAdminAuditQuery(int? Page, int? PageSize, Guid? ActorUserId, string? EntityType,
    string? Action, Guid? EntityId, DateTimeOffset? From, DateTimeOffset? To)
    : IQuery<PagedResult<AuditLogDto>>;

public sealed class GetAdminAuditQueryHandler : IQueryHandler<GetAdminAuditQuery, PagedResult<AuditLogDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminAuditQueryHandler(IAppDbContext db) => _db = db;

    public async Task<PagedResult<AuditLogDto>> HandleAsync(GetAdminAuditQuery query,
        CancellationToken cancellationToken)
    {
        var page = PageQuery.Of(query.Page, query.PageSize);
        var audit = _db.AuditLogs.AsNoTracking();
        if (query.ActorUserId is { } actorUserId) audit = audit.Where(entry => entry.ActorUserId == actorUserId);
        if (!string.IsNullOrWhiteSpace(query.EntityType))
            audit = audit.Where(entry => entry.EntityType == query.EntityType);
        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var pattern = $"%{query.Action.Trim()}%";
            audit = audit.Where(entry => EF.Functions.ILike(entry.Action, pattern));
        }

        if (query.EntityId is { } entityId) audit = audit.Where(entry => entry.EntityId == entityId);
        if (query.From is { } from) audit = audit.Where(entry => entry.CreatedAt >= from);
        if (query.To is { } to) audit = audit.Where(entry => entry.CreatedAt <= to);

        var total = await audit.CountAsync(cancellationToken);
        var rows = await audit
            .OrderByDescending(entry => entry.CreatedAt)
            .ThenByDescending(entry => entry.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        var actorIds = rows.Where(row => row.ActorUserId is not null)
            .Select(row => row.ActorUserId!.Value)
            .Distinct()
            .ToArray();
        var actorNames = actorIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await _db.Users.AsNoTracking()
                .Where(user => actorIds.Contains(user.Id))
                .Select(user => new { user.Id, Name = user.FirstName + " " + user.LastName })
                .ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);

        var items = rows.Select(row => new AuditLogDto(row.Id, row.ActorUserId,
            row.ActorUserId is null ? null : actorNames.GetValueOrDefault(row.ActorUserId.Value),
            row.ActorRole, row.Action, row.EntityType, row.EntityId, row.DetailsJson, row.IpAddress,
            row.CreatedAt)).ToList();

        return PagedResult<AuditLogDto>.Create(items, total, page);
    }
}
