using System.Text.Json;
using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Identity;
using GroupGame.Application.Features.Users;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin.Users;

/// <summary>
/// Administrator/moderation user management: filtered list, user card, account status and role changes.
/// Every privileged mutation writes an AuditLog entry (ТЗ §18/§21).
/// </summary>
public sealed class AdminUserService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IValidator<ChangeUserStatusRequest> _statusValidator;
    private readonly IValidator<ChangeUserRolesRequest> _rolesValidator;

    public AdminUserService(
        IAppDbContext db,
        IClock clock,
        IAuditLogger audit,
        ICurrentUser currentUser,
        IValidator<ChangeUserStatusRequest> statusValidator,
        IValidator<ChangeUserRolesRequest> rolesValidator)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
        _currentUser = currentUser;
        _statusValidator = statusValidator;
        _rolesValidator = rolesValidator;
    }

    // ------------------------------------------------------------------------ list

    public async Task<PagedResult<AdminUserListItemDto>> ListAsync(AdminUsersQuery query, PageQuery paging,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var source = _db.Users.AsNoTracking().AsQueryable();

        if (query.Status is { } status)
        {
            source = source.Where(u => u.Status == status);
        }
        else
        {
            source = source.Where(u => u.Status != AccountStatus.Deleted);
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            var role = query.Role.Trim();
            if (!SystemRoles.All.Contains(role))
                throw AppExceptions.Validation($"Неизвестная роль «{role}».");

            source = source.Where(u => u.Roles.Any(ur => ur.Role.Name == role));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            source = source.Where(u => EF.Functions.ILike(u.Email, $"%{term}%")
                                       || EF.Functions.ILike(u.FirstName, $"%{term}%")
                                       || EF.Functions.ILike(u.LastName, $"%{term}%")
                                       || (u.PhoneNumber != null && u.PhoneNumber.Contains(term)));
        }

        var total = await source.CountAsync(cancellationToken);
        if (total == 0) return PagedResult<AdminUserListItemDto>.Empty(paging);

        var rows = await source
            .OrderByDescending(u => u.CreatedAt)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.FirstName,
                u.LastName,
                u.Status,
                u.EmailConfirmedAt,
                u.CreatedAt,
                u.LastLoginAt,
                CityName = u.City != null ? u.City.Name : null
            })
            .ToListAsync(cancellationToken);

        var ids = rows.Select(r => r.Id).ToList();
        var roles = await _db.UserRoles.AsNoTracking()
            .Where(ur => ids.Contains(ur.UserId))
            .Select(ur => new { ur.UserId, Name = ur.Role.Name })
            .ToListAsync(cancellationToken);

        var plans = await _db.Subscriptions.AsNoTracking()
            .Where(s => ids.Contains(s.UserId)
                        && s.Status == SubscriptionStatus.Active
                        && s.CurrentPeriodEnd > now)
            .Select(s => new { s.UserId, s.Plan.Code })
            .ToListAsync(cancellationToken);

        // Aggregates for the list columns: played games and attendance rate.
        var played = await _db.GameParticipants.AsNoTracking()
            .Where(participant => ids.Contains(participant.UserId)
                                  && participant.Status == ParticipantStatus.Main)
            .GroupBy(participant => participant.UserId)
            .Select(group => new { UserId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var attendance = await _db.GameAttendances.AsNoTracking()
            .Where(record => ids.Contains(record.UserId))
            .GroupBy(record => record.UserId)
            .Select(group => new
            {
                UserId = group.Key,
                Attended = group.Count(record => record.Status == AttendanceStatus.Attended),
                NoShow = group.Count(record => record.Status == AttendanceStatus.NoShow)
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(row => new AdminUserListItemDto(
                row.Id,
                row.Email,
                row.FirstName,
                row.LastName,
                BuildDisplayName(row.FirstName, row.LastName),
                row.Status,
                roles.Where(r => r.UserId == row.Id).Select(r => r.Name).OrderBy(r => r).ToList(),
                row.EmailConfirmedAt is not null,
                row.CreatedAt,
                row.LastLoginAt,
                plans.FirstOrDefault(p => p.UserId == row.Id)?.Code,
                row.CityName,
                played.FirstOrDefault(p => p.UserId == row.Id)?.Count ?? 0,
                BuildAttendanceRate(attendance.FirstOrDefault(a => a.UserId == row.Id)?.Attended ?? 0,
                    attendance.FirstOrDefault(a => a.UserId == row.Id)?.NoShow ?? 0)))
            .ToList();

        return PagedResult<AdminUserListItemDto>.Create(items, total, paging);
    }

    private static double BuildAttendanceRate(int attended, int noShow)
    {
        var total = attended + noShow;
        return total == 0 ? 0 : Math.Round((double)attended / total, 2);
    }
    // ---------------------------------------------------------------------- details

    public async Task<AdminUserDetailsDto> GetDetailsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var user = await _db.Users.AsNoTracking()
            .Include(u => u.City)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw AppExceptions.NotFound("Пользователь не найден.");

        var roles = await LoadRolesAsync(userId, cancellationToken);
        var sports = await LoadSportsAsync(userId, cancellationToken);

        var subscription = await _db.Subscriptions.AsNoTracking()
            .Where(s => s.UserId == userId
                        && s.Status == SubscriptionStatus.Active
                        && s.CurrentPeriodEnd > now)
            .OrderByDescending(s => s.CurrentPeriodStart)
            .Select(s => new AdminSubscriptionInfoDto(
                s.Id,
                s.Plan.Code,
                s.Plan.Name,
                s.Status,
                s.CurrentPeriodStart,
                s.CurrentPeriodEnd,
                s.AutoRenew,
                s.Provider))
            .FirstOrDefaultAsync(cancellationToken);

        var attendance = await _db.GetAttendanceSummaryAsync(userId, cancellationToken);
        var rating = await _db.GetRatingSummaryAsync(userId, cancellationToken);

        var gamesOrganized = await _db.Games.AsNoTracking()
            .CountAsync(g => g.OrganizerId == userId, cancellationToken);
        var complaints = await _db.Complaints.AsNoTracking()
            .CountAsync(c => c.TargetUserId == userId, cancellationToken);

        var sessions = await _db.UserSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.RefreshTokenExpiresAt > now)
            .OrderByDescending(s => s.LastUsedAt)
            .Take(20)
            .Select(s => new AdminUserSessionDto(s.Id, s.CreatedAt, s.LastUsedAt, s.RefreshTokenExpiresAt,
                s.DeviceName, s.IpAddress, s.UserAgent))
            .ToListAsync(cancellationToken);

        var stats = new AdminUserStatsDto(
            gamesOrganized,
            attendance.Played,
            attendance.Attended,
            attendance.NoShow,
            attendance.Excused,
            attendance.AttendanceRate,
            rating.Rating,
            rating.RatingCount,
            complaints);

        return new AdminUserDetailsDto(
            user.Id,
            user.Email,
            user.FirstName,
            user.LastName,
            BuildDisplayName(user.FirstName, user.LastName),
            user.PhotoUrl,
            user.PhoneNumber,
            user.CityId,
            user.City?.Name,
            user.PreferredLanguage,
            user.Status,
            user.IsEmailConfirmed,
            user.CreatedAt,
            user.LastLoginAt,
            user.DeletedAt,
            roles,
            sports,
            subscription,
            stats,
            sessions);
    }

    // ---------------------------------------------------------------- status change

    public async Task<AdminUserDetailsDto> ChangeStatusAsync(Guid targetUserId, ChangeUserStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        await _statusValidator.EnsureValidAsync(request, cancellationToken);

        var requesterId = _currentUser.RequireUserId();
        var requesterIsAdministrator = _currentUser.IsInRole(SystemRoles.Administrator);

        if (targetUserId == requesterId)
            throw AppExceptions.Conflict("Нельзя изменить статус собственного аккаунта.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, cancellationToken)
            ?? throw AppExceptions.NotFound("Пользователь не найден.");

        if (user.Status == AccountStatus.Deleted)
            throw AppExceptions.Conflict("Аккаунт удалён и не может быть изменён.");

        var targetRoles = await LoadRolesAsync(targetUserId, cancellationToken);
        if (!requesterIsAdministrator
            && targetRoles.Any(r => r is SystemRoles.Moderator or SystemRoles.Administrator))
        {
            throw AppExceptions.Forbidden(
                "Только администратор может управлять модераторами и администраторами.");
        }

        var from = user.Status;
        var now = _clock.UtcNow;

        user.Status = request.Status;
        user.UpdatedAt = now;

        if (request.Status != AccountStatus.Active)
        {
            await _db.UserSessions
                .Where(s => s.UserId == targetUserId && s.RevokedAt == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.RevokedAt, now)
                    .SetProperty(s => s.RevocationReason, "admin_status_change"), cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("admin.user.status_changed", "User", targetUserId,
            JsonSerializer.Serialize(new
            {
                from = from.ToString(),
                to = request.Status.ToString(),
                request.Reason
            }), cancellationToken);

        return await GetDetailsAsync(targetUserId, cancellationToken);
    }

    // ----------------------------------------------------------------- roles change

    public async Task<AdminUserRolesDto> ChangeRolesAsync(Guid targetUserId, ChangeUserRolesRequest request,
        CancellationToken cancellationToken = default)
    {
        await _rolesValidator.EnsureValidAsync(request, cancellationToken);

        if (!_currentUser.IsInRole(SystemRoles.Administrator))
            throw AppExceptions.Forbidden("Только администратор может изменять роли пользователей.");

        var requesterId = _currentUser.RequireUserId();
        if (targetUserId == requesterId)
            throw AppExceptions.Conflict("Нельзя изменить роли собственного аккаунта.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, cancellationToken)
            ?? throw AppExceptions.NotFound("Пользователь не найден.");

        if (user.Status == AccountStatus.Deleted)
            throw AppExceptions.Conflict("Аккаунт удалён и не может быть изменён.");

        var requestedRoles = request.Roles.Distinct(StringComparer.Ordinal).ToList();
        var roleEntities = await _db.Roles
            .Where(r => requestedRoles.Contains(r.Name))
            .ToListAsync(cancellationToken);

        if (roleEntities.Count != requestedRoles.Count)
        {
            var unknown = requestedRoles
                .Where(name => roleEntities.All(r => r.Name != name))
                .ToList();
            throw AppExceptions.Validation($"Неизвестная роль: {string.Join(", ", unknown)}.");
        }

        var previousRoles = await LoadRolesAsync(targetUserId, cancellationToken);

        var existing = await _db.UserRoles
            .Where(ur => ur.UserId == targetUserId)
            .ToListAsync(cancellationToken);
        _db.UserRoles.RemoveRange(existing);

        foreach (var role in roleEntities)
        {
            _db.UserRoles.Add(new UserRole { UserId = targetUserId, RoleId = role.Id });
        }

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("admin.user.roles_changed", "User", targetUserId,
            JsonSerializer.Serialize(new
            {
                from = previousRoles.OrderBy(r => r).ToArray(),
                to = requestedRoles.OrderBy(r => r).ToArray()
            }), cancellationToken);

        return new AdminUserRolesDto(targetUserId, roleEntities.Select(r => r.Name).OrderBy(r => r).ToList());
    }

    // --------------------------------------------------------------------- helpers

    private async Task<IReadOnlyList<string>> LoadRolesAsync(Guid userId, CancellationToken cancellationToken) =>
        await _db.UserRoles.AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .Select(ur => ur.Role.Name)
            .ToListAsync(cancellationToken);

    private async Task<IReadOnlyList<UserSportDto>> LoadSportsAsync(Guid userId,
        CancellationToken cancellationToken) =>
        await _db.UserSports.AsNoTracking()
            .Where(us => us.UserId == userId)
            .OrderBy(us => us.Sport.SortOrder)
            .Select(us => new UserSportDto(
                us.SportId,
                us.Sport.Code,
                us.Sport.Name,
                us.LevelId,
                us.Level == null ? null : us.Level.Name))
            .ToListAsync(cancellationToken);

    private static string BuildDisplayName(string firstName, string lastName) =>
        $"{firstName} {lastName}".Trim();
}
