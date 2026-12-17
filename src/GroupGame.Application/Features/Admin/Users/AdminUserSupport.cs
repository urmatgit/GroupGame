using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Users;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin.Users;

/// <summary>Общие чтения админ-карточки пользователя (запрос деталей и команды статуса/ролей).</summary>
internal static class AdminUserReader
{
    public static async Task<AdminUserDetailsDto> ReadDetailsAsync(IAppDbContext db, IClock clock, Guid userId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var user = await db.Users.AsNoTracking()
            .Include(entity => entity.City)
            .FirstOrDefaultAsync(entity => entity.Id == userId, cancellationToken)
            ?? throw GroupGame.Application.Common.AppExceptions.NotFound("Пользователь не найден.");

        var roles = await LoadRolesAsync(db, userId, cancellationToken);
        var sports = await LoadSportsAsync(db, userId, cancellationToken);

        var subscription = await db.Subscriptions.AsNoTracking()
            .Where(entity => entity.UserId == userId
                             && entity.Status == SubscriptionStatus.Active
                             && entity.CurrentPeriodEnd > now)
            .OrderByDescending(entity => entity.CurrentPeriodStart)
            .Select(entity => new AdminSubscriptionInfoDto(
                entity.Id,
                entity.Plan.Code,
                entity.Plan.Name,
                entity.Status,
                entity.CurrentPeriodStart,
                entity.CurrentPeriodEnd,
                entity.AutoRenew,
                entity.Provider))
            .FirstOrDefaultAsync(cancellationToken);

        var attendance = await db.GetAttendanceSummaryAsync(userId, cancellationToken);
        var rating = await db.GetRatingSummaryAsync(userId, cancellationToken);

        var gamesOrganized = await db.Games.AsNoTracking()
            .CountAsync(game => game.OrganizerId == userId, cancellationToken);
        var complaints = await db.Complaints.AsNoTracking()
            .CountAsync(complaint => complaint.TargetUserId == userId, cancellationToken);

        var sessions = await db.UserSessions.AsNoTracking()
            .Where(session => session.UserId == userId
                              && session.RevokedAt == null
                              && session.RefreshTokenExpiresAt > now)
            .OrderByDescending(session => session.LastUsedAt)
            .Take(20)
            .Select(session => new AdminUserSessionDto(session.Id, session.CreatedAt, session.LastUsedAt,
                session.RefreshTokenExpiresAt, session.DeviceName, session.IpAddress, session.UserAgent))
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
            user.IsPhoneConfirmed,
            user.Reliability,
            user.IsBlacklisted,
            user.CreatedAt,
            user.LastLoginAt,
            user.DeletedAt,
            roles,
            sports,
            subscription,
            stats,
            sessions);
    }

    public static async Task<IReadOnlyList<string>> LoadRolesAsync(IAppDbContext db, Guid userId,
        CancellationToken cancellationToken) =>
        await db.UserRoles.AsNoTracking()
            .Where(link => link.UserId == userId)
            .Select(link => link.Role.Name)
            .ToListAsync(cancellationToken);

    public static async Task<IReadOnlyList<UserSportDto>> LoadSportsAsync(IAppDbContext db, Guid userId,
        CancellationToken cancellationToken) =>
        await db.UserSports.AsNoTracking()
            .Where(link => link.UserId == userId)
            .OrderBy(link => link.Sport.SortOrder)
            .Select(link => new UserSportDto(
                link.SportId,
                link.Sport.Code,
                link.Sport.Name,
                link.LevelId,
                link.Level == null ? null : link.Level.Name))
            .ToListAsync(cancellationToken);

    public static string BuildDisplayName(string firstName, string lastName) =>
        $"{firstName} {lastName}".Trim();
}
