using GroupGame.Domain.Entities;

namespace GroupGame.Application.Features.Catalog;

/// <summary>Contract of the public reference-data API (docs/API.md §Справочники).</summary>
public sealed record SportDto(Guid Id, string Code, string Name, string? Description, string? IconName,
    int SortOrder, bool IsActive = true);

public sealed record SportLevelDto(Guid Id, Guid SportId, string Name, string? Description, int SortOrder,
    bool IsActive = true);

public sealed record CityDto(Guid Id, string Name, string? Region, double? Latitude, double? Longitude);

public sealed record VenueDto(Guid Id, Guid CityId, string CityName, string Name, string Address,
    double? Latitude, double? Longitude, string? Description, string? ContactInfo, bool IsActive = true,
    Guid? OwnerUserId = null, decimal RentalCost = 0m);

public sealed record EntitlementDto(Guid Id, string Code, string Name, string? Description);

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
            venue.Latitude, venue.Longitude, venue.Description, venue.ContactInfo, venue.IsActive,
            venue.OwnerUserId, venue.RentalCost);
}
