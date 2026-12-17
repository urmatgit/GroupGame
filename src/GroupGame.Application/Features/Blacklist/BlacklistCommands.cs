using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Blacklist;

/// <summary>Добавить пользователя в личный чёрный список (нельзя себя, дубликат → 409).</summary>
public sealed record AddBlacklistEntryCommand(Guid BlockedUserId, string? Reason)
    : ICommand<BlacklistEntryDto>;

/// <summary>Снять личную блокировку (только владелец записи).</summary>
public sealed record RemoveBlacklistEntryCommand(Guid EntryId) : ICommand;

/// <summary>Снять блокировку в админ-панели (модератор), действие журналируется в AuditLog.</summary>
public sealed record RemoveAdminBlacklistEntryCommand(Guid EntryId) : ICommand;

public sealed class AddBlacklistEntryCommandHandler
    : ICommandHandler<AddBlacklistEntryCommand, BlacklistEntryDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public AddBlacklistEntryCommandHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<BlacklistEntryDto> HandleAsync(AddBlacklistEntryCommand command,
        CancellationToken cancellationToken)
    {
        var ownerUserId = _currentUser.RequireUserId();

        if (command.BlockedUserId == Guid.Empty)
        {
            throw AppExceptions.Validation("Поле blockedUserId обязательно.");
        }

        if (command.BlockedUserId == ownerUserId)
        {
            throw AppExceptions.Validation("Нельзя добавить себя в чёрный список.");
        }

        var blocked = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(user => user.Id == command.BlockedUserId, cancellationToken)
            ?? throw AppExceptions.NotFound("Пользователь не найден.");

        var duplicate = await _db.BlacklistEntries
            .FirstOrDefaultAsync(entry => entry.OwnerUserId == ownerUserId
                                          && entry.BlockedUserId == command.BlockedUserId, cancellationToken);
        if (duplicate is not null)
        {
            throw AppExceptions.Conflict("Пользователь уже находится в чёрном списке.");
        }

        var reason = (command.Reason ?? string.Empty).Trim();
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
}

public sealed class RemoveBlacklistEntryCommandHandler : ICommandHandler<RemoveBlacklistEntryCommand>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public RemoveBlacklistEntryCommandHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task HandleAsync(RemoveBlacklistEntryCommand command, CancellationToken cancellationToken)
    {
        var ownerUserId = _currentUser.RequireUserId();
        var entry = await _db.BlacklistEntries
            .FirstOrDefaultAsync(item => item.Id == command.EntryId && item.OwnerUserId == ownerUserId,
                cancellationToken)
            ?? throw AppExceptions.NotFound("Запись чёрного списка не найдена.");

        _db.BlacklistEntries.Remove(entry);
        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class RemoveAdminBlacklistEntryCommandHandler
    : ICommandHandler<RemoveAdminBlacklistEntryCommand>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;

    public RemoveAdminBlacklistEntryCommandHandler(IAppDbContext db, IAuditLogger audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task HandleAsync(RemoveAdminBlacklistEntryCommand command,
        CancellationToken cancellationToken)
    {
        var entry = await _db.BlacklistEntries
            .FirstOrDefaultAsync(item => item.Id == command.EntryId, cancellationToken)
            ?? throw AppExceptions.NotFound("Запись чёрного списка не найдена.");

        var details = $"{{\"ownerUserId\":\"{entry.OwnerUserId}\",\"blockedUserId\":\"{entry.BlockedUserId}\"}}";
        if (entry.IsAutomatic || entry.OwnerUserId is null)
        {
            var user = await _db.Users.FirstOrDefaultAsync(item => item.Id == entry.BlockedUserId, cancellationToken);
            if (user is not null)
            {
                user.IsBlacklisted = false;
                user.BlacklistedAt = null;
                user.BlacklistReason = null;
                user.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }
        _db.BlacklistEntries.Remove(entry);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("admin.blacklist.remove", "BlacklistEntry", command.EntryId, details,
            cancellationToken);
    }
}
