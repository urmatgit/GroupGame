using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Identity;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Users;

/// <summary>
/// Profile, sports profile, public profile, my-games, attendance summary and GDPR-style account
/// deletion (anonymisation, never a physical delete of historical rows) — ТЗ §5, §22.
/// </summary>
public sealed class UserProfileService
{
    private readonly IAppDbContext _db;
    private readonly IFileStorage _fileStorage;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly IPasswordHasherService _passwordHasher;

    private readonly IValidator<UpdateProfileRequest> _profileValidator;
    private readonly IValidator<UpdateSportsRequest> _sportsValidator;

    public UserProfileService(
        IAppDbContext db,
        IFileStorage fileStorage,
        IClock clock,
        IAuditLogger audit,
        IPasswordHasherService passwordHasher,
        IValidator<UpdateProfileRequest> profileValidator,
        IValidator<UpdateSportsRequest> sportsValidator)
    {
        _db = db;
        _fileStorage = fileStorage;
        _clock = clock;
        _audit = audit;
        _passwordHasher = passwordHasher;
        _profileValidator = profileValidator;
        _sportsValidator = sportsValidator;
    }

    // ------------------------------------------------------------------------ me

    public async Task<MeProfileDto> GetMeAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.AsNoTracking()
            .Include(u => u.City)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw AppExceptions.Unauthorized();

        EnsureAccountUsable(user);

        var roles = await LoadRolesAsync(userId, cancellationToken);
        var sports = await LoadSportsAsync(userId, cancellationToken);
        var rating = await _db.GetRatingSummaryAsync(userId, cancellationToken);
        var attendance = await _db.GetAttendanceSummaryAsync(userId, cancellationToken);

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
            user.CreatedAt,
            user.LastLoginAt,
            sports,
            rating.Rating,
            rating.RatingCount,
            attendance);
    }

    public async Task<MeProfileDto> UpdateMeAsync(Guid userId, UpdateProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        await _profileValidator.EnsureValidAsync(request, cancellationToken);

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw AppExceptions.Unauthorized();
        EnsureAccountUsable(user);

        if (request.CityId is { } cityId)
        {
            var exists = await _db.Cities.AsNoTracking().AnyAsync(c => c.Id == cityId, cancellationToken);
            if (!exists) throw AppExceptions.Validation("Указанный город не найден.");
            user.CityId = cityId;
        }

        if (request.FirstName is not null) user.FirstName = request.FirstName.Trim();
        if (request.LastName is not null) user.LastName = request.LastName.Trim();
        if (request.PreferredLanguage is not null) user.PreferredLanguage = request.PreferredLanguage.Trim();
        if (request.PhoneNumber is not null) user.PhoneNumber = NullIfEmpty(request.PhoneNumber);
        if (request.PhotoUrl is not null) user.PhotoUrl = NullIfEmpty(request.PhotoUrl);
        user.UpdatedAt = _clock.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        return await GetMeAsync(userId, cancellationToken);
    }

    public async Task<MeProfileDto> UpdateSportsAsync(Guid userId, UpdateSportsRequest request,
        CancellationToken cancellationToken = default)
    {
        await _sportsValidator.EnsureValidAsync(request, cancellationToken);

        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw AppExceptions.Unauthorized();
        EnsureAccountUsable(user);

        var requested = request.Sports ?? Array.Empty<UpdateUserSportItem>();
        var sportIds = requested.Select(s => s.SportId).Distinct().ToList();

        var sports = await _db.Sports.AsNoTracking()
            .Where(s => sportIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, cancellationToken);

        var missing = sportIds.Where(id => !sports.ContainsKey(id)).ToList();
        if (missing.Count > 0)
            throw AppExceptions.Validation("Указанный вид спорта не найден.");

        var levelIds = requested.Where(s => s.LevelId is not null)
            .Select(s => s.LevelId!.Value).Distinct().ToList();
        var levels = levelIds.Count == 0
            ? new Dictionary<Guid, SportLevel>()
            : await _db.SportLevels.AsNoTracking()
                .Where(l => levelIds.Contains(l.Id))
                .ToDictionaryAsync(l => l.Id, cancellationToken);

        foreach (var item in requested.Where(s => s.LevelId is not null))
        {
            if (!levels.TryGetValue(item.LevelId!.Value, out var level) || level.SportId != item.SportId)
                throw AppExceptions.Validation("Уровень не относится к выбранному виду спорта.");
        }

        var existing = await _db.UserSports
            .Where(us => us.UserId == userId)
            .ToListAsync(cancellationToken);
        _db.UserSports.RemoveRange(existing);

        var now = _clock.UtcNow;
        foreach (var item in requested)
        {
            _db.UserSports.Add(new UserSport
            {
                UserId = userId,
                SportId = item.SportId,
                LevelId = item.LevelId,
                CreatedAt = now
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        return await GetMeAsync(userId, cancellationToken);
    }

    public async Task<UpdatePhotoResponse> UpdatePhotoAsync(Guid userId, Stream content, string fileName,
        string contentType, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw AppExceptions.Unauthorized();
        EnsureAccountUsable(user);

        var url = await _fileStorage.SaveImageAsync(content, fileName, contentType, cancellationToken);

        user.PhotoUrl = url;
        user.UpdatedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        return new UpdatePhotoResponse(url);
    }

    // ---------------------------------------------------------------- public view

    public async Task<PublicUserProfileDto> GetPublicProfileAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.AsNoTracking()
            .Include(u => u.City)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null || user.Status == AccountStatus.Deleted)
            throw AppExceptions.NotFound("Пользователь не найден.");

        var sports = await LoadSportsAsync(userId, cancellationToken);
        var rating = await _db.GetRatingSummaryAsync(userId, cancellationToken);
        var attendance = await _db.GetAttendanceSummaryAsync(userId, cancellationToken);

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

    public async Task<PagedResult<UserRatingDto>> GetUserRatingsAsync(Guid userId, PageQuery query,
        CancellationToken cancellationToken = default)
    {
        var exists = await _db.Users.AsNoTracking()
            .AnyAsync(u => u.Id == userId && u.Status != AccountStatus.Deleted, cancellationToken);
        if (!exists) throw AppExceptions.NotFound("Пользователь не найден.");

        var source = _db.Ratings.AsNoTracking()
            .Where(r => r.ToUserId == userId && r.IsVisible);

        var total = await source.CountAsync(cancellationToken);
        if (total == 0) return PagedResult<UserRatingDto>.Empty(query);

        var items = await source
            .OrderByDescending(r => r.CreatedAt)
            .Skip(query.Skip)
            .Take(query.PageSize)
            .Select(r => new UserRatingDto(
                r.Id,
                r.GameId,
                r.Game.Name,
                r.Score,
                r.Review != null && !r.Review.IsHidden ? r.Review.Text : null,
                r.CreatedAt,
                new RatingAuthorDto(r.FromUserId,
                    r.FromUser.FirstName + " " + r.FromUser.LastName,
                    r.FromUser.PhotoUrl)))
            .ToListAsync(cancellationToken);

        return PagedResult<UserRatingDto>.Create(items, total, query);
    }

    // ------------------------------------------------------------------ my games

    public async Task<PagedResult<MyGameDto>> GetMyGamesAsync(Guid userId, string? role, string? scope,
        PageQuery query, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var normalizedRole = (role ?? "all").Trim().ToLowerInvariant();
        if (normalizedRole is not ("all" or "organizer" or "player"))
            throw AppExceptions.Validation("Параметр role должен быть organizer, player или all.");

        var normalizedScope = (scope ?? "upcoming").Trim().ToLowerInvariant();
        if (normalizedScope is not ("upcoming" or "past"))
            throw AppExceptions.Validation("Параметр scope должен быть upcoming или past.");

        var source = _db.Games.AsNoTracking();

        source = normalizedRole switch
        {
            "organizer" => source.Where(g => g.OrganizerId == userId),
            "player" => source.Where(g => g.Participants.Any(p => p.UserId == userId
                                                                   && (p.Status == ParticipantStatus.Main
                                                                       || p.Status == ParticipantStatus.Waitlist))),
            _ => source.Where(g => g.OrganizerId == userId
                                   || g.Participants.Any(p => p.UserId == userId
                                                              && (p.Status == ParticipantStatus.Main
                                                                  || p.Status == ParticipantStatus.Waitlist)))
        };

        source = normalizedScope == "upcoming"
            ? source.Where(g => g.StartDateTimeUtc >= now
                                && g.Status != GameStatus.Cancelled
                                && g.Status != GameStatus.Completed)
            : source.Where(g => g.StartDateTimeUtc < now
                                || g.Status == GameStatus.Cancelled
                                || g.Status == GameStatus.Completed);

        var total = await source.CountAsync(cancellationToken);
        if (total == 0) return PagedResult<MyGameDto>.Empty(query);

        var items = await source
            .OrderBy(g => g.StartDateTimeUtc)
            .Skip(query.Skip)
            .Take(query.PageSize)
            .Select(g => new MyGameDto(
                g.Id,
                g.Name,
                g.Sport.Name,
                g.City != null ? g.City.Name : null,
                g.Venue != null ? g.Venue.Name : null,
                g.StartDateTimeUtc,
                g.EndDateTimeUtc,
                g.Status,
                g.OrganizerId == userId ? "organizer" : "player",
                g.Participants.Where(p => p.UserId == userId)
                    .Select(p => (ParticipantStatus?)p.Status)
                    .FirstOrDefault(),
                g.MaxPlayers,
                g.Participants.Count(p => p.Status == ParticipantStatus.Main),
                g.Participants.Count(p => p.Status == ParticipantStatus.Waitlist),
                g.MaxPlayers - g.Participants.Count(p => p.Status == ParticipantStatus.Main),
                g.PriceAmount,
                g.Currency))
            .ToListAsync(cancellationToken);

        return PagedResult<MyGameDto>.Create(items, total, query);
    }

    public Task<AttendanceSummary> GetAttendanceSummaryAsync(Guid userId,
        CancellationToken cancellationToken = default) =>
        _db.GetAttendanceSummaryAsync(userId, cancellationToken);

    // --------------------------------------------------------------- account delete

    /// <summary>
    /// Soft delete with anonymisation: personal data is irreversibly overwritten, sessions are revoked,
    /// one-time tokens and push devices are removed, while game history keeps referential integrity.
    /// </summary>
    public async Task DeleteAccountAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw AppExceptions.Unauthorized();

        if (user.Status == AccountStatus.Deleted)
            throw AppExceptions.Conflict("Аккаунт уже удалён.");

        var now = _clock.UtcNow;
        var placeholderEmail = $"deleted-{user.Id:N}@deleted.local";

        user.Email = placeholderEmail;
        user.NormalizedEmail = placeholderEmail.ToUpperInvariant();
        user.PasswordHash = _passwordHasher.Hash(Guid.NewGuid().ToString("N"));
        user.FirstName = "Удалённый";
        user.LastName = "Пользователь";
        user.PhotoUrl = null;
        user.PhoneNumber = null;
        user.CityId = null;
        user.PreferredLanguage = "ru";
        user.Status = AccountStatus.Deleted;
        user.DeletedAt = now;
        user.UpdatedAt = now;

        await _db.UserSessions
            .Where(s => s.UserId == userId && s.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.RevokedAt, now)
                .SetProperty(s => s.RevocationReason, "account_deleted"), cancellationToken);

        var tokens = await _db.UserTokens.Where(t => t.UserId == userId).ToListAsync(cancellationToken);
        _db.UserTokens.RemoveRange(tokens);

        var devices = await _db.PushDevices.Where(d => d.UserId == userId).ToListAsync(cancellationToken);
        _db.PushDevices.RemoveRange(devices);

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("user.account_deleted", "User", userId,
            "{\"anonymized\":true}", cancellationToken);
    }

    // --------------------------------------------------------------------- helpers

    private async Task<List<UserSportDto>> LoadSportsAsync(Guid userId, CancellationToken cancellationToken) =>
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

    private async Task<IReadOnlyList<string>> LoadRolesAsync(Guid userId, CancellationToken cancellationToken) =>
        await _db.UserRoles.AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .Select(ur => ur.Role.Name)
            .ToListAsync(cancellationToken);

    private static void EnsureAccountUsable(User user)
    {
        if (user.Status == AccountStatus.Deleted)
            throw AppExceptions.NotFound("Пользователь не найден.");

        if (user.Status is AccountStatus.Suspended or AccountStatus.Blocked)
            throw AppExceptions.Forbidden("Аккаунт заблокирован или приостановлен.", ErrorCodes.AccountNotActive);
    }

    private static string? NullIfEmpty(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
