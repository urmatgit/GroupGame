using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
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
                IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminGamesQuery, PagedResult<AdminGameListItemDto>>(
                new GetAdminGamesQuery(page, pageSize, status, sportId, cityId, organizerId, venueId, search,
                    from, to), cancellationToken)));

        games.MapGet("/{id:guid}", async (Guid id, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminGameQuery, AdminGameDetailDto>(
                new GetAdminGameQuery(id), cancellationToken)));

        games.MapPost("/{id:guid}/cancel", async (Guid id, CancelAdminGameCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<CancelAdminGameCommand, AdminGameDetailDto>(
                command with { GameId = id }, cancellationToken)));

        var templates = app.MapApiGroup("admin/game-templates", "Админ: шаблоны")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        templates.MapGet("", async (int? page, int? pageSize, Guid? organizerId, Guid? sportId,
                TemplateStatus? status, string? search, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminGameTemplatesQuery,
                PagedResult<AdminGameTemplateDto>>(
                new GetAdminGameTemplatesQuery(page, pageSize, organizerId, sportId, status, search),
                cancellationToken)));

        var subscriptions = app.MapApiGroup("admin/subscriptions", "Админ: подписки")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        subscriptions.MapGet("", async (int? page, int? pageSize, SubscriptionStatus? status, Guid? planId,
                Guid? userId, IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminSubscriptionsQuery,
                PagedResult<AdminSubscriptionDto>>(
                new GetAdminSubscriptionsQuery(page, pageSize, status, planId, userId), cancellationToken)));
    }
}
