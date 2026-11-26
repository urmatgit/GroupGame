using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Catalog;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Venues;

/// <summary>
/// Личные площадки организаторов: создание, редактирование, мягкое удаление и проверка занятости.
/// Площадки платформы (OwnerUserId = null) остаются общими; личные видит только владелец и администратор.
/// </summary>
public sealed class VenueService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IEntitlementService _entitlements;

    public VenueService(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IEntitlementService entitlements)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _entitlements = entitlements;
    }

    /// <summary>GET /api/venues/my — только собственные активные площадки организатора.</summary>
    public async Task<IReadOnlyList<VenueDto>> GetMineAsync(CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.RequireUserId();
        return await _db.Venues.AsNoTracking()
            .Where(venue => venue.OwnerUserId == userId && venue.IsActive)
            .OrderBy(venue => venue.City.Name)
            .ThenBy(venue => venue.Name)
            .Select(venue => new VenueDto(venue.Id, venue.CityId, venue.City.Name, venue.Name, venue.Address,
                venue.Latitude, venue.Longitude, venue.Description, venue.ContactInfo, venue.IsActive,
                venue.OwnerUserId))
            .ToListAsync(cancellationToken);
    }

    /// <summary>POST /api/venues — организатор добавляет свой зал.</summary>
    public async Task<VenueDto> CreateAsync(CreateOrganizerVenueRequest request, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.RequireUserId();

        // Личные залы, как и создание игр, доступны только Premium (entitlement CREATE_GAME).
        await _entitlements.EnsureEntitlementAsync(userId, EntitlementCodes.CreateGame, cancellationToken);

        var city = await RequireCityAsync(request.CityId, cancellationToken);
        var name = VenueValidation.RequireName(request.Name);
        var address = VenueValidation.RequireAddress(request.Address);
        VenueValidation.ValidateCoordinates(request.Latitude, request.Longitude);

        var venue = new Venue
        {
            OwnerUserId = userId,
            CityId = city.Id,
            Name = name,
            Address = address,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Description = VenueValidation.OptionalText(request.Description, 1000, "Описание"),
            ContactInfo = VenueValidation.OptionalText(request.ContactInfo, 300, "Контакты"),
            IsActive = true
        };

        _db.Venues.Add(venue);
        await _db.SaveChangesAsync(cancellationToken);

        return ToDto(venue, city.Name);
    }

    /// <summary>PUT /api/venues/{id} — только владелец (или администратор).</summary>
    public async Task<VenueDto> UpdateAsync(Guid venueId, UpdateOrganizerVenueRequest request,
        CancellationToken cancellationToken = default)
    {
        var venue = await _db.Venues.Include(entity => entity.City)
            .FirstOrDefaultAsync(entity => entity.Id == venueId, cancellationToken)
            ?? throw AppExceptions.NotFound("Площадка не найдена.");

        EnsureCanEdit(venue);

        if (request.CityId is { } cityId)
        {
            var city = await RequireCityAsync(cityId, cancellationToken);
            venue.CityId = city.Id;
        }

        if (request.Name is not null) venue.Name = VenueValidation.RequireName(request.Name);
        if (request.Address is not null) venue.Address = VenueValidation.RequireAddress(request.Address);
        if (request.Description is not null)
            venue.Description = VenueValidation.OptionalText(request.Description, 1000, "Описание");
        if (request.ContactInfo is not null)
            venue.ContactInfo = VenueValidation.OptionalText(request.ContactInfo, 300, "Контакты");
        if (request.Latitude is not null || request.Longitude is not null)
        {
            venue.Latitude = request.Latitude ?? venue.Latitude;
            venue.Longitude = request.Longitude ?? venue.Longitude;
            VenueValidation.ValidateCoordinates(venue.Latitude, venue.Longitude);
        }

        if (request.IsActive is { } isActive) venue.IsActive = isActive;

        venue.UpdatedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        // Название города после возможной смены города.
        var cityName = venue.City?.Name
                       ?? await _db.Cities.AsNoTracking()
                           .Where(city => city.Id == venue.CityId).Select(city => city.Name)
                           .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;
        return ToDto(venue, cityName);
    }

    /// <summary>DELETE /api/venues/{id} — мягкое удаление; площадка с будущими играми не удаляется.</summary>
    public async Task DeleteAsync(Guid venueId, CancellationToken cancellationToken = default)
    {
        var venue = await _db.Venues.FirstOrDefaultAsync(entity => entity.Id == venueId, cancellationToken)
                    ?? throw AppExceptions.NotFound("Площадка не найдена.");
        EnsureCanEdit(venue);

        var now = _clock.UtcNow;
        var hasFutureGames = await _db.Games.AsNoTracking().AnyAsync(game =>
            game.VenueId == venueId
            && game.Status != GameStatus.Cancelled
            && game.Status != GameStatus.Completed
            && game.StartDateTimeUtc > now, cancellationToken);
        if (hasFutureGames)
        {
            throw AppExceptions.Conflict(
                "На площадке есть будущие игры — сначала перенесите или отмените их.", ErrorCodes.VenueInUse);
        }

        venue.IsActive = false;
        venue.UpdatedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>GET /api/venues/{id}/availability — свободен ли зал на интервале.</summary>
    public async Task<VenueAvailabilityDto> GetAvailabilityAsync(Guid venueId, DateTimeOffset startUtc,
        int durationMinutes, Guid? excludeGameId = null, CancellationToken cancellationToken = default)
    {
        var venue = await _db.Venues.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.Id == venueId, cancellationToken)
            ?? throw AppExceptions.NotFound("Площадка не найдена.");

        var isAdmin = _currentUser.IsInRole(SystemRoles.Administrator);
        if (!VenueRules.CanUse(venue, _currentUser.UserId, isAdmin))
        {
            throw AppExceptions.NotFound("Площадка не найдена.");
        }

        VenueValidation.EnsureDuration(durationMinutes);
        var endUtc = startUtc.AddMinutes(durationMinutes);
        var conflicts = await VenueAvailabilityGuard.FindConflictsAsync(_db, venueId, startUtc, endUtc,
            excludeGameId, cancellationToken);

        return new VenueAvailabilityDto(venueId, startUtc, endUtc, conflicts.Count == 0, conflicts);
    }

    private async Task<City> RequireCityAsync(Guid cityId, CancellationToken cancellationToken)
    {
        var city = await _db.Cities.FirstOrDefaultAsync(entity => entity.Id == cityId, cancellationToken)
                   ?? throw AppExceptions.Validation("Город не найден.");
        if (!city.IsActive) throw AppExceptions.Validation("Город недоступен.");
        return city;
    }

    private void EnsureCanEdit(Venue venue)
    {
        var userId = _currentUser.RequireUserId();
        var isAdmin = _currentUser.IsInRole(SystemRoles.Administrator);
        if (isAdmin) return;
        if (venue.OwnerUserId is null)
        {
            throw AppExceptions.Forbidden("Изменять общие площадки платформы может только администратор.");
        }

        if (venue.OwnerUserId != userId)
        {
            throw AppExceptions.NotFound("Площадка не найдена.");
        }
    }

    private static VenueDto ToDto(Venue venue, string cityName) =>
        new(venue.Id, venue.CityId, cityName, venue.Name, venue.Address, venue.Latitude, venue.Longitude,
            venue.Description, venue.ContactInfo, venue.IsActive, venue.OwnerUserId);
}

/// <summary>
/// Единая серверная проверка «зал свободен на интервал»: пересечения по времени с существующими играми.
/// Используется и API площадок (availability), и созданием/изменением игры.
/// </summary>
public static class VenueAvailabilityGuard
{
    public static async Task<IReadOnlyList<VenueConflictDto>> FindConflictsAsync(IAppDbContext db, Guid venueId,
        DateTimeOffset startUtc, DateTimeOffset endUtc, Guid? excludeGameId, CancellationToken cancellationToken)
    {
        var conflicts = await db.Games.AsNoTracking()
            .Where(game => game.VenueId == venueId
                           && game.Status != GameStatus.Cancelled
                           && game.Status != GameStatus.Completed
                           && (excludeGameId == null || game.Id != excludeGameId)
                           && game.StartDateTimeUtc < endUtc
                           && game.EndDateTimeUtc > startUtc)
            .OrderBy(game => game.StartDateTimeUtc)
            .Select(game => new VenueConflictDto(game.Id, game.Name, game.StartDateTimeUtc, game.EndDateTimeUtc))
            .ToListAsync(cancellationToken);

        return conflicts;
    }

    /// <summary>Бросает 409 VENUE_TIME_CONFLICT, если на площадке уже есть игра на этом интервале.</summary>
    public static async Task EnsureAvailableAsync(IAppDbContext db, Guid venueId, DateTimeOffset startUtc,
        DateTimeOffset endUtc, Guid? excludeGameId, CancellationToken cancellationToken)
    {
        var conflicts = await FindConflictsAsync(db, venueId, startUtc, endUtc, excludeGameId, cancellationToken);
        if (conflicts.Count == 0) return;

        var first = conflicts[0];
        throw AppExceptions.Conflict(
            $"На площадке уже есть игра в это время: «{first.GameName}» " +
            $"({first.StartUtc:u} — {first.EndUtc:u}). Выберите другое время или другую площадку.",
            ErrorCodes.VenueTimeConflict);
    }
}

/// <summary>Регистрирует сервис личных площадок.</summary>
public sealed class VenuesModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<VenueService>();
    }
}
