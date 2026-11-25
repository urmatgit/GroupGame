using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Blacklist;

/// <summary>
/// Personal blacklist of an organizer (ТЗ §14, docs/API.md §«Посещаемость, оценки, blacklist, жалобы»).
/// A blocked user cannot join or enter the waitlist of the owner's games; the owner can lift the block.
/// Uniqueness of (OwnerUserId, BlockedUserId) is enforced by the handler and by a database index.
/// </summary>
public sealed class BlacklistService
{
    private readonly IAppDbContext _db;

    public BlacklistService(IAppDbContext db) => _db = db;

    public async Task<IReadOnlyList<BlacklistEntryDto>> GetAsync(Guid ownerUserId,
        CancellationToken cancellationToken = default) =>
        await _db.BlacklistEntries.AsNoTracking()
            .Where(b => b.OwnerUserId == ownerUserId)
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => new BlacklistEntryDto(b.Id, b.BlockedUserId,
                b.BlockedUser.FirstName + " " + b.BlockedUser.LastName, b.BlockedUser.PhotoUrl,
                b.Reason, b.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<BlacklistEntryDto> AddAsync(Guid ownerUserId, CreateBlacklistEntryRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.BlockedUserId == Guid.Empty)
        {
            throw AppExceptions.Validation("Поле blockedUserId обязательно.");
        }

        if (request.BlockedUserId == ownerUserId)
        {
            throw AppExceptions.Validation("Нельзя добавить себя в чёрный список.");
        }

        var blocked = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == request.BlockedUserId, cancellationToken)
            ?? throw AppExceptions.NotFound("Пользователь не найден.");

        var duplicate = await _db.BlacklistEntries
            .FirstOrDefaultAsync(b => b.OwnerUserId == ownerUserId && b.BlockedUserId == request.BlockedUserId,
                cancellationToken);
        if (duplicate is not null)
        {
            throw AppExceptions.Conflict("Пользователь уже находится в чёрном списке.");
        }

        var reason = (request.Reason ?? string.Empty).Trim();
        if (reason.Length > 500) reason = reason[..500];

        var entry = new BlacklistEntry
        {
            OwnerUserId = ownerUserId,
            BlockedUserId = blocked.Id,
            Reason = reason.Length == 0 ? null : reason
        };
        _db.BlacklistEntries.Add(entry);
        await _db.SaveChangesAsync(cancellationToken);

        return new BlacklistEntryDto(entry.Id, blocked.Id, blocked.DisplayName, blocked.PhotoUrl, entry.Reason,
            entry.CreatedAt);
    }

    public async Task RemoveAsync(Guid ownerUserId, Guid entryId, CancellationToken cancellationToken = default)
    {
        var entry = await _db.BlacklistEntries
            .FirstOrDefaultAsync(b => b.Id == entryId && b.OwnerUserId == ownerUserId, cancellationToken)
            ?? throw AppExceptions.NotFound("Запись чёрного списка не найдена.");

        _db.BlacklistEntries.Remove(entry);
        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed record BlacklistEntryDto(Guid Id, Guid BlockedUserId, string BlockedUserDisplayName,
    string? BlockedUserPhotoUrl, string? Reason, DateTimeOffset CreatedAt);

public sealed record CreateBlacklistEntryRequest(Guid BlockedUserId, string? Reason);
