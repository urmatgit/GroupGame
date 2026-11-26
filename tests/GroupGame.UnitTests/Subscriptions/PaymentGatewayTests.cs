using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Payments;
using Xunit;

namespace GroupGame.UnitTests.Subscriptions;

/// <summary>
/// Заменяемый платёжный слой: симулятор внешнего сервиса создаёт неподтверждённый платёж и
/// страницу-симулятор оплаты; активацию выполняет администратор после подтверждения.
/// </summary>
public sealed class PaymentGatewayTests
{
    private static PaymentRequest Request() =>
        new(Guid.NewGuid(), "premium", 499m, "RUB", "Подписка «Premium»");

    [Fact]
    public async Task SimulatedGateway_CreatesPendingPaymentWithSimulatorPage()
    {
        var gateway = new SimulatedPaymentGateway();

        var session = await gateway.CreatePaymentAsync(Request());

        Assert.Equal(SimulatedPaymentGateway.ProviderCode, session.ProviderName);
        Assert.Equal(PaymentResultStatus.Pending, session.Status);
        Assert.StartsWith("sim_", session.ProviderPaymentId);
        Assert.NotNull(session.ConfirmationUrl);
        Assert.Contains("/payments/simulated/", session.ConfirmationUrl);
        Assert.Contains(session.ProviderPaymentId, session.ConfirmationUrl);
        Assert.Null(session.FailureReason);
    }

    [Fact]
    public async Task SimulatedGateway_GeneratesUniquePaymentIds()
    {
        var gateway = new SimulatedPaymentGateway();

        var first = await gateway.CreatePaymentAsync(Request());
        var second = await gateway.CreatePaymentAsync(Request());

        Assert.NotEqual(first.ProviderPaymentId, second.ProviderPaymentId);
    }
}
