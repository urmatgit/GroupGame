using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Blacklist;
using GroupGame.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Api.Endpoints.Blacklist;

/// <summary>
/// Personal blacklist of the authenticated organizer (docs/API.md §blacklist) and the staff-wide
/// journal of all personal block entries (admin panel «Блокировки», ТЗ §18).
/// </summary>
public sealed class BlacklistEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var blacklist = app.MapApiGroup("blacklist", "Blacklist")
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser);

        blacklist.MapGet("", async (ICurrentUser currentUser, BlacklistService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAsync(currentUser.RequireUserId(), cancellationToken)));

        blacklist.MapPost("", async (CreateBlacklistEntryRequest request, ICurrentUser currentUser,
                BlacklistService service, CancellationToken cancellationToken) =>
        {
            var created = await service.AddAsync(currentUser.RequireUserId(), request, cancellationToken);
            return Results.Created($"/api/blacklist/{created.Id}", created);
        });

        blacklist.MapDelete("/{id:guid}", async (Guid id, ICurrentUser currentUser, BlacklistService service,
                CancellationToken cancellationToken) =>
        {
            await service.RemoveAsync(currentUser.RequireUserId(), id, cancellationToken);
            return Results.NoContent();
        });

        MapAdminEndpoints(app);
    }

    /// <summary>Read-only journal for Moderator/Administrator plus the ability to lift a block.</summary>
    private static void MapAdminEndpoints(IEndpointRouteBuilder app)
    {
        var admin = app.MapApiGroup("admin/blacklist", "Админ: блокировки")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        admin.MapGet("", async (int? page, int? pageSize, string? search, Guid? organizerId, Guid? blockedUserId,
                GroupGameDbContext db, CancellationToken cancellationToken) =>
        {
            var paging = PageQuery.Of(page, pageSize);
            var query = db.BlacklistEntries.AsNoTracking().AsQueryable();

            if (organizerId is { } owner) query = query.Where(entry => entry.OwnerUserId == owner);
            if (blockedUserId is { } blocked) query = query.Where(entry => entry.BlockedUserId == blocked);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = $"%{search.Trim()}%";
                query = query.Where(entry =>
                    EF.Functions.ILike(entry.BlockedUser.Email, pattern) ||
                    EF.Functions.ILike(entry.BlockedUser.FirstName, pattern) ||
                    EF.Functions.ILike(entry.BlockedUser.LastName, pattern) ||
                    EF.Functions.ILike(entry.OwnerUser.Email, pattern) ||
                    EF.Functions.ILike(entry.OwnerUser.FirstName, pattern) ||
                    EF.Functions.ILike(entry.OwnerUser.LastName, pattern));
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(entry => entry.CreatedAt)
                .Skip(paging.Skip)
                .Take(paging.PageSize)
                .Select(entry => new AdminBlacklistEntryDto(
                    entry.Id,
                    entry.OwnerUserId,
                    entry.OwnerUser.FirstName + " " + entry.OwnerUser.LastName,
                    entry.OwnerUser.Email,
                    entry.BlockedUserId,
                    entry.BlockedUser.FirstName + " " + entry.BlockedUser.LastName,
                    entry.BlockedUser.Email,
                    entry.Reason,
                    entry.CreatedAt))
                .ToListAsync(cancellationToken);

            return Results.Ok(PagedResult<AdminBlacklistEntryDto>.Create(items, total, paging));
        });

        admin.MapDelete("/{id:guid}", async (Guid id, ICurrentUser currentUser, IAuditLogger audit,
                GroupGameDbContext db, CancellationToken cancellationToken) =>
        {
            var entry = await db.BlacklistEntries.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
            if (entry is null) return Results.NotFound();

            db.BlacklistEntries.Remove(entry);
            await db.SaveChangesAsync(cancellationToken);
            await audit.LogAsync("admin.blacklist.remove", "BlacklistEntry", id,
                $"{{\"ownerUserId\":\"{entry.OwnerUserId}\",\"blockedUserId\":\"{entry.BlockedUserId}\"}}",
                cancellationToken);
            return Results.NoContent();
        });
    }
}

/// <summary>Row of the staff blacklist journal.</summary>
public sealed record AdminBlacklistEntryDto(
    Guid Id,
    Guid OwnerUserId,
    string OwnerName,
    string OwnerEmail,
    Guid BlockedUserId,
    string BlockedName,
    string BlockedEmail,
    string? Reason,
    DateTimeOffset CreatedAt);
