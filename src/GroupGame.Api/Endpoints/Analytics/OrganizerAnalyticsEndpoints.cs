using GroupGame.Api.Infrastructure;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Analytics;

namespace GroupGame.Api.Endpoints.Analytics;

/// <summary>Аналитика заработка организатора за период (только свои игры).</summary>
public sealed class OrganizerAnalyticsEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var analytics = app.MapApiGroup("organizer/analytics", "Организатор: аналитика")
            .RequireAuthorization("RequireUser");

        analytics.MapGet("", async (DateOnly? from, DateOnly? to, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<OrganizerAnalyticsQuery, OrganizerAnalyticsDto>(
                new OrganizerAnalyticsQuery(from, to), cancellationToken)))
            .WithName("GetOrganizerAnalytics")
            .WithSummary("Аналитика заработка организатора за период (?from=YYYY-MM-DD&to=YYYY-MM-DD)");
    }
}
