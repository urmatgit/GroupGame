using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Users;

/// <summary>Общие чтения профиля, разделяемые командами и запросами фичи Users.</summary>
internal static class UserReader
{
    public static async Task<MeProfileDto> ReadMeAsync(IAppDbContext db, Guid userId,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking()
            .Include(entity => entity.City)
            .FirstOrDefaultAsync(entity => entity.Id == userId, cancellationToken)
            ?? throw AppExceptions.Unauthorized();

        EnsureAccountUsable(user);

        var roles = await LoadRolesAsync(db, userId, cancellationToken);
        var sports = await LoadSportsAsync(db, userId, cancellationToken);
        var rating = await db.GetRatingSummaryAsync(userId, cancellationToken);
        var attendance = await db.GetAttendanceSummaryAsync(userId, cancellationToken);

        return new MeProfileDto(
            user.Id,
            user.Email,
            user.FirstName,
            user.LastName,
            user.DisplayName,
            user.PhotoUrl,
            user.PhoneNumber,
            user.CityId,
            user.City?.Name,
            user.PreferredLanguage,
            user.Status,
            roles,
            user.IsEmailConfirmed,
            user.IsPhoneConfirmed,
            user.Reliability,
            user.CreatedAt,
            user.LastLoginAt,
            sports,
            rating.Rating,
            rating.RatingCount,
            attendance);
    }

    public static async Task<PublicUserProfileDto> ReadPublicProfileAsync(IAppDbContext db, Guid userId,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking()
            .Include(entity => entity.City)
            .FirstOrDefaultAsync(entity => entity.Id == userId, cancellationToken);

        if (user is null || user.Status == AccountStatus.Deleted)
            throw AppExceptions.NotFound("Пользователь не найден.");

        var sports = await LoadSportsAsync(db, userId, cancellationToken);
        var rating = await db.GetRatingSummaryAsync(userId, cancellationToken);
        var attendance = await db.GetAttendanceSummaryAsync(userId, cancellationToken);

        return new PublicUserProfileDto(
            user.Id,
            user.DisplayName,
            user.PhotoUrl,
            user.CityId,
            user.City?.Name,
            user.CreatedAt,
            sports,
            rating.Rating,
            rating.RatingCount,
            attendance);
    }

    public static async Task<List<UserSportDto>> LoadSportsAsync(IAppDbContext db, Guid userId,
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

    public static async Task<IReadOnlyList<string>> LoadRolesAsync(IAppDbContext db, Guid userId,
        CancellationToken cancellationToken) =>
        await db.UserRoles.AsNoTracking()
            .Where(link => link.UserId == userId)
            .Select(link => link.Role.Name)
            .ToListAsync(cancellationToken);

    public static void EnsureAccountUsable(User user)
    {
        if (user.Status == AccountStatus.Deleted)
            throw AppExceptions.NotFound("Пользователь не найден.");

        if (user.Status is AccountStatus.Suspended or AccountStatus.Blocked)
            throw AppExceptions.Forbidden("Аккаунт заблокирован или приостановлен.", ErrorCodes.AccountNotActive);
    }

    public static string? NullIfEmpty(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
