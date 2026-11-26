using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Catalog;

/// <summary>Админские чтения справочников (включая неактивные записи и счётчики использования).</summary>
public sealed record GetAdminSportsQuery(bool IncludeInactive) : IQuery<IReadOnlyList<AdminSportDto>>;

public sealed record GetAdminSportLevelsQuery(Guid SportId) : IQuery<IReadOnlyList<AdminSportLevelDto>>;

public sealed record GetAdminCitiesQuery(string? Search, bool IncludeInactive)
    : IQuery<IReadOnlyList<AdminCityDto>>;

public sealed record GetAdminCityQuery(Guid CityId) : IQuery<AdminCityDto>;

public sealed record GetAdminVenuesQuery(Guid? CityId, string? Search, bool IncludeInactive)
    : IQuery<IReadOnlyList<AdminVenueDto>>;

public sealed class GetAdminSportsQueryHandler : IQueryHandler<GetAdminSportsQuery, IReadOnlyList<AdminSportDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminSportsQueryHandler(IAppDbContext db) => _db = db;

    public Task<IReadOnlyList<AdminSportDto>> HandleAsync(GetAdminSportsQuery query,
        CancellationToken cancellationToken) =>
        AdminCatalogReads.GetSportsAsync(_db, query.IncludeInactive, cancellationToken);
}

public sealed class GetAdminSportLevelsQueryHandler
    : IQueryHandler<GetAdminSportLevelsQuery, IReadOnlyList<AdminSportLevelDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminSportLevelsQueryHandler(IAppDbContext db) => _db = db;

    public Task<IReadOnlyList<AdminSportLevelDto>> HandleAsync(GetAdminSportLevelsQuery query,
        CancellationToken cancellationToken) =>
        AdminCatalogReads.GetLevelsAsync(_db, query.SportId, cancellationToken);
}

public sealed class GetAdminCitiesQueryHandler : IQueryHandler<GetAdminCitiesQuery, IReadOnlyList<AdminCityDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminCitiesQueryHandler(IAppDbContext db) => _db = db;

    public Task<IReadOnlyList<AdminCityDto>> HandleAsync(GetAdminCitiesQuery query,
        CancellationToken cancellationToken) =>
        AdminCatalogReads.GetCitiesAsync(_db, query.Search, query.IncludeInactive, cancellationToken);
}

public sealed class GetAdminCityQueryHandler : IQueryHandler<GetAdminCityQuery, AdminCityDto>
{
    private readonly IAppDbContext _db;

    public GetAdminCityQueryHandler(IAppDbContext db) => _db = db;

    public Task<AdminCityDto> HandleAsync(GetAdminCityQuery query, CancellationToken cancellationToken) =>
        AdminCatalogReads.GetCityAsync(_db, query.CityId, cancellationToken);
}

public sealed class GetAdminVenuesQueryHandler : IQueryHandler<GetAdminVenuesQuery, IReadOnlyList<AdminVenueDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminVenuesQueryHandler(IAppDbContext db) => _db = db;

    public Task<IReadOnlyList<AdminVenueDto>> HandleAsync(GetAdminVenuesQuery query,
        CancellationToken cancellationToken) =>
        AdminCatalogReads.GetVenuesAsync(_db, query.CityId, query.Search, query.IncludeInactive,
            cancellationToken);
}

/// <summary>Разделяемые проекции админ-справочников: используются и запросами, и командами (ответ после записи).</summary>
internal static class AdminCatalogReads
{
    public static async Task<IReadOnlyList<AdminSportDto>> GetSportsAsync(IAppDbContext db,
        bool includeInactive, CancellationToken cancellationToken)
    {
        var query = db.Sports.AsNoTracking();
        if (!includeInactive) query = query.Where(sport => sport.IsActive);

        return await query
            .OrderBy(sport => sport.SortOrder).ThenBy(sport => sport.Name)
            .Select(sport => new AdminSportDto(sport.Id, sport.Code, sport.Name, sport.Description,
                sport.IconName, sport.SortOrder, sport.IsActive,
                sport.Levels.Count,
                db.Games.Count(game => game.SportId == sport.Id),
                sport.CreatedAt, sport.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public static async Task<AdminSportDto> GetSportAsync(IAppDbContext db, Guid id,
        CancellationToken cancellationToken)
    {
        var sports = await GetSportsAsync(db, true, cancellationToken);
        return sports.FirstOrDefault(sport => sport.Id == id)
               ?? throw AppExceptions.NotFound("Вид спорта не найден.");
    }

    public static async Task<IReadOnlyList<AdminSportLevelDto>> GetLevelsAsync(IAppDbContext db, Guid sportId,
        CancellationToken cancellationToken)
    {
        await AdminCatalogValidation.RequireSportAsync(db, sportId, cancellationToken);

        return await db.SportLevels.AsNoTracking()
            .Where(level => level.SportId == sportId)
            .OrderBy(level => level.SortOrder).ThenBy(level => level.Name)
            .Select(level => new AdminSportLevelDto(level.Id, level.SportId, level.Name, level.Description,
                level.SortOrder, level.IsActive,
                db.Games.Count(game => game.LevelId == level.Id), level.CreatedAt, level.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public static async Task<AdminSportLevelDto> GetLevelAsync(IAppDbContext db, Guid sportId, Guid levelId,
        CancellationToken cancellationToken)
    {
        var levels = await GetLevelsAsync(db, sportId, cancellationToken);
        return levels.FirstOrDefault(level => level.Id == levelId)
               ?? throw AppExceptions.NotFound("Уровень вида спорта не найден.");
    }

    public static async Task<IReadOnlyList<AdminCityDto>> GetCitiesAsync(IAppDbContext db, string? search,
        bool includeInactive, CancellationToken cancellationToken)
    {
        var query = db.Cities.AsNoTracking();
        if (!includeInactive) query = query.Where(city => city.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(city => EF.Functions.ILike(city.Name, pattern)
                                        || (city.Region != null && EF.Functions.ILike(city.Region, pattern)));
        }

        return await query
            .OrderBy(city => city.Name)
            .Select(city => new AdminCityDto(city.Id, city.Name, city.Region, city.Latitude, city.Longitude,
                city.IsActive, city.Venues.Count,
                db.Games.Count(game => game.CityId == city.Id), city.CreatedAt, city.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public static async Task<AdminCityDto> GetCityAsync(IAppDbContext db, Guid id,
        CancellationToken cancellationToken)
    {
        var cities = await GetCitiesAsync(db, null, true, cancellationToken);
        return cities.FirstOrDefault(city => city.Id == id)
               ?? throw AppExceptions.NotFound("Город не найден.");
    }

    public static async Task<IReadOnlyList<AdminVenueDto>> GetVenuesAsync(IAppDbContext db, Guid? cityId,
        string? search, bool includeInactive, CancellationToken cancellationToken)
    {
        var query = db.Venues.AsNoTracking();
        if (!includeInactive) query = query.Where(venue => venue.IsActive);
        if (cityId is not null) query = query.Where(venue => venue.CityId == cityId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(venue => EF.Functions.ILike(venue.Name, pattern)
                                         || EF.Functions.ILike(venue.Address, pattern));
        }

        return await query
            .OrderBy(venue => venue.City.Name).ThenBy(venue => venue.Name)
            .Select(venue => new AdminVenueDto(venue.Id, venue.CityId, venue.City.Name, venue.Name,
                venue.Address, venue.Latitude, venue.Longitude, venue.Description, venue.ContactInfo,
                venue.IsActive, db.Games.Count(game => game.VenueId == venue.Id), venue.CreatedAt,
                venue.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public static async Task<AdminVenueDto> GetVenueAsync(IAppDbContext db, Guid id,
        CancellationToken cancellationToken)
    {
        var venues = await GetVenuesAsync(db, null, null, true, cancellationToken);
        return venues.FirstOrDefault(venue => venue.Id == id)
               ?? throw AppExceptions.NotFound("Площадка не найдена.");
    }
}
