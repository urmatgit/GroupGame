using GroupGame.Application.Abstractions;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Catalog;

/// <summary>Public reference data: active sports, their levels, cities, venues and the entitlement catalogue.</summary>
public sealed class CatalogQueries
{
    private readonly IAppDbContext _db;

    public CatalogQueries(IAppDbContext db) => _db = db;

    public async Task<IReadOnlyList<SportDto>> GetSportsAsync(bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Sports.AsNoTracking();
        if (!includeInactive) query = query.Where(s => s.IsActive);

        return await query
            .OrderBy(s => s.SortOrder)
            .ThenBy(s => s.Name)
            .Select(s => new SportDto(s.Id, s.Code, s.Name, s.Description, s.IconName, s.SortOrder, s.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SportLevelDto>> GetLevelsAsync(Guid sportId,
        CancellationToken cancellationToken = default)
    {
        var sportExists = await _db.Sports.AnyAsync(s => s.Id == sportId && s.IsActive, cancellationToken);
        if (!sportExists) throw GroupGame.Application.Common.AppExceptions.NotFound("Вид спорта не найден.");

        return await _db.SportLevels.AsNoTracking()
            .Where(l => l.SportId == sportId && l.IsActive)
            .OrderBy(l => l.SortOrder)
            .ThenBy(l => l.Name)
            .Select(l => new SportLevelDto(l.Id, l.SportId, l.Name, l.Description, l.SortOrder, l.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CityDto>> GetCitiesAsync(string? search,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Cities.AsNoTracking().Where(c => c.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(c => EF.Functions.ILike(c.Name, pattern)
                                     || (c.Region != null && EF.Functions.ILike(c.Region, pattern)));
        }

        return await query
            .OrderBy(c => c.Name)
            .Select(c => new CityDto(c.Id, c.Name, c.Region, c.Latitude, c.Longitude))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<VenueDto>> GetVenuesAsync(Guid? cityId, string? search,
        Guid? currentUserId = null, CancellationToken cancellationToken = default)
    {
        // Личные площадки организатора видны только ему; площадки платформы (OwnerUserId = null) — всем.
        var query = _db.Venues.AsNoTracking()
            .Where(v => v.IsActive && (v.OwnerUserId == null || (currentUserId != null && v.OwnerUserId == currentUserId)));
        if (cityId is not null) query = query.Where(v => v.CityId == cityId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(v => EF.Functions.ILike(v.Name, pattern)
                                     || EF.Functions.ILike(v.Address, pattern));
        }

        return await query
            .OrderBy(v => v.City.Name)
            .ThenBy(v => v.Name)
            .Select(v => new VenueDto(v.Id, v.CityId, v.City.Name, v.Name, v.Address, v.Latitude, v.Longitude,
                v.Description, v.ContactInfo, v.IsActive, v.OwnerUserId))
            .ToListAsync(cancellationToken);
    }

    public async Task<VenueDto> GetVenueAsync(Guid id, Guid? currentUserId = null, bool isAdministrator = false,
        CancellationToken cancellationToken = default)
    {
        var venue = await _db.Venues.AsNoTracking()
            .Where(v => v.Id == id)
            .Select(v => new VenueDto(v.Id, v.CityId, v.City.Name, v.Name, v.Address, v.Latitude, v.Longitude,
                v.Description, v.ContactInfo, v.IsActive, v.OwnerUserId))
            .FirstOrDefaultAsync(cancellationToken);

        if (venue is null) throw GroupGame.Application.Common.AppExceptions.NotFound("Площадка не найдена.");
        // Личная площадка чужого организатора не раскрывается.
        if (venue.OwnerUserId is not null && venue.OwnerUserId != currentUserId && !isAdministrator)
        {
            throw GroupGame.Application.Common.AppExceptions.NotFound("Площадка не найдена.");
        }

        return venue;
    }

    public async Task<IReadOnlyList<EntitlementDto>> GetEntitlementsAsync(
        CancellationToken cancellationToken = default) =>
        await _db.Entitlements.AsNoTracking()
            .OrderBy(e => e.Code)
            .Select(e => new EntitlementDto(e.Id, e.Code, e.Name, e.Description))
            .ToListAsync(cancellationToken);
}

/// <summary>Maps catalog entities to contract DTOs (kept together so both public and admin APIs agree).</summary>
public static class CatalogMappings
{
    public static SportDto ToDto(this Sport sport) =>
        new(sport.Id, sport.Code, sport.Name, sport.Description, sport.IconName, sport.SortOrder, sport.IsActive);

    public static SportLevelDto ToDto(this SportLevel level) =>
        new(level.Id, level.SportId, level.Name, level.Description, level.SortOrder, level.IsActive);

    public static CityDto ToDto(this City city) =>
        new(city.Id, city.Name, city.Region, city.Latitude, city.Longitude);

    public static VenueDto ToDto(this Venue venue, string? cityName = null) =>
        new(venue.Id, venue.CityId, cityName ?? venue.City?.Name ?? string.Empty, venue.Name, venue.Address,
            venue.Latitude, venue.Longitude, venue.Description, venue.ContactInfo, venue.IsActive);
}

/// <summary>Contract of the public reference-data API (docs/API.md §Справочники).</summary>
public sealed record SportDto(Guid Id, string Code, string Name, string? Description, string? IconName,
    int SortOrder, bool IsActive = true);

public sealed record SportLevelDto(Guid Id, Guid SportId, string Name, string? Description, int SortOrder,
    bool IsActive = true);

public sealed record CityDto(Guid Id, string Name, string? Region, double? Latitude, double? Longitude);

public sealed record VenueDto(Guid Id, Guid CityId, string CityName, string Name, string Address,
    double? Latitude, double? Longitude, string? Description, string? ContactInfo, bool IsActive = true,
    Guid? OwnerUserId = null);

public sealed record EntitlementDto(Guid Id, string Code, string Name, string? Description);
