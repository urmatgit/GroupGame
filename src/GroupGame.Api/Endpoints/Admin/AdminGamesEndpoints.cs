using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Admin;
using GroupGame.Domain.Enums;

namespace GroupGame.Api.Endpoints.Admin;

/// <summary>Admin games, templates and subscriptions (docs/API.md §Админ-панель).</summary>
public sealed class AdminGamesEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var games = app.MapApiGroup("admin/games", "Админ: игры")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        games.MapGet("", async (int? page, int? pageSize, GameStatus? status, Guid? sportId, Guid? cityId,
                Guid? organizerId, Guid? venueId, string? search, DateTimeOffset? from, DateTimeOffset? to,
                AdminGamesService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.GetGamesAsync(PageQuery.Of(page, pageSize), status, sportId, cityId,
                organizerId, venueId, search, from, to, cancellationToken)));

        games.MapGet("/{id:guid}", async (Guid id, AdminGamesService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetGameAsync(id, cancellationToken)));

        games.MapPost("/{id:guid}/cancel", async (Guid id, AdminCancelGameRequest request,
                AdminGamesService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.CancelGameAsync(id, request, cancellationToken)));

        var templates = app.MapApiGroup("admin/game-templates", "Админ: шаблоны")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        templates.MapGet("", async (int? page, int? pageSize, Guid? organizerId, Guid? sportId,
                TemplateStatus? status, string? search, AdminGamesService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetTemplatesAsync(PageQuery.Of(page, pageSize), organizerId, sportId,
                status, search, cancellationToken)));

        var subscriptions = app.MapApiGroup("admin/subscriptions", "Админ: подписки")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        subscriptions.MapGet("", async (int? page, int? pageSize, SubscriptionStatus? status, Guid? planId,
                Guid? userId, AdminGamesService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.GetSubscriptionsAsync(PageQuery.Of(page, pageSize), status, planId, userId,
                cancellationToken)));
    }
}
