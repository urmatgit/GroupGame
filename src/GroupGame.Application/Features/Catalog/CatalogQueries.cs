using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Catalog;

/// <summary>Публичные справочники: активные виды спорта, их уровни, города, площадки и каталог прав.</summary>
public sealed record GetSportsQuery : IQuery<IReadOnlyList<SportDto>>;

public sealed record GetSportLevelsQuery(Guid SportId) : IQuery<IReadOnlyList<SportLevelDto>>;

public sealed record GetCitiesQuery(string? Search) : IQuery<IReadOnlyList<CityDto>>;

/// <summary>Площадки платформы плюс личные залы текущего организатора (если он авторизован).</summary>
public sealed record GetVenuesQuery(Guid? CityId, string? Search) : IQuery<IReadOnlyList<VenueDto>>;

public sealed record GetVenueByIdQuery(Guid VenueId) : IQuery<VenueDto>;

public sealed record GetEntitlementsQuery : IQuery<IReadOnlyList<EntitlementDto>>;

public sealed class GetSportsQueryHandler : IQueryHandler<GetSportsQuery, IReadOnlyList<SportDto>>
{
    private readonly IAppDbContext _db;

    public GetSportsQueryHandler(IAppDbContext db) => _db = db;

    public async Task<IReadOnlyList<SportDto>> HandleAsync(GetSportsQuery query,
        CancellationToken cancellationToken) =>
        await _db.Sports.AsNoTracking()
            .Where(sport => sport.IsActive)
            .OrderBy(sport => sport.SortOrder)
            .ThenBy(sport => sport.Name)
            .Select(sport => new SportDto(sport.Id, sport.Code, sport.Name, sport.Description, sport.IconName,
                sport.SortOrder, sport.IsActive))
            .ToListAsync(cancellationToken);
}

public sealed class GetSportLevelsQueryHandler : IQueryHandler<GetSportLevelsQuery, IReadOnlyList<SportLevelDto>>
{
    private readonly IAppDbContext _db;

    public GetSportLevelsQueryHandler(IAppDbContext db) => _db = db;

    public async Task<IReadOnlyList<SportLevelDto>> HandleAsync(GetSportLevelsQuery query,
        CancellationToken cancellationToken)
    {
        var sportExists = await _db.Sports.AnyAsync(sport => sport.Id == query.SportId && sport.IsActive,
            cancellationToken);
        if (!sportExists) throw AppExceptions.NotFound("Вид спорта не найден.");

        return await _db.SportLevels.AsNoTracking()
            .Where(level => level.SportId == query.SportId && level.IsActive)
            .OrderBy(level => level.SortOrder)
            .ThenBy(level => level.Name)
            .Select(level => new SportLevelDto(level.Id, level.SportId, level.Name, level.Description,
                level.SortOrder, level.IsActive))
            .ToListAsync(cancellationToken);
    }
}

public sealed class GetCitiesQueryHandler : IQueryHandler<GetCitiesQuery, IReadOnlyList<CityDto>>
{
    private readonly IAppDbContext _db;

    public GetCitiesQueryHandler(IAppDbContext db) => _db = db;

    public async Task<IReadOnlyList<CityDto>> HandleAsync(GetCitiesQuery query,
        CancellationToken cancellationToken)
    {
        var cities = _db.Cities.AsNoTracking().Where(city => city.IsActive);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            cities = cities.Where(city => EF.Functions.ILike(city.Name, pattern)
                                          || (city.Region != null && EF.Functions.ILike(city.Region, pattern)));
        }

        return await cities
            .OrderBy(city => city.Name)
            .Select(city => new CityDto(city.Id, city.Name, city.Region, city.Latitude, city.Longitude))
            .ToListAsync(cancellationToken);
    }
}

public sealed class GetVenuesQueryHandler : IQueryHandler<GetVenuesQuery, IReadOnlyList<VenueDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetVenuesQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<VenueDto>> HandleAsync(GetVenuesQuery query,
        CancellationToken cancellationToken)
    {
        var currentUserId = _currentUser.UserId;
        // Личные площадки организатора видны только ему; площадки платформы (OwnerUserId = null) — всем.
        var venues = _db.Venues.AsNoTracking()
            .Where(venue => venue.IsActive
                            && (venue.OwnerUserId == null
                                || (currentUserId != null && venue.OwnerUserId == currentUserId)));

        if (query.CityId is { } cityId) venues = venues.Where(venue => venue.CityId == cityId);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            venues = venues.Where(venue => EF.Functions.ILike(venue.Name, pattern)
                                           || EF.Functions.ILike(venue.Address, pattern));
        }

        return await venues
            .OrderBy(venue => venue.City.Name)
            .ThenBy(venue => venue.Name)
            .Select(venue => new VenueDto(venue.Id, venue.CityId, venue.City.Name, venue.Name, venue.Address,
                venue.Latitude, venue.Longitude, venue.Description, venue.ContactInfo, venue.IsActive,
                venue.OwnerUserId, venue.RentalCost))
            .ToListAsync(cancellationToken);
    }
}

public sealed class GetVenueByIdQueryHandler : IQueryHandler<GetVenueByIdQuery, VenueDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetVenueByIdQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<VenueDto> HandleAsync(GetVenueByIdQuery query, CancellationToken cancellationToken)
    {
        var venue = await _db.Venues.AsNoTracking()
            .Where(entity => entity.Id == query.VenueId)
            .Select(entity => new VenueDto(entity.Id, entity.CityId, entity.City.Name, entity.Name,
                entity.Address, entity.Latitude, entity.Longitude, entity.Description, entity.ContactInfo,
                entity.IsActive, entity.OwnerUserId, entity.RentalCost))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw AppExceptions.NotFound("Площадка не найдена.");

        // Личная площадка чужого организатора не раскрывается.
        if (venue.OwnerUserId is not null
            && venue.OwnerUserId != _currentUser.UserId
            && !_currentUser.IsInRole(SystemRoles.Administrator))
        {
            throw AppExceptions.NotFound("Площадка не найдена.");
        }

        return venue;
    }
}

public sealed class GetEntitlementsQueryHandler : IQueryHandler<GetEntitlementsQuery, IReadOnlyList<EntitlementDto>>
{
    private readonly IAppDbContext _db;

    public GetEntitlementsQueryHandler(IAppDbContext db) => _db = db;

    public async Task<IReadOnlyList<EntitlementDto>> HandleAsync(GetEntitlementsQuery query,
        CancellationToken cancellationToken) =>
        await _db.Entitlements.AsNoTracking()
            .OrderBy(entitlement => entitlement.Code)
            .Select(entitlement => new EntitlementDto(entitlement.Id, entitlement.Code, entitlement.Name,
                entitlement.Description))
            .ToListAsync(cancellationToken);
}
