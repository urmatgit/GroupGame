using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Catalog;
using GroupGame.Application.Features.Venues;

namespace GroupGame.Api.Endpoints.Catalog;

/// <summary>
/// Public reference data (docs/API.md §Справочники): active sports, their levels, cities, venues and the
/// entitlement catalogue. No authentication: the mobile client renders these lists before sign-in.
/// </summary>
public sealed class CatalogEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var sports = app.MapApiGroup("sports", "Справочники");
        sports.MapGet("", async (CatalogQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.GetSportsAsync(cancellationToken: cancellationToken)));
        sports.MapGet("/{id:guid}/levels", async (Guid id, CatalogQueries queries,
                CancellationToken cancellationToken) =>
            Results.Ok(await queries.GetLevelsAsync(id, cancellationToken)));

        var cities = app.MapApiGroup("cities", "Справочники");
        cities.MapGet("", async (string? search, CatalogQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.GetCitiesAsync(search, cancellationToken)));

        var venues = app.MapApiGroup("venues", "Справочники");
        // Анонимный клиент видит только площадки платформы; авторизованный организатор — ещё и свои личные.
        venues.MapGet("", async (Guid? cityId, string? search, CatalogQueries queries, ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            Results.Ok(await queries.GetVenuesAsync(cityId, search, currentUser.UserId, cancellationToken)));
        venues.MapGet("/{id:guid}", async (Guid id, CatalogQueries queries, ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            Results.Ok(await queries.GetVenueAsync(id, currentUser.UserId,
                currentUser.IsInRole(SystemRoles.Administrator), cancellationToken)));

        // ---- Личные площадки организатора (ТЗ: залы, доступные только владельцу) ----
        venues.MapGet("/my", async (VenueService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetMineAsync(cancellationToken)))
            .RequireAuthorization("RequireUser");

        venues.MapPost("", async (CreateOrganizerVenueRequest request, VenueService service,
                CancellationToken cancellationToken) =>
            {
                var created = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"/api/venues/{created.Id}", created);
            })
            .RequireAuthorization("RequireUser");

        venues.MapPut("/{id:guid}", async (Guid id, UpdateOrganizerVenueRequest request, VenueService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.UpdateAsync(id, request, cancellationToken)))
            .RequireAuthorization("RequireUser");

        venues.MapDelete("/{id:guid}", async (Guid id, VenueService service,
                CancellationToken cancellationToken) =>
            {
                await service.DeleteAsync(id, cancellationToken);
                return Results.NoContent();
            })
            .RequireAuthorization("RequireUser");

        // Занятость зала: UI запрещает выбрать площадку, если на этот интервал уже есть игра.
        venues.MapGet("/{id:guid}/availability", async (Guid id, DateTimeOffset startUtc, int durationMinutes,
                Guid? excludeGameId, VenueService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAvailabilityAsync(id, startUtc, durationMinutes, excludeGameId,
                cancellationToken)))
            .RequireAuthorization("RequireUser");

        var entitlements = app.MapApiGroup("entitlements", "Справочники");
        entitlements.MapGet("", async (CatalogQueries queries, CancellationToken cancellationToken) =>
            Results.Ok(await queries.GetEntitlementsAsync(cancellationToken)));
    }
}

/// <summary>
/// Admin maintenance of reference data: sports, levels, cities and venues.
/// <c>DELETE</c> deactivates (<c>isActive=false</c>) and is refused while the record is in use.
/// Administrator only — the catalogue drives every game/plan contract on the platform.
/// </summary>
public sealed class AdminCatalogEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var sports = app.MapApiGroup("admin/sports", "Админ: справочники")
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        sports.MapGet("", async (bool? includeInactive, AdminCatalogService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetSportsAsync(includeInactive ?? true, cancellationToken)));
        sports.MapPost("", async (CreateSportRequest request, AdminCatalogService service,
                CancellationToken cancellationToken) =>
        {
            var created = await service.CreateSportAsync(request, cancellationToken);
            return Results.Created($"/api/admin/sports/{created.Id}", created);
        });
        sports.MapPut("/{id:guid}", async (Guid id, UpdateSportRequest request, AdminCatalogService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.UpdateSportAsync(id, request, cancellationToken)));
        sports.MapDelete("/{id:guid}", async (Guid id, AdminCatalogService service,
                CancellationToken cancellationToken) =>
        {
            await service.DeleteSportAsync(id, cancellationToken);
            return Results.NoContent();
        });

        sports.MapGet("/{sportId:guid}/levels", async (Guid sportId, AdminCatalogService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetLevelsAsync(sportId, cancellationToken)));
        sports.MapPost("/{sportId:guid}/levels", async (Guid sportId, CreateSportLevelRequest request,
                AdminCatalogService service, CancellationToken cancellationToken) =>
        {
            var created = await service.CreateLevelAsync(sportId, request, cancellationToken);
            return Results.Created($"/api/admin/sports/{sportId}/levels/{created.Id}", created);
        });
        sports.MapPut("/{sportId:guid}/levels/{levelId:guid}", async (Guid sportId, Guid levelId,
                UpdateSportLevelRequest request, AdminCatalogService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.UpdateLevelAsync(sportId, levelId, request, cancellationToken)));
        sports.MapDelete("/{sportId:guid}/levels/{levelId:guid}", async (Guid sportId, Guid levelId,
                AdminCatalogService service, CancellationToken cancellationToken) =>
        {
            await service.DeleteLevelAsync(sportId, levelId, cancellationToken);
            return Results.NoContent();
        });

        var cities = app.MapApiGroup("admin/cities", "Админ: справочники")
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        cities.MapGet("", async (string? search, bool? includeInactive, AdminCatalogService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetCitiesAsync(search, includeInactive ?? true, cancellationToken)));
        cities.MapPost("", async (CreateCityRequest request, AdminCatalogService service,
                CancellationToken cancellationToken) =>
        {
            var created = await service.CreateCityAsync(request, cancellationToken);
            return Results.Created($"/api/admin/cities/{created.Id}", created);
        });
        cities.MapGet("/{id:guid}", async (Guid id, AdminCatalogService service,
                CancellationToken cancellationToken) =>
        {
            var all = await service.GetCitiesAsync(null, true, cancellationToken);
            var city = all.FirstOrDefault(item => item.Id == id);
            return city is null ? Results.NotFound() : Results.Ok(city);
        });
        cities.MapPut("/{id:guid}", async (Guid id, UpdateCityRequest request, AdminCatalogService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.UpdateCityAsync(id, request, cancellationToken)));
        cities.MapDelete("/{id:guid}", async (Guid id, AdminCatalogService service,
                CancellationToken cancellationToken) =>
        {
            await service.DeleteCityAsync(id, cancellationToken);
            return Results.NoContent();
        });

        var venues = app.MapApiGroup("admin/venues", "Админ: справочники")
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        venues.MapGet("", async (Guid? cityId, string? search, bool? includeInactive,
                AdminCatalogService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.GetVenuesAsync(cityId, search, includeInactive ?? true,
                cancellationToken)));
        venues.MapPost("", async (CreateVenueRequest request, AdminCatalogService service,
                CancellationToken cancellationToken) =>
        {
            var created = await service.CreateVenueAsync(request, cancellationToken);
            return Results.Created($"/api/admin/venues/{created.Id}", created);
        });
        venues.MapPut("/{id:guid}", async (Guid id, UpdateVenueRequest request, AdminCatalogService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.UpdateVenueAsync(id, request, cancellationToken)));
        venues.MapDelete("/{id:guid}", async (Guid id, AdminCatalogService service,
                CancellationToken cancellationToken) =>
        {
            await service.DeleteVenueAsync(id, cancellationToken);
            return Results.NoContent();
        });
    }
}
