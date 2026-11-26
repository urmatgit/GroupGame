using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Payments;

/// <summary>
/// Встроенный симулятор внешнего платёжного сервиса: создаёт платёж в статусе <c>Pending</c>,
/// который пользователь «оплачивает» на странице-симуляторе. После симуляции оплаты подписка
/// переходит в <c>PendingApproval</c> и активируется только после подтверждения администратором.
/// Доступен только в режимах Development и Test — в Production запрещён.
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
/// Подключает платёжный провайдер по ключу <c>Payments:Provider</c> с учётом режима запуска:
/// <list type="bullet">
/// <item>Development/Test — по умолчанию <c>Simulated</c> (демо-оплата);</item>
/// <item>Production — по умолчанию <c>Disabled</c>; <c>Simulated</c> запрещён (fail fast на старте).</item>
/// </list>
/// Чтобы подключить реальный сервис: добавьте реализацию <see cref="IPaymentGateway"/> и ветку
/// регистрации в <see cref="PaymentGatewayResolver"/> — обработчики подписок не меняются.
/// </summary>
public sealed class PaymentsModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration) =>
        Register(services, configuration, DetectEnvironment(configuration));

    public void Register(IServiceCollection services, IConfiguration configuration, string environmentName)
    {
        services.Configure<PaymentOptions>(configuration.GetSection(PaymentOptions.SectionName));

        var isProduction = string.Equals(environmentName, "Production", StringComparison.OrdinalIgnoreCase);
        var provider = configuration[$"{PaymentOptions.SectionName}:Provider"];
        var gateway = PaymentGatewayResolver.Create(provider, isProduction);

        services.AddSingleton(gateway);
        services.AddSingleton<IPaymentGateway>(gateway);
    }

    private static string DetectEnvironment(IConfiguration configuration) =>
        configuration["ASPNETCORE_ENVIRONMENT"]
        ?? configuration["DOTNET_ENVIRONMENT"]
        ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
        ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
        ?? "Production";
}
