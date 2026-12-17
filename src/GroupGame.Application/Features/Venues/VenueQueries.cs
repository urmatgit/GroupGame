using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Catalog;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Venues;

/// <summary>Список собственных активных площадок организатора.</summary>
public sealed record GetMyVenuesQuery : IQuery<IReadOnlyList<VenueDto>>;

/// <summary>Занятость площадки на интервале [StartUtc, StartUtc + DurationMinutes).</summary>
public sealed record GetVenueAvailabilityQuery(
    Guid VenueId,
    DateTimeOffset StartUtc,
    int DurationMinutes,
    Guid? ExcludeGameId = null) : IQuery<VenueAvailabilityDto>;

public sealed class GetMyVenuesQueryHandler : IQueryHandler<GetMyVenuesQuery, IReadOnlyList<VenueDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetMyVenuesQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<VenueDto>> HandleAsync(GetMyVenuesQuery query,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        return await _db.Venues.AsNoTracking()
            .Where(venue => venue.OwnerUserId == userId && venue.IsActive)
            .OrderBy(venue => venue.City.Name)
            .ThenBy(venue => venue.Name)
            .Select(venue => new VenueDto(venue.Id, venue.CityId, venue.City.Name, venue.Name, venue.Address,
                venue.Latitude, venue.Longitude, venue.Description, venue.ContactInfo, venue.IsActive,
                venue.OwnerUserId, venue.RentalCost))
            .ToListAsync(cancellationToken);
    }
}

public sealed class GetVenueAvailabilityQueryHandler : IQueryHandler<GetVenueAvailabilityQuery, VenueAvailabilityDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetVenueAvailabilityQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<VenueAvailabilityDto> HandleAsync(GetVenueAvailabilityQuery query,
        CancellationToken cancellationToken)
    {
        var venue = await _db.Venues.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.Id == query.VenueId, cancellationToken)
            ?? throw AppExceptions.NotFound("Площадка не найдена.");

        var isAdmin = _currentUser.IsInRole(SystemRoles.Administrator);
        if (!VenueRules.CanUse(venue, _currentUser.UserId, isAdmin))
        {
            throw AppExceptions.NotFound("Площадка не найдена.");
        }

        var durationMinutes = VenueValidation.EnsureDuration(query.DurationMinutes);
        var endUtc = query.StartUtc.AddMinutes(durationMinutes);
        var conflicts = await VenueAvailabilityGuard.FindConflictsAsync(_db, query.VenueId, query.StartUtc, endUtc,
            query.ExcludeGameId, cancellationToken);

        return new VenueAvailabilityDto(query.VenueId, query.StartUtc, endUtc, conflicts.Count == 0, conflicts);
    }
}

/// <summary>Разделяемые чтения для команд/запросов площадок.</summary>
internal static class VenueQueries
{
    public static async Task<City> RequireCityAsync(IAppDbContext db, Guid cityId, CancellationToken cancellationToken)
    {
        var city = await db.Cities.FirstOrDefaultAsync(entity => entity.Id == cityId, cancellationToken)
                   ?? throw AppExceptions.Validation("Город не найден.");
        if (!city.IsActive) throw AppExceptions.Validation("Город недоступен.");
        return city;
    }
}
