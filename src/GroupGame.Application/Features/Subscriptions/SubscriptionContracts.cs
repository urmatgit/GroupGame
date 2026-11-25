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

/// <summary>One entitlement of the caller's active plan together with its current-period usage.</summary>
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

public sealed record CheckoutRequest(string PlanCode, PaymentProvider Provider = PaymentProvider.Manual);

public sealed record CancelSubscriptionRequest(string? Reason);

/// <summary>Idempotent billing callback payload (MVP stub for Google Play / App Store / web payments).</summary>
public sealed record BillingWebhookPayload(
    string EventId,
    string Type,
    Guid? UserId,
    string? PlanCode,
    string? Provider,
    string? ExternalId,
    DateTimeOffset? OccurredAt);

public sealed record WebhookResultDto(string Status, bool Duplicate, Guid? SubscriptionId);

/// <summary>Pure entitlement arithmetic shared by the subscription API and the IEntitlementService.</summary>
public static class EntitlementPolicy
{
    /// <summary>An active subscription is required; a missing subscription means "free" (no rights).</summary>
    public static bool IsSubscriptionActive(Subscription? subscription, DateTimeOffset now) =>
        subscription is not null && subscription.IsActiveOn(now);

    /// <summary>Null limit means unlimited; otherwise the usage may not reach the limit.</summary>
    public static bool IsLimitReached(int? limitValue, int usedCount) =>
        limitValue is { } limit && usedCount >= limit;

    public static int? Remaining(int? limitValue, int usedCount) =>
        limitValue is { } limit ? Math.Max(0, limit - usedCount) : null;
}
