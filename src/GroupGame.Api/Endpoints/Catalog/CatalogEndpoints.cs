using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Catalog;
using GroupGame.Application.Features.Venues;

namespace GroupGame.Api.Endpoints.Catalog;

/// <summary>
/// Public reference data (docs/API.md §Справочники): active sports, their levels, cities, venues and the
/// entitlement catalogue. Endpoints only dispatch queries; no business logic lives here.
/// </summary>
public sealed class CatalogEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var sports = app.MapApiGroup("sports", "Справочники");
        sports.MapGet("", async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetSportsQuery, IReadOnlyList<SportDto>>(
                new GetSportsQuery(), cancellationToken)));
        sports.MapGet("/{id:guid}/levels", async (Guid id, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetSportLevelsQuery, IReadOnlyList<SportLevelDto>>(
                new GetSportLevelsQuery(id), cancellationToken)));

        var cities = app.MapApiGroup("cities", "Справочники");
        cities.MapGet("", async (string? search, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetCitiesQuery, IReadOnlyList<CityDto>>(
                new GetCitiesQuery(search), cancellationToken)));

        var venues = app.MapApiGroup("venues", "Справочники");
        // Анонимный клиент видит только площадки платформы; авторизованный организатор — ещё и свои личные.
        venues.MapGet("", async (Guid? cityId, string? search, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetVenuesQuery, IReadOnlyList<VenueDto>>(
                new GetVenuesQuery(cityId, search), cancellationToken)));
        venues.MapGet("/{id:guid}", async (Guid id, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetVenueByIdQuery, VenueDto>(
                new GetVenueByIdQuery(id), cancellationToken)));

        // ---- Личные площадки организатора (ТЗ: залы, доступные только владельцу) ----
        venues.MapGet("/my", async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.QueryAsync<GetMyVenuesQuery, IReadOnlyList<VenueDto>>(
                    new GetMyVenuesQuery(), cancellationToken)))
            .RequireAuthorization("RequireUser");

        venues.MapPost("", async (CreateVenueCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            {
                var created = await dispatcher.SendAsync<CreateVenueCommand, VenueDto>(command, cancellationToken);
                return Results.Created($"/api/venues/{created.Id}", created);
            })
            .RequireAuthorization("RequireUser");

        venues.MapPut("/{id:guid}", async (Guid id, UpdateVenueCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<UpdateVenueCommand, VenueDto>(
                command with { VenueId = id }, cancellationToken)))
            .RequireAuthorization("RequireUser");

        venues.MapDelete("/{id:guid}", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            {
                await dispatcher.SendAsync(new DeleteVenueCommand(id), cancellationToken);
                return Results.NoContent();
            })
            .RequireAuthorization("RequireUser");

        // Занятость зала: UI запрещает выбрать площадку, если на этот интервал уже есть игра.
        venues.MapGet("/{id:guid}/availability", async (Guid id, DateTimeOffset startUtc, int durationMinutes,
                Guid? excludeGameId, IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetVenueAvailabilityQuery, VenueAvailabilityDto>(
                new GetVenueAvailabilityQuery(id, startUtc, durationMinutes, excludeGameId), cancellationToken)))
            .RequireAuthorization("RequireUser");

        var entitlements = app.MapApiGroup("entitlements", "Справочники");
        entitlements.MapGet("", async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetEntitlementsQuery, IReadOnlyList<EntitlementDto>>(
                new GetEntitlementsQuery(), cancellationToken)));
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

        sports.MapGet("", async (bool? includeInactive, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminSportsQuery, IReadOnlyList<AdminSportDto>>(
                new GetAdminSportsQuery(includeInactive ?? true), cancellationToken)));
        sports.MapPost("", async (CreateSportCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            var created = await dispatcher.SendAsync<CreateSportCommand, AdminSportDto>(command,
                cancellationToken);
            return Results.Created($"/api/admin/sports/{created.Id}", created);
        });
        sports.MapPut("/{id:guid}", async (Guid id, UpdateSportCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<UpdateSportCommand, AdminSportDto>(
                command with { SportId = id }, cancellationToken)));
        sports.MapDelete("/{id:guid}", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync(new DeleteSportCommand(id), cancellationToken);
            return Results.NoContent();
        });

        sports.MapGet("/{sportId:guid}/levels", async (Guid sportId, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminSportLevelsQuery,
                IReadOnlyList<AdminSportLevelDto>>(new GetAdminSportLevelsQuery(sportId), cancellationToken)));
        sports.MapPost("/{sportId:guid}/levels", async (Guid sportId, CreateSportLevelCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var created = await dispatcher.SendAsync<CreateSportLevelCommand, AdminSportLevelDto>(
                command with { SportId = sportId }, cancellationToken);
            return Results.Created($"/api/admin/sports/{sportId}/levels/{created.Id}", created);
        });
        sports.MapPut("/{sportId:guid}/levels/{levelId:guid}", async (Guid sportId, Guid levelId,
                UpdateSportLevelCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<UpdateSportLevelCommand, AdminSportLevelDto>(
                command with { SportId = sportId, LevelId = levelId }, cancellationToken)));
        sports.MapDelete("/{sportId:guid}/levels/{levelId:guid}", async (Guid sportId, Guid levelId,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync(new DeleteSportLevelCommand(sportId, levelId), cancellationToken);
            return Results.NoContent();
        });

        var cities = app.MapApiGroup("admin/cities", "Админ: справочники")
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        cities.MapGet("", async (string? search, bool? includeInactive, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminCitiesQuery, IReadOnlyList<AdminCityDto>>(
                new GetAdminCitiesQuery(search, includeInactive ?? true), cancellationToken)));
        cities.MapPost("", async (CreateCityCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            var created = await dispatcher.SendAsync<CreateCityCommand, AdminCityDto>(command,
                cancellationToken);
            return Results.Created($"/api/admin/cities/{created.Id}", created);
        });
        cities.MapGet("/{id:guid}", async (Guid id, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminCityQuery, AdminCityDto>(
                new GetAdminCityQuery(id), cancellationToken)));
        cities.MapPut("/{id:guid}", async (Guid id, UpdateCityCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<UpdateCityCommand, AdminCityDto>(
                command with { CityId = id }, cancellationToken)));
        cities.MapDelete("/{id:guid}", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync(new DeleteCityCommand(id), cancellationToken);
            return Results.NoContent();
        });

        var venues = app.MapApiGroup("admin/venues", "Админ: справочники")
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        venues.MapGet("", async (Guid? cityId, string? search, bool? includeInactive,
                IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminVenuesQuery, IReadOnlyList<AdminVenueDto>>(
                new GetAdminVenuesQuery(cityId, search, includeInactive ?? true), cancellationToken)));
        venues.MapPost("", async (CreateAdminVenueCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            var created = await dispatcher.SendAsync<CreateAdminVenueCommand, AdminVenueDto>(command,
                cancellationToken);
            return Results.Created($"/api/admin/venues/{created.Id}", created);
        });
        venues.MapPut("/{id:guid}", async (Guid id, UpdateAdminVenueCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<UpdateAdminVenueCommand, AdminVenueDto>(
                command with { VenueId = id }, cancellationToken)));
        venues.MapDelete("/{id:guid}", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync(new DeleteAdminVenueCommand(id), cancellationToken);
            return Results.NoContent();
        });
    }
}
