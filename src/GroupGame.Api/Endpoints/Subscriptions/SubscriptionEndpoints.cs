using GroupGame.Api.Infrastructure;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Subscriptions;

namespace GroupGame.Api.Endpoints.Subscriptions;

/// <summary>Subscription plans, own subscription and the payment-provider webhook stub (ТЗ §15, docs/API.md).</summary>
public sealed class SubscriptionEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapApiGroup("subscriptions", "Subscriptions");

        group.MapGet("/plans",
                async (SubscriptionService service, CancellationToken cancellationToken) =>
                    Results.Ok(await service.GetPlansAsync(cancellationToken)))
            .WithName("SubscriptionsGetPlans")
            .WithSummary("Каталог тарифов с правами");

        group.MapGet("/me",
                async (SubscriptionService service, ICurrentUser currentUser,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await service.GetMySubscriptionAsync(currentUser.RequireUserId(),
                        cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("SubscriptionsGetMine")
            .WithSummary("Текущая подписка, права и их использование");

        group.MapPost("/checkout",
                async (CheckoutRequest request, SubscriptionService service, ICurrentUser currentUser,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await service.CheckoutAsync(currentUser.RequireUserId(), request,
                        cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .RequireRateLimiting(ServiceRegistration.RateLimitAuth)
            .WithName("SubscriptionsCheckout")
            .WithSummary("Тестовая активация тарифа (MVP, без реального платежа)");

        group.MapPost("/cancel",
                async (CancelSubscriptionRequest request, SubscriptionService service, ICurrentUser currentUser,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await service.CancelAsync(currentUser.RequireUserId(), request,
                        cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("SubscriptionsCancel")
            .WithSummary("Отмена автопродления подписки");

        // Payment-provider callback stub. Not authorized by JWT: the HMAC signature is the authentication.
        var billing = app.MapApiGroup("billing", "Billing");
        billing.MapPost("/webhook",
                async (HttpRequest request, SubscriptionService service, CancellationToken cancellationToken) =>
                {
                    string rawBody;
                    using (var reader = new StreamReader(request.Body))
                    {
                        rawBody = await reader.ReadToEndAsync(cancellationToken);
                    }

                    var signature = request.Headers["X-Billing-Signature"].ToString();
                    var result = await service.HandleWebhookAsync(rawBody, signature, cancellationToken);
                    return Results.Ok(result);
                })
            .AllowAnonymous()
            .WithName("BillingWebhook")
            .WithSummary("Идемпотентный вебхук платёжного провайдера (заглушка)");
    }
}
