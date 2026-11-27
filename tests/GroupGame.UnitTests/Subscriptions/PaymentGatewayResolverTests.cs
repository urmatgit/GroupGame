using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Payments;
using Xunit;

namespace GroupGame.UnitTests.Subscriptions;

/// <summary>
/// Режимы запуска и платёжный провайдер: в Development/Test разрешён симулятор оплаты,
/// в Production он запрещён (fail fast на старте), вместо него — Disabled (подписку активирует админ).
/// </summary>
public sealed class PaymentGatewayResolverTests
{
    [Fact]
    public void Development_DefaultProvider_IsSimulator()
    {
        var gateway = PaymentGatewayResolver.Create(providerName: null, isProduction: false);
        Assert.IsType<SimulatedPaymentGateway>(gateway);
        Assert.Equal(SimulatedPaymentGateway.ProviderCode, gateway.ProviderName);
    }

    [Theory]
    [InlineData("Simulated")]
    [InlineData("simulated")]
    public void Development_ExplicitSimulator_IsAllowed(string provider)
    {
        var gateway = PaymentGatewayResolver.Create(provider, isProduction: false);
        Assert.IsType<SimulatedPaymentGateway>(gateway);
    }

    [Fact]
    public void TestEnvironment_Simulator_IsAllowed()
    {
        // Test — то же поведение, что Development: симулятор доступен.
        var gateway = PaymentGatewayResolver.Create(SimulatedPaymentGateway.ProviderCode, isProduction: false);
        Assert.IsType<SimulatedPaymentGateway>(gateway);
    }

    [Fact]
    public void Production_Simulator_IsForbidden()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            PaymentGatewayResolver.Create(SimulatedPaymentGateway.ProviderCode, isProduction: true));

        Assert.Contains("запрещён в Production", exception.Message);
    }

    [Fact]
    public void Production_DefaultProvider_IsDisabled()
    {
        var gateway = PaymentGatewayResolver.Create(providerName: null, isProduction: true);
        Assert.IsType<DisabledPaymentGateway>(gateway);
        Assert.Equal(DisabledPaymentGateway.ProviderCode, gateway.ProviderName);
    }

    [Fact]
    public async Task Production_DisabledGateway_FailsCheckoutWithManagedError()
    {
        var gateway = PaymentGatewayResolver.Create(DisabledPaymentGateway.ProviderCode, isProduction: true);

        var session = await gateway.CreatePaymentAsync(new PaymentRequest(
            Guid.NewGuid(), "premium", 499m, "RUB"));

        Assert.Equal(PaymentResultStatus.Failed, session.Status);
        Assert.Contains("Онлайн-оплата недоступна", session.FailureReason);
        Assert.Contains("внешний платёжный сервис ещё не подключён", session.FailureReason);
    }

    [Fact]
    public void UnknownProvider_Throws()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            PaymentGatewayResolver.Create("YooKassa", isProduction: false));

        Assert.Contains("не зарегистрирован", exception.Message);
    }
}
