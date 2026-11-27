using GroupGame.Application.Abstractions;

namespace GroupGame.Application.Features.Payments;

/// <summary>
/// Провайдер-заглушка на период, пока внешний реальный платёжный сервис Production ещё не выбран:
/// симулятор оплаты в Production запрещён, поэтому checkout возвращает управляемую ошибку
/// «онлайн-оплата недоступна», а подписку активирует администратор вручную (временная схема, ADR-0004).
/// </summary>
public sealed class DisabledPaymentGateway : IPaymentGateway
{
    public const string ProviderCode = "Disabled";

    public string ProviderName => ProviderCode;

    public Task<PaymentSession> CreatePaymentAsync(PaymentRequest request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new PaymentSession(
            ProviderCode,
            $"disabled_{Guid.NewGuid():N}",
            PaymentResultStatus.Failed,
            ConfirmationUrl: null,
            FailureReason: "Онлайн-оплата недоступна: внешний платёжный сервис ещё не подключён " +
                           "(провайдер не выбран). Подписку может активировать администратор."));
}

/// <summary>
/// Выбирает реализацию <see cref="IPaymentGateway"/> по режиму запуска и настройке
/// <c>Payments:Provider</c>. Чистая функция — покрыта unit-тестами.
/// </summary>
public static class PaymentGatewayResolver
{
    public static IPaymentGateway Create(string? providerName, bool isProduction)
    {
        var provider = string.IsNullOrWhiteSpace(providerName)
            ? (isProduction ? DisabledPaymentGateway.ProviderCode : SimulatedPaymentGateway.ProviderCode)
            : providerName.Trim();

        if (string.Equals(provider, SimulatedPaymentGateway.ProviderCode, StringComparison.OrdinalIgnoreCase))
        {
            if (isProduction)
            {
                throw new InvalidOperationException(
                    "Симулятор оплаты (Payments:Provider=Simulated) запрещён в Production. " +
                    "Production использует внешнего реального провайдера; пока он не выбран — " +
                    "Payments:Provider=Disabled.");
            }

            return new SimulatedPaymentGateway();
        }

        if (string.Equals(provider, DisabledPaymentGateway.ProviderCode, StringComparison.OrdinalIgnoreCase))
        {
            return new DisabledPaymentGateway();
        }

        throw new InvalidOperationException(
            $"Платёжный провайдер «{provider}» не зарегистрирован. " +
            $"Доступны: {SimulatedPaymentGateway.ProviderCode} (только Development/Test) и " +
            $"{DisabledPaymentGateway.ProviderCode} (Production: внешний провайдер ещё не выбран). " +
            "Для реального провайдера добавьте реализацию IPaymentGateway в PaymentsModule.");
    }
}
