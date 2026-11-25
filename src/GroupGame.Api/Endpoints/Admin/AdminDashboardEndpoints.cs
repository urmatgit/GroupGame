using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Features.Admin;

namespace GroupGame.Api.Endpoints.Admin;

/// <summary>Dashboard KPI/trends and the statistics series (docs/API.md §Админ-панель).</summary>
public sealed class AdminDashboardEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var dashboard = app.MapApiGroup("admin/dashboard", "Админ: дашборд")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);
        dashboard.MapGet("", async (AdminDashboardService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.GetDashboardAsync(cancellationToken)));

        var stats = app.MapApiGroup("admin/stats", "Админ: статистика")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);
        stats.MapGet("", async (DateOnly? from, DateOnly? to, string? groupBy,
                AdminDashboardService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.GetStatsAsync(from, to, groupBy, cancellationToken)));
    }
}
