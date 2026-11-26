namespace GroupGame.Application.Abstractions;

/// <summary>Статус платежа, который вернул внешний провайдер.</summary>
public enum PaymentResultStatus
{
    Pending = 0,
    Succeeded = 1,
    Failed = 2
}

/// <summary>Запрос на создание платежа за тариф подписки.</summary>
public sealed record PaymentRequest(
    Guid UserId,
    string PlanCode,
    decimal Amount,
    string Currency,
    string? Description = null,
    string? IdempotencyKey = null);

/// <summary>Результат создания платежа: идентификатор у провайдера и (для редирект-флоу) ссылка на оплату.</summary>
public sealed record PaymentSession(
    string ProviderName,
    string ProviderPaymentId,
    PaymentResultStatus Status,
    string? ConfirmationUrl = null,
    string? FailureReason = null);

/// <summary>
/// Абстракция внешнего платёжного сервиса. В MVP подключён симулятор
/// (<see cref="PaymentProvider.Simulated"/>); для реального провайдера достаточно добавить
/// реализацию <see cref="IPaymentGateway"/> и зарегистрировать её по ключу <c>Payments:Provider</c> —
/// обработчики подписок при этом не меняются.
/// </summary>
public interface IPaymentGateway
{
    /// <summary>Имя провайдера, которое сохраняется в подписке (например "Simulated", "YooKassa").</summary>
    string ProviderName { get; }

    /// <summary>Создаёт платёж за тариф; успешный платёж означает, что подписку можно активировать.</summary>
    Task<PaymentSession> CreatePaymentAsync(PaymentRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>Настройки платёжного слоя (appsettings: Payments).</summary>
public sealed class PaymentOptions
{
    public const string SectionName = "Payments";

    /// <summary>Имя зарегистрированного провайдера. По умолчанию — встроенный симулятор.</summary>
    public string Provider { get; set; } = "Simulated";

    /// <summary>
    /// Симулятор: сразу подтверждать платёж (true). Если false — платёж остаётся Pending и
    /// завершается вебхуком/ручным подтверждением, что имитирует редирект-флоу реального провайдера.
    /// </summary>
    public bool SimulatedAutoApprove { get; set; } = true;
}

/// <summary>Стабильные имена встроенных платёжных провайдеров.</summary>
public static class PaymentGatewayNames
{
    public const string Simulated = "Simulated";
}
