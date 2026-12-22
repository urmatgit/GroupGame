using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Subscriptions;

public sealed record PlanEntitlementDto(string Code, string Name, int? LimitValue, int? PeriodDays);

public sealed record SubscriptionPlanDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    decimal PriceAmount,
    string Currency,
    BillingPeriod BillingPeriod,
    bool IsActive,
    IReadOnlyList<PlanEntitlementDto> Entitlements);

/// <summary>Право активного плана с его использованием в текущем периоде.</summary>
public sealed record EntitlementStateDto(
    string Code,
    string Name,
    int? LimitValue,
    int? PeriodDays,
    int UsedCount,
    int? Remaining);

public sealed record SubscriptionDto(
    Guid Id,
    string PlanCode,
    string PlanName,
    SubscriptionStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset CurrentPeriodStart,
    DateTimeOffset CurrentPeriodEnd,
    bool AutoRenew,
    DateTimeOffset? CancelledAt,
    PaymentProvider Provider,
    IReadOnlyList<EntitlementStateDto> Entitlements);

public sealed record MySubscriptionDto(
    SubscriptionDto? Subscription,
    IReadOnlyList<EntitlementStateDto> Entitlements);

/// <summary>Идемпотентный payload платёжного callback (MVP-заглушка для Google Play / App Store / web).</summary>
public sealed record BillingWebhookPayload(
    string EventId,
    string Type,
    Guid? UserId,
    string? PlanCode,
    string? Provider,
    string? ExternalId,
    DateTimeOffset? OccurredAt);

public sealed record WebhookResultDto(string Status, bool Duplicate, Guid? SubscriptionId);

public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    /// <summary>
    /// Общий секрет подписи callback-а провайдера (HMAC-SHA256 по сырому телу).
    /// Не имеет значения по умолчанию: задаётся только через окружение (Billing__WebhookSecret).
    /// </summary>
    public string WebhookSecret { get; set; } = string.Empty;
}

/// <summary>Чистая арифметика прав, общая для API подписок и IEntitlementService.</summary>
public static class EntitlementPolicy
{
    /// <summary>Право действует только при активной подписке; нет подписки — «free» без прав.</summary>
    public static bool IsSubscriptionActive(Subscription? subscription, DateTimeOffset now) =>
        subscription is not null && subscription.IsActiveOn(now);

    /// <summary>Null-лимит означает «без ограничений»; иначе использование не должно достичь лимита.</summary>
    public static bool IsLimitReached(int? limitValue, int usedCount) =>
        limitValue is { } limit && usedCount >= limit;

    public static int? Remaining(int? limitValue, int usedCount) =>
        limitValue is { } limit ? Math.Max(0, limit - usedCount) : null;
}
