using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Payments;
using Xunit;

namespace GroupGame.UnitTests.Subscriptions;

/// <summary>
/// Заменяемый платёжный слой: симулятор подтверждает оплату подписки без внешнего сервиса,
/// а интерфейс <see cref="IPaymentGateway"/> позволяет подключить реального провайдера.
/// </summary>
public sealed class PaymentGatewayTests
{
    private static PaymentRequest Request() =>
        new(Guid.NewGuid(), "premium", 499m, "RUB", "Подписка «Premium»");

    [Fact]
    public async Task SimulatedGateway_AutoApprove_ReturnsSucceededWithPaymentId()
    {
        var gateway = new SimulatedPaymentGateway(new PaymentOptions { SimulatedAutoApprove = true });

        var session = await gateway.CreatePaymentAsync(Request());

        Assert.Equal(SimulatedPaymentGateway.ProviderCode, session.ProviderName);
        Assert.Equal(PaymentResultStatus.Succeeded, session.Status);
        Assert.StartsWith("sim_", session.ProviderPaymentId);
        Assert.Null(session.ConfirmationUrl);
        Assert.Null(session.FailureReason);
    }

    [Fact]
    public async Task SimulatedGateway_WithoutAutoApprove_ReturnsPendingWithConfirmationUrl()
    {
        var gateway = new SimulatedPaymentGateway(new PaymentOptions { SimulatedAutoApprove = false });

        var session = await gateway.CreatePaymentAsync(Request());

        Assert.Equal(PaymentResultStatus.Pending, session.Status);
        Assert.NotNull(session.ConfirmationUrl);
        Assert.Contains(session.ProviderPaymentId, session.ConfirmationUrl);
    }

    [Fact]
    public async Task SimulatedGateway_GeneratesUniquePaymentIds()
    {
        var gateway = new SimulatedPaymentGateway(new PaymentOptions());

        var first = await gateway.CreatePaymentAsync(Request());
        var second = await gateway.CreatePaymentAsync(Request());

        Assert.NotEqual(first.ProviderPaymentId, second.ProviderPaymentId);
    }
}
