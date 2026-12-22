using System.Text.Json;
using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Identity;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin.Users;

/// <summary>Смена статуса аккаунта (Active/Suspended/Blocked) модератором или администратором.</summary>
public sealed record ChangeUserStatusCommand(Guid UserId, AccountStatus Status, string? Reason)
    : ICommand<AdminUserDetailsDto>;

/// <summary>Ручное подтверждение email модератором или администратором.</summary>
public sealed record ConfirmUserEmailCommand(Guid UserId) : ICommand<AdminUserDetailsDto>;

/// <summary>Смена ролей пользователя (только Administrator).</summary>
public sealed record ChangeUserRolesCommand(Guid UserId, IReadOnlyList<string> Roles)
    : ICommand<AdminUserRolesDto>;

public sealed class ChangeUserStatusCommandHandler : ICommandHandler<ChangeUserStatusCommand, AdminUserDetailsDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly IValidator<ChangeUserStatusCommand> _validator;

    public ChangeUserStatusCommandHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IAuditLogger audit, IValidator<ChangeUserStatusCommand> validator)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _audit = audit;
        _validator = validator;
    }

    public async Task<AdminUserDetailsDto> HandleAsync(ChangeUserStatusCommand command,
        CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var requesterId = _currentUser.RequireUserId();
        var requesterIsAdministrator = _currentUser.IsInRole(SystemRoles.Administrator);

        if (command.UserId == requesterId)
            throw AppExceptions.Conflict("Нельзя изменить статус собственного аккаунта.");

        var user = await _db.Users.FirstOrDefaultAsync(entity => entity.Id == command.UserId, cancellationToken)
            ?? throw AppExceptions.NotFound("Пользователь не найден.");

        if (user.Status == AccountStatus.Deleted)
            throw AppExceptions.Conflict("Аккаунт удалён и не может быть изменён.");

        var targetRoles = await AdminUserReader.LoadRolesAsync(_db, command.UserId, cancellationToken);
        if (!requesterIsAdministrator
            && targetRoles.Any(role => role is SystemRoles.Moderator or SystemRoles.Administrator))
        {
            throw AppExceptions.Forbidden(
                "Только администратор может управлять модераторами и администраторами.");
        }

        var from = user.Status;
        var now = _clock.UtcNow;

        user.Status = command.Status;
        user.UpdatedAt = now;

        if (command.Status != AccountStatus.Active)
        {
            await _db.UserSessions
                .Where(session => session.UserId == command.UserId && session.RevokedAt == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(session => session.RevokedAt, now)
                    .SetProperty(session => session.RevocationReason, "admin_status_change"),
                    cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("admin.user.status_changed", "User", command.UserId,
            JsonSerializer.Serialize(new
            {
                from = from.ToString(),
                to = command.Status.ToString(),
                command.Reason
            }), cancellationToken);

        return await AdminUserReader.ReadDetailsAsync(_db, _clock, command.UserId, cancellationToken);
    }
}

public sealed class ConfirmUserEmailCommandHandler
    : ICommandHandler<ConfirmUserEmailCommand, AdminUserDetailsDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;

    public ConfirmUserEmailCommandHandler(IAppDbContext db, IClock clock, IAuditLogger audit)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
    }

    public async Task<AdminUserDetailsDto> HandleAsync(ConfirmUserEmailCommand command,
        CancellationToken cancellationToken)
    {
        var user = await _db.Users.FirstOrDefaultAsync(entity => entity.Id == command.UserId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Пользователь не найден.");
        if (user.Status == AccountStatus.Deleted)
            throw AppExceptions.Conflict("Аккаунт удалён и не может быть изменён.");

        if (user.EmailConfirmedAt is null)
        {
            user.EmailConfirmedAt = _clock.UtcNow;
            user.UpdatedAt = _clock.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
            await _audit.LogAsync("admin.user.email_confirmed", "User", user.Id,
                JsonSerializer.Serialize(new { email = user.Email }), cancellationToken);
        }

        return await AdminUserReader.ReadDetailsAsync(_db, _clock, command.UserId, cancellationToken);
    }
}

/// <summary>Ручное подтверждение телефона модератором или администратором.</summary>
public sealed record ConfirmUserPhoneCommand(Guid UserId) : ICommand<AdminUserDetailsDto>;

public sealed class ConfirmUserPhoneCommandHandler
    : ICommandHandler<ConfirmUserPhoneCommand, AdminUserDetailsDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;

    public ConfirmUserPhoneCommandHandler(IAppDbContext db, IClock clock, IAuditLogger audit)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
    }

    public async Task<AdminUserDetailsDto> HandleAsync(ConfirmUserPhoneCommand command,
        CancellationToken cancellationToken)
    {
        var user = await _db.Users.FirstOrDefaultAsync(entity => entity.Id == command.UserId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Пользователь не найден.");
        if (user.Status == AccountStatus.Deleted)
            throw AppExceptions.Conflict("Аккаунт удалён и не может быть изменён.");
        if (string.IsNullOrWhiteSpace(user.PhoneNumber))
            throw AppExceptions.Validation("У пользователя не указан телефон.");

        if (user.PhoneConfirmedAt is null)
        {
            user.PhoneConfirmedAt = _clock.UtcNow;
            user.UpdatedAt = _clock.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
            await _audit.LogAsync("admin.user.phone_confirmed", "User", user.Id,
                JsonSerializer.Serialize(new { phone = user.PhoneNumber }), cancellationToken);
        }

        return await AdminUserReader.ReadDetailsAsync(_db, _clock, command.UserId, cancellationToken);
    }
}

public sealed class ChangeUserRolesCommandHandler : ICommandHandler<ChangeUserRolesCommand, AdminUserRolesDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly IValidator<ChangeUserRolesCommand> _validator;

    public ChangeUserRolesCommandHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IAuditLogger audit, IValidator<ChangeUserRolesCommand> validator)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _audit = audit;
        _validator = validator;
    }

    public async Task<AdminUserRolesDto> HandleAsync(ChangeUserRolesCommand command,
        CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        if (!_currentUser.IsInRole(SystemRoles.Administrator))
            throw AppExceptions.Forbidden("Только администратор может изменять роли пользователей.");

        var requesterId = _currentUser.RequireUserId();
        if (command.UserId == requesterId)
            throw AppExceptions.Conflict("Нельзя изменить роли собственного аккаунта.");

        var user = await _db.Users.FirstOrDefaultAsync(entity => entity.Id == command.UserId, cancellationToken)
            ?? throw AppExceptions.NotFound("Пользователь не найден.");

        if (user.Status == AccountStatus.Deleted)
            throw AppExceptions.Conflict("Аккаунт удалён и не может быть изменён.");

        var requestedRoles = command.Roles.Distinct(StringComparer.Ordinal).ToList();
        var roleEntities = await _db.Roles
            .Where(role => requestedRoles.Contains(role.Name))
            .ToListAsync(cancellationToken);

        if (roleEntities.Count != requestedRoles.Count)
        {
            var unknown = requestedRoles
                .Where(name => roleEntities.All(role => role.Name != name))
                .ToList();
            throw AppExceptions.Validation($"Неизвестная роль: {string.Join(", ", unknown)}.");
        }

        var previousRoles = await AdminUserReader.LoadRolesAsync(_db, command.UserId, cancellationToken);

        var existing = await _db.UserRoles
            .Where(link => link.UserId == command.UserId)
            .ToListAsync(cancellationToken);
        _db.UserRoles.RemoveRange(existing);

        foreach (var role in roleEntities)
        {
            _db.UserRoles.Add(new Domain.Entities.UserRole { UserId = command.UserId, RoleId = role.Id });
        }

        var now = _clock.UtcNow;
        await _db.UserSessions
            .Where(session => session.UserId == command.UserId && session.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(session => session.RevokedAt, now)
                .SetProperty(session => session.RevocationReason, "roles_changed"),
                cancellationToken);

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("admin.user.roles_changed", "User", command.UserId,
            JsonSerializer.Serialize(new
            {
                from = previousRoles.OrderBy(role => role).ToArray(),
                to = requestedRoles.OrderBy(role => role).ToArray()
            }), cancellationToken);

        return new AdminUserRolesDto(command.UserId,
            roleEntities.Select(role => role.Name).OrderBy(role => role).ToList());
    }
}
