using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Blacklist;

/// <summary>Личный чёрный список текущего организатора.</summary>
public sealed record GetBlacklistQuery : IQuery<IReadOnlyList<BlacklistEntryDto>>;

/// <summary>Журнал всех личных блокировок для модераторов (поиск по владельцу и заблокированному).</summary>
public sealed record GetAdminBlacklistQuery(int? Page, int? PageSize, string? Search, Guid? OrganizerId,
    Guid? BlockedUserId) : IQuery<PagedResult<AdminBlacklistEntryDto>>;

public sealed class GetBlacklistQueryHandler
    : IQueryHandler<GetBlacklistQuery, IReadOnlyList<BlacklistEntryDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetBlacklistQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<BlacklistEntryDto>> HandleAsync(GetBlacklistQuery query,
        CancellationToken cancellationToken)
    {
        var ownerUserId = _currentUser.RequireUserId();
        return await _db.BlacklistEntries.AsNoTracking()
            .Where(entry => entry.OwnerUserId == ownerUserId)
            .OrderByDescending(entry => entry.CreatedAt)
            .Select(entry => new BlacklistEntryDto(entry.Id, entry.BlockedUserId,
                entry.BlockedUser.FirstName + " " + entry.BlockedUser.LastName, entry.BlockedUser.PhotoUrl,
                entry.Reason, entry.CreatedAt))
            .ToListAsync(cancellationToken);
    }
}

public sealed class GetAdminBlacklistQueryHandler
    : IQueryHandler<GetAdminBlacklistQuery, PagedResult<AdminBlacklistEntryDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminBlacklistQueryHandler(IAppDbContext db) => _db = db;

    public async Task<PagedResult<AdminBlacklistEntryDto>> HandleAsync(GetAdminBlacklistQuery query,
        CancellationToken cancellationToken)
    {
        var page = PageQuery.Of(query.Page, query.PageSize);
        var entries = _db.BlacklistEntries.AsNoTracking().AsQueryable();

        if (query.OrganizerId is { } ownerUserId) entries = entries.Where(entry => entry.OwnerUserId == ownerUserId);
        if (query.BlockedUserId is { } blockedUserId)
            entries = entries.Where(entry => entry.BlockedUserId == blockedUserId);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            entries = entries.Where(entry =>
                EF.Functions.ILike(entry.BlockedUser.Email, pattern) ||
                EF.Functions.ILike(entry.BlockedUser.FirstName, pattern) ||
                EF.Functions.ILike(entry.BlockedUser.LastName, pattern) ||
                (entry.OwnerUser != null &&
                 (EF.Functions.ILike(entry.OwnerUser.Email, pattern) ||
                  EF.Functions.ILike(entry.OwnerUser.FirstName, pattern) ||
                  EF.Functions.ILike(entry.OwnerUser.LastName, pattern))));
        }

        var total = await entries.CountAsync(cancellationToken);
        var items = await entries
            .OrderByDescending(entry => entry.CreatedAt)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(entry => new AdminBlacklistEntryDto(entry.Id, entry.OwnerUserId,
                entry.OwnerUser != null
                    ? entry.OwnerUser.FirstName + " " + entry.OwnerUser.LastName
                    : "Система",
                entry.OwnerUser != null ? entry.OwnerUser.Email : string.Empty,
                entry.BlockedUserId, entry.BlockedUser.FirstName + " " + entry.BlockedUser.LastName,
                entry.BlockedUser.Email, entry.Reason, entry.CreatedAt))
            .ToListAsync(cancellationToken);

        return PagedResult<AdminBlacklistEntryDto>.Create(items, total, page);
    }
}
