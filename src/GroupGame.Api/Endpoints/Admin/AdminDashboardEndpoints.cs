using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Admin;

namespace GroupGame.Api.Endpoints.Admin;

/// <summary>Dashboard KPI/trends and the statistics series (docs/API.md §Админ-панель).</summary>
public sealed class AdminDashboardEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var dashboard = app.MapApiGroup("admin/dashboard", "Админ: дашборд")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);
        dashboard.MapGet("", async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminDashboardQuery, AdminDashboardDto>(
                new GetAdminDashboardQuery(), cancellationToken)));

        var stats = app.MapApiGroup("admin/stats", "Админ: статистика")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);
        stats.MapGet("", async (DateOnly? from, DateOnly? to, string? groupBy,
                IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminStatsQuery, AdminStatsDto>(
                new GetAdminStatsQuery(from, to, groupBy), cancellationToken)));
    }
}
