using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GroupGame.Application.Features.Payments;

/// <summary>
/// Встроенный симулятор платёжного сервиса: подтверждает оплату подписки без внешнего вызова.
/// Легко заменяется реальным провайдером (ЮKassa, Stripe, Google Play, ...) — см. <see cref="PaymentsModule"/>.
/// </summary>
public sealed class SimulatedPaymentGateway : IPaymentGateway
{
    public const string ProviderCode = "Simulated";

    private readonly PaymentOptions _options;

    public SimulatedPaymentGateway(PaymentOptions options) => _options = options;

    public string ProviderName => ProviderCode;

    public Task<PaymentSession> CreatePaymentAsync(PaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var paymentId = $"sim_{Guid.NewGuid():N}";
        var status = _options.SimulatedAutoApprove
            ? PaymentResultStatus.Succeeded
            : PaymentResultStatus.Pending;
        var confirmationUrl = status == PaymentResultStatus.Pending
            ? $"/payments/simulated/{paymentId}"
            : null;

        return Task.FromResult(new PaymentSession(ProviderCode, paymentId, status, confirmationUrl));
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
            services.AddScoped<SimulatedPaymentGateway>(serviceProvider =>
                new SimulatedPaymentGateway(serviceProvider.GetRequiredService<IOptions<PaymentOptions>>().Value));
            services.AddScoped<IPaymentGateway>(serviceProvider =>
                serviceProvider.GetRequiredService<SimulatedPaymentGateway>());
            return;
        }

        throw new InvalidOperationException(
            $"Платёжный провайдер «{provider}» не зарегистрирован. Доступен только " +
            $"«{SimulatedPaymentGateway.ProviderCode}»; для реального провайдера добавьте " +
            "реализацию IPaymentGateway и зарегистрируйте её в PaymentsModule.");
    }
}
