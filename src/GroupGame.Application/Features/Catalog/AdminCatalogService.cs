using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Catalog;

/// <summary>
/// Admin maintenance of the reference data (ТЗ §6, docs/API.md §Админ-панель): sports, levels, cities and
/// venues. Records are never physically deleted — <c>DELETE</c> deactivates them and is refused while the
/// record is referenced by existing games/users, so history stays consistent.
/// Every mutation writes an <c>AuditLog</c> entry (BUSINESS_RULES R35).
/// </summary>
public sealed class AdminCatalogService
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public AdminCatalogService(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    // ---------------------------------------------------------------- sports

    public async Task<IReadOnlyList<AdminSportDto>> GetSportsAsync(bool includeInactive = true,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Sports.AsNoTracking();
        if (!includeInactive) query = query.Where(s => s.IsActive);

        return await query
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .Select(s => new AdminSportDto(s.Id, s.Code, s.Name, s.Description, s.IconName, s.SortOrder,
                s.IsActive,
                s.Levels.Count,
                _db.Games.Count(g => g.SportId == s.Id),
                s.CreatedAt, s.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminSportDto> CreateSportAsync(CreateSportRequest request,
        CancellationToken cancellationToken = default)
    {
        var code = RequireText(request.Code, "code", 64).ToLowerInvariant();
        var name = RequireText(request.Name, "name", 128);
        if (await _db.Sports.AnyAsync(s => s.Code == code, cancellationToken))
        {
            throw AppExceptions.Conflict("Вид спорта с таким кодом уже существует.");
        }

        var sport = new Sport
        {
            Code = code,
            Name = name,
            Description = TrimOrNull(request.Description, 2000),
            IconName = TrimOrNull(request.IconName, 64),
            SortOrder = request.SortOrder ?? await NextSportSortOrderAsync(cancellationToken),
            IsActive = request.IsActive ?? true
        };
        _db.Sports.Add(sport);
        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.sport.create", "Sport", sport.Id,
            new { sport.Code, sport.Name, sport.IsActive }, cancellationToken);

        return await GetSportAsync(sport.Id, cancellationToken);
    }

    public async Task<AdminSportDto> UpdateSportAsync(Guid id, UpdateSportRequest request,
        CancellationToken cancellationToken = default)
    {
        var sport = await _db.Sports.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
                    ?? throw AppExceptions.NotFound("Вид спорта не найден.");

        if (request.Name is not null) sport.Name = RequireText(request.Name, "name", 128);
        if (request.Description is not null) sport.Description = TrimOrNull(request.Description, 2000);
        if (request.IconName is not null) sport.IconName = TrimOrNull(request.IconName, 64);
        if (request.SortOrder is not null) sport.SortOrder = request.SortOrder.Value;
        if (request.IsActive is not null) sport.IsActive = request.IsActive.Value;

        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.sport.update", "Sport", sport.Id,
            new { sport.Name, sport.IsActive, sport.SortOrder }, cancellationToken);

        return await GetSportAsync(sport.Id, cancellationToken);
    }

    /// <summary>Soft delete: refused while games/templates/users still reference the sport.</summary>
    public async Task DeleteSportAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var sport = await _db.Sports.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
                    ?? throw AppExceptions.NotFound("Вид спорта не найден.");

        var used = await _db.Games.AnyAsync(g => g.SportId == id, cancellationToken)
                   || await _db.GameTemplates.AnyAsync(t => t.SportId == id, cancellationToken)
                   || await _db.UserSports.AnyAsync(us => us.SportId == id, cancellationToken);
        if (used)
        {
            throw AppExceptions.Conflict(
                "Вид спорта используется играми или профилями пользователей: деактивируйте его (isActive=false) вместо удаления.");
        }

        sport.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.sport.deactivate", "Sport", sport.Id, new { sport.Code }, cancellationToken);
    }

    private async Task<AdminSportDto> GetSportAsync(Guid id, CancellationToken cancellationToken)
    {
        var sports = await GetSportsAsync(true, cancellationToken);
        return sports.FirstOrDefault(s => s.Id == id)
               ?? throw AppExceptions.NotFound("Вид спорта не найден.");
    }

    private async Task<int> NextSportSortOrderAsync(CancellationToken cancellationToken) =>
        await _db.Sports.AnyAsync(cancellationToken)
            ? await _db.Sports.MaxAsync(s => s.SortOrder, cancellationToken) + 1
            : 1;

    // ---------------------------------------------------------------- sport levels

    public async Task<IReadOnlyList<AdminSportLevelDto>> GetLevelsAsync(Guid sportId,
        CancellationToken cancellationToken = default)
    {
        await RequireSportAsync(sportId, cancellationToken);

        return await _db.SportLevels.AsNoTracking()
            .Where(l => l.SportId == sportId)
            .OrderBy(l => l.SortOrder).ThenBy(l => l.Name)
            .Select(l => new AdminSportLevelDto(l.Id, l.SportId, l.Name, l.Description, l.SortOrder, l.IsActive,
                _db.Games.Count(g => g.LevelId == l.Id), l.CreatedAt, l.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminSportLevelDto> CreateLevelAsync(Guid sportId, CreateSportLevelRequest request,
        CancellationToken cancellationToken = default)
    {
        var sport = await RequireSportAsync(sportId, cancellationToken);
        var name = RequireText(request.Name, "name", 128);

        if (await _db.SportLevels.AnyAsync(l => l.SportId == sportId && l.Name == name, cancellationToken))
        {
            throw AppExceptions.Conflict("Уровень с таким названием уже существует для этого вида спорта.");
        }

        var level = new SportLevel
        {
            SportId = sportId,
            Name = name,
            Description = TrimOrNull(request.Description, 2000),
            SortOrder = request.SortOrder
                        ?? (await _db.SportLevels.AnyAsync(l => l.SportId == sportId, cancellationToken)
                            ? await _db.SportLevels.Where(l => l.SportId == sportId)
                                .MaxAsync(l => l.SortOrder, cancellationToken) + 1
                            : 1),
            IsActive = request.IsActive ?? true
        };
        _db.SportLevels.Add(level);
        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.level.create", "SportLevel", level.Id,
            new { sportId, sport.Code, level.Name }, cancellationToken);

        return await GetLevelAsync(sportId, level.Id, cancellationToken);
    }

    public async Task<AdminSportLevelDto> UpdateLevelAsync(Guid sportId, Guid levelId,
        UpdateSportLevelRequest request, CancellationToken cancellationToken = default)
    {
        var level = await _db.SportLevels.FirstOrDefaultAsync(l => l.Id == levelId && l.SportId == sportId,
                        cancellationToken)
                    ?? throw AppExceptions.NotFound("Уровень вида спорта не найден.");

        if (request.Name is not null) level.Name = RequireText(request.Name, "name", 128);
        if (request.Description is not null) level.Description = TrimOrNull(request.Description, 2000);
        if (request.SortOrder is not null) level.SortOrder = request.SortOrder.Value;
        if (request.IsActive is not null) level.IsActive = request.IsActive.Value;

        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.level.update", "SportLevel", level.Id,
            new { sportId, level.Name, level.IsActive }, cancellationToken);

        return await GetLevelAsync(sportId, level.Id, cancellationToken);
    }

    public async Task DeleteLevelAsync(Guid sportId, Guid levelId, CancellationToken cancellationToken = default)
    {
        var level = await _db.SportLevels.FirstOrDefaultAsync(l => l.Id == levelId && l.SportId == sportId,
                        cancellationToken)
                    ?? throw AppExceptions.NotFound("Уровень вида спорта не найден.");

        var used = await _db.Games.AnyAsync(g => g.LevelId == levelId, cancellationToken)
                   || await _db.GameTemplates.AnyAsync(t => t.LevelId == levelId, cancellationToken)
                   || await _db.UserSports.AnyAsync(us => us.LevelId == levelId, cancellationToken);
        if (used)
        {
            throw AppExceptions.Conflict(
                "Уровень используется играми или профилями пользователей: деактивируйте его (isActive=false) вместо удаления.");
        }

        level.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.level.deactivate", "SportLevel", level.Id, new { sportId, level.Name },
            cancellationToken);
    }

    private async Task<AdminSportLevelDto> GetLevelAsync(Guid sportId, Guid levelId,
        CancellationToken cancellationToken)
    {
        var levels = await GetLevelsAsync(sportId, cancellationToken);
        return levels.FirstOrDefault(l => l.Id == levelId)
               ?? throw AppExceptions.NotFound("Уровень вида спорта не найден.");
    }

    private async Task<Sport> RequireSportAsync(Guid sportId, CancellationToken cancellationToken) =>
        await _db.Sports.FirstOrDefaultAsync(s => s.Id == sportId, cancellationToken)
        ?? throw AppExceptions.NotFound("Вид спорта не найден.");

    // ---------------------------------------------------------------- cities

    public async Task<IReadOnlyList<AdminCityDto>> GetCitiesAsync(string? search, bool includeInactive = true,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Cities.AsNoTracking();
        if (!includeInactive) query = query.Where(c => c.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var lowered = search.Trim().ToLowerInvariant();
            query = query.Where(c => EF.Functions.ILike(c.Name, $"%{lowered}%")
                                     || (c.Region != null && EF.Functions.ILike(c.Region, $"%{lowered}%")));
        }

        return await query
            .OrderBy(c => c.Name)
            .Select(c => new AdminCityDto(c.Id, c.Name, c.Region, c.Latitude, c.Longitude, c.IsActive,
                c.Venues.Count,
                _db.Games.Count(g => g.CityId == c.Id),
                c.CreatedAt, c.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminCityDto> CreateCityAsync(CreateCityRequest request,
        CancellationToken cancellationToken = default)
    {
        var name = RequireText(request.Name, "name", 128);
        if (await _db.Cities.AnyAsync(c => c.Name == name, cancellationToken))
        {
            throw AppExceptions.Conflict("Город с таким названием уже существует.");
        }

        var city = new City
        {
            Name = name,
            Region = TrimOrNull(request.Region, 128),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            IsActive = request.IsActive ?? true
        };
        _db.Cities.Add(city);
        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.city.create", "City", city.Id, new { city.Name }, cancellationToken);

        return (await GetCitiesAsync(null, true, cancellationToken)).First(c => c.Id == city.Id);
    }

    public async Task<AdminCityDto> UpdateCityAsync(Guid id, UpdateCityRequest request,
        CancellationToken cancellationToken = default)
    {
        var city = await _db.Cities.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
                   ?? throw AppExceptions.NotFound("Город не найден.");

        if (request.Name is not null) city.Name = RequireText(request.Name, "name", 128);
        if (request.Region is not null) city.Region = TrimOrNull(request.Region, 128);
        if (request.Latitude is not null) city.Latitude = request.Latitude;
        if (request.Longitude is not null) city.Longitude = request.Longitude;
        if (request.IsActive is not null) city.IsActive = request.IsActive.Value;

        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.city.update", "City", city.Id, new { city.Name, city.IsActive },
            cancellationToken);

        return (await GetCitiesAsync(null, true, cancellationToken)).First(c => c.Id == city.Id);
    }

    public async Task DeleteCityAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var city = await _db.Cities.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
                   ?? throw AppExceptions.NotFound("Город не найден.");

        var used = await _db.Venues.AnyAsync(v => v.CityId == id, cancellationToken)
                   || await _db.Games.AnyAsync(g => g.CityId == id, cancellationToken)
                   || await _db.GameTemplates.AnyAsync(t => t.CityId == id, cancellationToken)
                   || await _db.Users.AnyAsync(u => u.CityId == id, cancellationToken);
        if (used)
        {
            throw AppExceptions.Conflict(
                "Город используется площадками, играми или профилями пользователей: деактивируйте его (isActive=false) вместо удаления.");
        }

        city.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.city.deactivate", "City", city.Id, new { city.Name }, cancellationToken);
    }

    // ---------------------------------------------------------------- venues

    public async Task<IReadOnlyList<AdminVenueDto>> GetVenuesAsync(Guid? cityId, string? search,
        bool includeInactive = true, CancellationToken cancellationToken = default)
    {
        var query = _db.Venues.AsNoTracking();
        if (!includeInactive) query = query.Where(v => v.IsActive);
        if (cityId is not null) query = query.Where(v => v.CityId == cityId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var lowered = search.Trim().ToLowerInvariant();
            query = query.Where(v => EF.Functions.ILike(v.Name, $"%{lowered}%")
                                     || EF.Functions.ILike(v.Address, $"%{lowered}%"));
        }

        return await query
            .OrderBy(v => v.City.Name).ThenBy(v => v.Name)
            .Select(v => new AdminVenueDto(v.Id, v.CityId, v.City.Name, v.Name, v.Address, v.Latitude,
                v.Longitude, v.Description, v.ContactInfo, v.IsActive,
                _db.Games.Count(g => g.VenueId == v.Id), v.CreatedAt, v.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminVenueDto> CreateVenueAsync(CreateVenueRequest request,
        CancellationToken cancellationToken = default)
    {
        await RequireCityAsync(request.CityId, cancellationToken);
        var name = RequireText(request.Name, "name", 128);
        var address = RequireText(request.Address, "address", 256);

        var venue = new Venue
        {
            CityId = request.CityId,
            Name = name,
            Address = address,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Description = TrimOrNull(request.Description, 2000),
            ContactInfo = TrimOrNull(request.ContactInfo, 256),
            IsActive = request.IsActive ?? true
        };
        _db.Venues.Add(venue);
        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.venue.create", "Venue", venue.Id,
            new { venue.CityId, venue.Name, venue.Address }, cancellationToken);

        return await GetVenueAsync(venue.Id, cancellationToken);
    }

    public async Task<AdminVenueDto> UpdateVenueAsync(Guid id, UpdateVenueRequest request,
        CancellationToken cancellationToken = default)
    {
        var venue = await _db.Venues.FirstOrDefaultAsync(v => v.Id == id, cancellationToken)
                    ?? throw AppExceptions.NotFound("Площадка не найдена.");

        if (request.CityId is not null)
        {
            await RequireCityAsync(request.CityId.Value, cancellationToken);
            venue.CityId = request.CityId.Value;
        }

        if (request.Name is not null) venue.Name = RequireText(request.Name, "name", 128);
        if (request.Address is not null) venue.Address = RequireText(request.Address, "address", 256);
        if (request.Latitude is not null) venue.Latitude = request.Latitude;
        if (request.Longitude is not null) venue.Longitude = request.Longitude;
        if (request.Description is not null) venue.Description = TrimOrNull(request.Description, 2000);
        if (request.ContactInfo is not null) venue.ContactInfo = TrimOrNull(request.ContactInfo, 256);
        if (request.IsActive is not null) venue.IsActive = request.IsActive.Value;

        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.venue.update", "Venue", venue.Id,
            new { venue.CityId, venue.Name, venue.IsActive }, cancellationToken);

        return await GetVenueAsync(venue.Id, cancellationToken);
    }

    public async Task DeleteVenueAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var venue = await _db.Venues.FirstOrDefaultAsync(v => v.Id == id, cancellationToken)
                    ?? throw AppExceptions.NotFound("Площадка не найдена.");

        var used = await _db.Games.AnyAsync(g => g.VenueId == id, cancellationToken)
                   || await _db.GameTemplates.AnyAsync(t => t.VenueId == id, cancellationToken);
        if (used)
        {
            throw AppExceptions.Conflict(
                "Площадка используется играми или шаблонами: деактивируйте её (isActive=false) вместо удаления.");
        }

        venue.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("catalog.venue.deactivate", "Venue", venue.Id, new { venue.Name }, cancellationToken);
    }

    private async Task<AdminVenueDto> GetVenueAsync(Guid id, CancellationToken cancellationToken)
    {
        var venues = await GetVenuesAsync(null, null, true, cancellationToken);
        return venues.FirstOrDefault(v => v.Id == id)
               ?? throw AppExceptions.NotFound("Площадка не найдена.");
    }

    private async Task RequireCityAsync(Guid cityId, CancellationToken cancellationToken)
    {
        if (!await _db.Cities.AnyAsync(c => c.Id == cityId, cancellationToken))
        {
            throw AppExceptions.NotFound("Город не найден.");
        }
    }

    // ---------------------------------------------------------------- helpers

    private static string RequireText(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw AppExceptions.Validation($"Поле «{field}» обязательно.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw AppExceptions.Validation($"Поле «{field}» не должно превышать {maxLength} символов.");
        }

        return trimmed;
    }

    private static string? TrimOrNull(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength) trimmed = trimmed[..maxLength];
        return trimmed;
    }

    private Task AuditAsync(string action, string entityType, Guid entityId, object details,
        CancellationToken cancellationToken) =>
        _audit.LogAsync(action, entityType, entityId,
            JsonSerializer.Serialize(new { actorUserId = _currentUser.UserId, at = _clock.UtcNow, details },
                AuditJson), cancellationToken);
}

// -------------------------------------------------------------------- admin DTOs

public sealed record AdminSportDto(Guid Id, string Code, string Name, string? Description, string? IconName,
    int SortOrder, bool IsActive, int LevelsCount, int GamesCount, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AdminSportLevelDto(Guid Id, Guid SportId, string Name, string? Description, int SortOrder,
    bool IsActive, int GamesCount, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record AdminCityDto(Guid Id, string Name, string? Region, double? Latitude, double? Longitude,
    bool IsActive, int VenuesCount, int GamesCount, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record AdminVenueDto(Guid Id, Guid CityId, string CityName, string Name, string Address,
    double? Latitude, double? Longitude, string? Description, string? ContactInfo, bool IsActive,
    int GamesCount, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record CreateSportRequest(string? Code, string? Name, string? Description, string? IconName,
    int? SortOrder, bool? IsActive);

public sealed record UpdateSportRequest(string? Name, string? Description, string? IconName, int? SortOrder,
    bool? IsActive);

public sealed record CreateSportLevelRequest(string? Name, string? Description, int? SortOrder, bool? IsActive);

public sealed record UpdateSportLevelRequest(string? Name, string? Description, int? SortOrder, bool? IsActive);

public sealed record CreateCityRequest(string? Name, string? Region, double? Latitude, double? Longitude,
    bool? IsActive);

public sealed record UpdateCityRequest(string? Name, string? Region, double? Latitude, double? Longitude,
    bool? IsActive);

public sealed record CreateVenueRequest(Guid CityId, string? Name, string? Address, double? Latitude,
    double? Longitude, string? Description, string? ContactInfo, bool? IsActive);

public sealed record UpdateVenueRequest(Guid? CityId, string? Name, string? Address, double? Latitude,
    double? Longitude, string? Description, string? ContactInfo, bool? IsActive);
