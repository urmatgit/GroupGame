using FluentValidation;
using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Subscriptions;

/// <summary>Валидаторы и настройки биллинга; обработчики регистрируются через CqrsModule.</summary>
public sealed class SubscriptionsModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<BillingOptions>(configuration.GetSection(BillingOptions.SectionName));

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
