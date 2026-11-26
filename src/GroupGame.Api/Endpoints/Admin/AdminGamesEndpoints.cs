using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Admin;
using GroupGame.Application.Features.Subscriptions;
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

        // Ручное управление подписками пользователя — только администратор (ТЗ §15, §14.3).
        subscriptions.MapGet("/users/{userId:guid}", async (Guid userId, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetUserSubscriptionsQuery,
                IReadOnlyList<AdminSubscriptionDto>>(new GetUserSubscriptionsQuery(userId), cancellationToken)))
            .WithName("AdminSubscriptionsGetForUser")
            .WithSummary("Все подписки пользователя");

        subscriptions.MapPost("/activate", async (ActivateUserSubscriptionCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<ActivateUserSubscriptionCommand, AdminSubscriptionDto>(
                command, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator)
            .WithName("AdminSubscriptionsActivate")
            .WithSummary("Вручную активировать подписку пользователю");

        subscriptions.MapPost("/{id:guid}/pause", async (Guid id, PauseUserSubscriptionCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<PauseUserSubscriptionCommand, AdminSubscriptionDto>(
                command with { SubscriptionId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator)
            .WithName("AdminSubscriptionsPause")
            .WithSummary("Приостановить подписку пользователя");

        subscriptions.MapPost("/{id:guid}/resume", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<ResumeUserSubscriptionCommand, AdminSubscriptionDto>(
                new ResumeUserSubscriptionCommand(id), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator)
            .WithName("AdminSubscriptionsResume")
            .WithSummary("Снять приостановку подписки");

        // Подтверждение/отклонение оплаты, прошедшей через симулятор внешнего платёжного сервиса.
        subscriptions.MapPost("/{id:guid}/confirm-payment", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<ConfirmSubscriptionPaymentCommand, AdminSubscriptionDto>(
                new ConfirmSubscriptionPaymentCommand(id), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator)
            .WithName("AdminSubscriptionsConfirmPayment")
            .WithSummary("Подтвердить оплату подписки и активировать её");

        subscriptions.MapPost("/{id:guid}/reject-payment", async (Guid id,
                RejectSubscriptionPaymentCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<RejectSubscriptionPaymentCommand, AdminSubscriptionDto>(
                command with { SubscriptionId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator)
            .WithName("AdminSubscriptionsRejectPayment")
            .WithSummary("Отклонить оплату подписки");

        subscriptions.MapDelete("/{id:guid}", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            {
                await dispatcher.SendAsync<DeleteUserSubscriptionCommand>(
                    new DeleteUserSubscriptionCommand(id), cancellationToken);
                return Results.NoContent();
            })
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator)
            .WithName("AdminSubscriptionsDelete")
            .WithSummary("Удалить подписку пользователя");
    }
}
