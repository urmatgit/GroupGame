using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Features.Admin;

namespace GroupGame.Api.Endpoints.Admin;

/// <summary>
/// Subscription plans CRUD + plan entitlements (docs/API.md §Админ-панель). Reading is available to
/// moderators; changing prices/rights is an administrator action.
/// </summary>
public sealed class AdminPlansEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var plans = app.MapApiGroup("admin/plans", "Админ: тарифы")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        plans.MapGet("", async (AdminPlansService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.GetPlansAsync(cancellationToken)));

        plans.MapPost("", async (CreatePlanRequest request, AdminPlansService service,
                CancellationToken cancellationToken) =>
        {
            var created = await service.CreatePlanAsync(request, cancellationToken);
            return Results.Created($"/api/admin/plans/{created.Id}", created);
        }).RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        plans.MapPut("/{id:guid}", async (Guid id, UpdatePlanRequest request, AdminPlansService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.UpdatePlanAsync(id, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        plans.MapDelete("/{id:guid}", async (Guid id, AdminPlansService service,
                CancellationToken cancellationToken) =>
        {
            await service.DeletePlanAsync(id, cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        plans.MapPut("/{id:guid}/entitlements", async (Guid id, UpdatePlanEntitlementsRequest request,
                AdminPlansService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.SetEntitlementsAsync(id, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);
    }
}
