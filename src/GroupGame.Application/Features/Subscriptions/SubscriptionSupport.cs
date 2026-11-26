using System.Security.Cryptography;
using System.Text;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Subscriptions;

/// <summary>Общие операции подписок: поиск активной, активация плана, маппинг и подпись вебхука.</summary>
internal static class SubscriptionSupport
{
    public static async Task<Subscription?> FindActiveSubscriptionAsync(IAppDbContext db, Guid userId,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Subscriptions.AsNoTracking()
            .Where(subscription => subscription.UserId == userId
                                  && subscription.Status == SubscriptionStatus.Active
                                  && subscription.CurrentPeriodEnd > now)
            .OrderByDescending(subscription => subscription.CurrentPeriodStart)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Отменяет текущий активный план (если есть) и добавляет новую активную подписку.</summary>
    public static async Task<Subscription> ActivatePlanCoreAsync(IAppDbContext db, Guid userId,
        SubscriptionPlan plan, PaymentProvider provider, string? externalId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var active = await db.Subscriptions
            .Where(subscription => subscription.UserId == userId
                                   && subscription.Status == SubscriptionStatus.Active
                                   && subscription.CurrentPeriodEnd > now)
            .ToListAsync(cancellationToken);

        foreach (var previous in active)
        {
            previous.Status = SubscriptionStatus.Cancelled;
            previous.CancelledAt ??= now;
            previous.AutoRenew = false;
            previous.UpdatedAt = now;
        }

        var subscription = new Subscription
        {
            UserId = userId,
            PlanId = plan.Id,
            Status = SubscriptionStatus.Active,
            StartedAt = now,
            CurrentPeriodStart = now,
            CurrentPeriodEnd = plan.BillingPeriod == BillingPeriod.Year
                ? now.AddYears(1)
                : now.AddMonths(1),
            AutoRenew = true,
            Provider = provider,
            ExternalId = externalId,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Subscriptions.Add(subscription);
        return subscription;
    }

    public static async Task<SubscriptionDto> MapSubscriptionAsync(IAppDbContext db, Subscription subscription,
        CancellationToken cancellationToken)
    {
        var plan = await db.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.Id == subscription.PlanId, cancellationToken)
            ?? throw new GroupGame.Application.Common.AppException(
                GroupGame.Application.Common.ErrorCodes.Internal, "Тариф подписки не найден.", 500);

        // Права действуют только у активной подписки: для Pending/PendingApproval/Suspended
        // список пустой, чтобы клиенты не показывали недоступные возможности.
        var entitlements = subscription.Status == SubscriptionStatus.Active
            ? await BuildEntitlementStatesAsync(db, subscription, cancellationToken)
            : Array.Empty<EntitlementStateDto>();

        return new SubscriptionDto(subscription.Id, plan.Code, plan.Name, subscription.Status,
            subscription.StartedAt, subscription.CurrentPeriodStart, subscription.CurrentPeriodEnd,
            subscription.AutoRenew, subscription.CancelledAt, subscription.Provider, entitlements);
    }

    public static async Task<IReadOnlyList<EntitlementStateDto>> BuildEntitlementStatesAsync(IAppDbContext db,
        Subscription subscription, CancellationToken cancellationToken)
    {
        var planEntitlements = await db.PlanEntitlements.AsNoTracking()
            .Where(entry => entry.PlanId == subscription.PlanId)
            .Select(entry => new
            {
                entry.Entitlement.Code,
                entry.Entitlement.Name,
                entry.LimitValue,
                entry.PeriodDays
            })
            .ToListAsync(cancellationToken);

        var codes = planEntitlements.Select(entry => entry.Code).ToList();
        var usages = codes.Count == 0
            ? new List<SubscriptionUsage>()
            : await db.SubscriptionUsages.AsNoTracking()
                .Where(usage => usage.SubscriptionId == subscription.Id
                                && codes.Contains(usage.EntitlementCode))
                .ToListAsync(cancellationToken);

        var states = new List<EntitlementStateDto>(planEntitlements.Count);
        foreach (var entitlement in planEntitlements.OrderBy(entry => entry.Code))
        {
            var used = usages.FirstOrDefault(usage => usage.EntitlementCode == entitlement.Code
                                                      && usage.PeriodStart == subscription.CurrentPeriodStart)
                ?.UsedCount ?? 0;

            states.Add(new EntitlementStateDto(entitlement.Code, entitlement.Name, entitlement.LimitValue,
                entitlement.PeriodDays, used, EntitlementPolicy.Remaining(entitlement.LimitValue, used)));
        }

        return states;
    }

    public static bool VerifySignature(BillingOptions billing, string rawBody, string? signature)
    {
        if (string.IsNullOrWhiteSpace(billing.WebhookSecret)) return false;
        if (string.IsNullOrWhiteSpace(signature)) return false;

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(billing.WebhookSecret));
        var computed = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(rawBody)));

        var expected = Encoding.ASCII.GetBytes(computed);
        var actual = Encoding.ASCII.GetBytes(signature.Trim().ToUpperInvariant());
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    public static string BuildEventKey(string eventId)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(eventId)));
        return $"billing.webhook.{hash[..40]}";
    }

    public static PaymentProvider ParseProvider(string? provider) =>
        Enum.TryParse<PaymentProvider>(provider, true, out var parsed) ? parsed : PaymentProvider.Manual;
}
