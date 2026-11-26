using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Payments;

/// <summary>
/// Встроенный симулятор внешнего платёжного сервиса: создаёт платёж в статусе <c>Pending</c>,
/// который пользователь «оплачивает» на странице-симуляторе. После симуляции оплаты подписка
/// переходит в <c>PendingApproval</c> и активируется только после подтверждения администратором.
/// </summary>
public sealed class SimulatedPaymentGateway : IPaymentGateway
{
    public const string ProviderCode = "Simulated";

    public string ProviderName => ProviderCode;

    public Task<PaymentSession> CreatePaymentAsync(PaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var paymentId = $"sim_{Guid.NewGuid():N}";

        // Платёж всегда создаётся неподтверждённым: «оплату» проводит симулятор на стороне UI,
        // а финальную активацию подтверждает администратор.
        return Task.FromResult(new PaymentSession(ProviderCode, paymentId, PaymentResultStatus.Pending,
            $"/payments/simulated/{paymentId}"));
    }
}

/// <summary>
/// Подключает выбранный платёжный провайдер по ключу конфигурации <c>Payments:Provider</c>.
/// Чтобы подключить реальный сервис: добавьте реализацию <see cref="IPaymentGateway"/> и ветку
/// регистрации здесь — обработчики подписок и вебхук при этом не меняются.
/// </summary>
public sealed class PaymentsModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PaymentOptions>(configuration.GetSection(PaymentOptions.SectionName));

        var provider = configuration[$"{PaymentOptions.SectionName}:Provider"];
        if (string.IsNullOrWhiteSpace(provider) ||
            string.Equals(provider, SimulatedPaymentGateway.ProviderCode, StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IPaymentGateway, SimulatedPaymentGateway>();
            return;
        }

        throw new InvalidOperationException(
            $"Платёжный провайдер «{provider}» не зарегистрирован. Доступен только " +
            $"«{SimulatedPaymentGateway.ProviderCode}»; для реального провайдера добавьте " +
            "реализацию IPaymentGateway и зарегистрируйте её в PaymentsModule.");
    }
}
