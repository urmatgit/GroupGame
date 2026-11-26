using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Cqrs;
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

        plans.MapGet("", async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminPlansQuery, IReadOnlyList<AdminPlanDto>>(
                new GetAdminPlansQuery(), cancellationToken)));

        plans.MapPost("", async (CreateAdminPlanCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            var created = await dispatcher.SendAsync<CreateAdminPlanCommand, AdminPlanDto>(command,
                cancellationToken);
            return Results.Created($"/api/admin/plans/{created.Id}", created);
        }).RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        plans.MapPut("/{id:guid}", async (Guid id, UpdateAdminPlanCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<UpdateAdminPlanCommand, AdminPlanDto>(
                command with { PlanId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        plans.MapDelete("/{id:guid}", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync(new DeleteAdminPlanCommand(id), cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        plans.MapPut("/{id:guid}/entitlements", async (Guid id, SetAdminPlanEntitlementsCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<SetAdminPlanEntitlementsCommand, AdminPlanDto>(
                command with { PlanId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);
    }
}
