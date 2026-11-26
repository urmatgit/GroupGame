using GroupGame.Domain.Common;
using GroupGame.Domain.Enums;

namespace GroupGame.Domain.Entities;

public class SubscriptionPlan : AuditableEntity
{
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public decimal PriceAmount { get; set; }
    public string Currency { get; set; } = "RUB";
    public BillingPeriod BillingPeriod { get; set; } = BillingPeriod.Month;
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public ICollection<PlanEntitlement> Entitlements { get; set; } = new List<PlanEntitlement>();
}

/// <summary>Catalogue of rights, e.g. CREATE_GAME or CREATE_RECURRING_GAME.</summary>
public class Entitlement : Entity
{
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? Description { get; set; }

    public ICollection<PlanEntitlement> Plans { get; set; } = new List<PlanEntitlement>();
}

public class PlanEntitlement : Entity
{
    public Guid PlanId { get; set; }
    public SubscriptionPlan Plan { get; set; } = null!;
    public Guid EntitlementId { get; set; }
    public Entitlement Entitlement { get; set; } = null!;
    /// <summary>Null = unlimited within the period; a number limits usages per <see cref="PeriodDays"/>.</summary>
    public int? LimitValue { get; set; }
    public int? PeriodDays { get; set; }
}

public class Subscription : AuditableEntity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public Guid PlanId { get; set; }
    public SubscriptionPlan Plan { get; set; } = null!;
    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Pending;
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CurrentPeriodStart { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CurrentPeriodEnd { get; set; } = DateTimeOffset.UtcNow.AddMonths(1);
    public DateTimeOffset? CancelledAt { get; set; }
    public bool AutoRenew { get; set; } = true;
    public PaymentProvider Provider { get; set; } = PaymentProvider.Manual;
    public string? ExternalId { get; set; }

    /// <summary>Когда внешний (в MVP — симулированный) платёж был подтверждён платёжным сервисом.</summary>
    public DateTimeOffset? PaidAt { get; set; }

    /// <summary>Когда администратор подтвердил оплату и активировал подписку.</summary>
    public DateTimeOffset? ConfirmedAt { get; set; }

    /// <summary>Администратор, подтвердивший оплату (аудит ручного подтверждения).</summary>
    public Guid? ConfirmedByUserId { get; set; }

    public ICollection<SubscriptionUsage> Usages { get; set; } = new List<SubscriptionUsage>();

    public bool IsActiveOn(DateTimeOffset now) => Status == SubscriptionStatus.Active && CurrentPeriodEnd > now;
}

public class SubscriptionUsage : Entity
{
    public Guid SubscriptionId { get; set; }
    public Subscription Subscription { get; set; } = null!;
    public string EntitlementCode { get; set; } = null!;
    public DateTimeOffset PeriodStart { get; set; }
    public int UsedCount { get; set; }
}
