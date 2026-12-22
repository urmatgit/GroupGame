using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Payments;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Subscriptions;

/// <summary>Валидаторы и настройки биллинга; обработчики регистрируются через CqrsModule.</summary>
public sealed class SubscriptionsModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        var paymentsProvider = configuration[$"{PaymentOptions.SectionName}:{nameof(PaymentOptions.Provider)}"];
        var webhookDisabled = string.Equals(paymentsProvider, DisabledPaymentGateway.ProviderCode,
            StringComparison.OrdinalIgnoreCase);

        // If the payment provider is enabled, the webhook must never fall back to a known default.
        // With Payments:Provider=Disabled the webhook handler rejects every request, so no secret is needed.
        services.AddOptions<BillingOptions>()
            .Bind(configuration.GetSection(BillingOptions.SectionName))
            .Validate(options => webhookDisabled ||
                (!string.IsNullOrWhiteSpace(options.WebhookSecret) && options.WebhookSecret.Length >= 32),
                "Billing:WebhookSecret обязателен (минимум 32 символа), пока платёжный провайдер включён. " +
                "Задайте его через переменную окружения Billing__WebhookSecret.")
            .ValidateOnStart();

        services.AddScoped<IValidator<CheckoutCommand>, CheckoutCommandValidator>();
        services.AddScoped<IValidator<CancelSubscriptionCommand>, CancelSubscriptionCommandValidator>();
        services.AddScoped<IValidator<ActivateUserSubscriptionCommand>,
            ActivateUserSubscriptionCommandValidator>();
        services.AddScoped<IValidator<PauseUserSubscriptionCommand>, PauseUserSubscriptionCommandValidator>();
        services.AddScoped<IValidator<SimulateSubscriptionPaymentCommand>,
            SimulateSubscriptionPaymentCommandValidator>();
        services.AddScoped<IValidator<ConfirmSubscriptionPaymentCommand>,
            ConfirmSubscriptionPaymentCommandValidator>();
        services.AddScoped<IValidator<RejectSubscriptionPaymentCommand>,
            RejectSubscriptionPaymentCommandValidator>();
    }
}
