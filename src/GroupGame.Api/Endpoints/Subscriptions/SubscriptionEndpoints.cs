using GroupGame.Api.Infrastructure;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Subscriptions;

namespace GroupGame.Api.Endpoints.Subscriptions;

/// <summary>Тарифы, подписка и вебхук платёжного провайдера (ТЗ §15, docs/API.md).</summary>
public sealed class SubscriptionEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapApiGroup("subscriptions", "Subscriptions");

        group.MapGet("/plans",
                async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.QueryAsync<GetSubscriptionPlansQuery,
                        IReadOnlyList<SubscriptionPlanDto>>(new GetSubscriptionPlansQuery(), cancellationToken)))
            .WithName("SubscriptionsGetPlans")
            .WithSummary("Каталог тарифов с правами");

        group.MapGet("/me",
                async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.QueryAsync<GetMySubscriptionQuery, MySubscriptionDto>(
                        new GetMySubscriptionQuery(), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("SubscriptionsGetMine")
            .WithSummary("Текущая подписка, права и их использование");

        group.MapPost("/checkout",
                async (CheckoutCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<CheckoutCommand, SubscriptionDto>(command,
                        cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .RequireRateLimiting(ServiceRegistration.RateLimitAuth)
            .WithName("SubscriptionsCheckout")
            .WithSummary("Тестовая активация тарифа (MVP, без реального платежа)");

        group.MapPost("/cancel",
                async (CancelSubscriptionCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<CancelSubscriptionCommand, SubscriptionDto>(command,
                        cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("SubscriptionsCancel")
            .WithSummary("Отмена автопродления подписки");

        // Демо-оплата на странице-симуляторе внешнего сервиса: переводит подписку в
        // PendingApproval — финально активирует администратор подтверждением.
        group.MapPost("/{id:guid}/simulate-payment",
                async (Guid id, ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<SimulateSubscriptionPaymentCommand, SubscriptionDto>(
                        new SimulateSubscriptionPaymentCommand(id), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .RequireRateLimiting(ServiceRegistration.RateLimitAuth)
            .WithName("SubscriptionsSimulatePayment")
            .WithSummary("Симулировать оплату подписки (демо-провайдер, ждёт подтверждения админа)");

        // Callback платёжного провайдера: аутентификация — HMAC-подпись, а не JWT.
        var billing = app.MapApiGroup("billing", "Billing");
        billing.MapPost("/webhook",
                async (HttpRequest request, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    string rawBody;
                    using (var reader = new StreamReader(request.Body))
                    {
                        rawBody = await reader.ReadToEndAsync(cancellationToken);
                    }

                    var signature = request.Headers["X-Billing-Signature"].ToString();
                    var result = await dispatcher.SendAsync<HandleBillingWebhookCommand, WebhookResultDto>(
                        new HandleBillingWebhookCommand(rawBody, signature), cancellationToken);
                    return Results.Ok(result);
                })
            .AllowAnonymous()
            .WithName("BillingWebhook")
            .WithSummary("Идемпотентный вебхук платёжного провайдера (заглушка)");
    }
}
