using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroupGame.Infrastructure.Persistence.Configurations;

/// <summary>Subscription plans, the entitlement catalogue, plan composition and usage counters.</summary>
public sealed class SubscriptionPlanConfiguration : IEntityTypeConfiguration<SubscriptionPlan>
{
    public void Configure(EntityTypeBuilder<SubscriptionPlan> builder)
    {
        builder.ToAuditableTable("SubscriptionPlans", table =>
            table.HasCheckConstraint("CK_SubscriptionPlans_PriceAmount_NonNegative", "\"PriceAmount\" >= 0"));

        builder.Property(plan => plan.Code).RequiredText(64);
        builder.Property(plan => plan.Name).RequiredText(128);
        builder.Property(plan => plan.Description).OptionalText(2000);
        builder.Property(plan => plan.PriceAmount).Money();
        builder.Property(plan => plan.Currency).Currency();
        builder.Property(plan => plan.BillingPeriod).EnumAsString();

        builder.HasIndex(plan => plan.Code).IsUnique().HasDatabaseName("UX_SubscriptionPlans_Code");
        builder.HasIndex(plan => new { plan.IsActive, plan.SortOrder })
            .HasDatabaseName("IX_SubscriptionPlans_IsActive_SortOrder");
    }
}

public sealed class EntitlementConfiguration : IEntityTypeConfiguration<Entitlement>
{
    public void Configure(EntityTypeBuilder<Entitlement> builder)
    {
        builder.ToEntityTable("Entitlements");

        builder.Property(entitlement => entitlement.Code).RequiredText(64);
        builder.Property(entitlement => entitlement.Name).RequiredText(128);
        builder.Property(entitlement => entitlement.Description).OptionalText(1000);

        // Codes (CREATE_GAME, ...) are the contract used by handlers and seed data.
        builder.HasIndex(entitlement => entitlement.Code).IsUnique().HasDatabaseName("UX_Entitlements_Code");
    }
}

public sealed class PlanEntitlementConfiguration : IEntityTypeConfiguration<PlanEntitlement>
{
    public void Configure(EntityTypeBuilder<PlanEntitlement> builder)
    {
        builder.ToEntityTable("PlanEntitlements", table =>
        {
            table.HasCheckConstraint("CK_PlanEntitlements_LimitValue_NonNegative",
                "\"LimitValue\" IS NULL OR \"LimitValue\" >= 0");
            table.HasCheckConstraint("CK_PlanEntitlements_PeriodDays_Positive",
                "\"PeriodDays\" IS NULL OR \"PeriodDays\" > 0");
        });

        builder.HasOne(planEntitlement => planEntitlement.Plan)
            .WithMany(plan => plan.Entitlements)
            .HasForeignKey(planEntitlement => planEntitlement.PlanId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(planEntitlement => planEntitlement.Entitlement)
            .WithMany(entitlement => entitlement.Plans)
            .HasForeignKey(planEntitlement => planEntitlement.EntitlementId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(planEntitlement => new { planEntitlement.PlanId, planEntitlement.EntitlementId })
            .IsUnique()
            .HasDatabaseName("UX_PlanEntitlements_PlanId_EntitlementId");
        builder.HasIndex(planEntitlement => planEntitlement.EntitlementId)
            .HasDatabaseName("IX_PlanEntitlements_EntitlementId");
    }
}

public sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.ToAuditableTable("Subscriptions");

        builder.Property(subscription => subscription.Status).EnumAsString();
        builder.Property(subscription => subscription.StartedAt).IsRequired();
        builder.Property(subscription => subscription.CurrentPeriodStart).IsRequired();
        builder.Property(subscription => subscription.CurrentPeriodEnd).IsRequired();
        builder.Property(subscription => subscription.Provider).EnumAsString();
        builder.Property(subscription => subscription.ExternalId).OptionalText(256);
        builder.Property(subscription => subscription.PaidAt);
        builder.Property(subscription => subscription.ConfirmedAt);

        builder.HasOne(subscription => subscription.User)
            .WithMany()
            .HasForeignKey(subscription => subscription.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(subscription => subscription.Plan)
            .WithMany()
            .HasForeignKey(subscription => subscription.PlanId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(subscription => subscription.ConfirmedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(subscription => subscription.UserId).HasDatabaseName("IX_Subscriptions_UserId");
        builder.HasIndex(subscription => new { subscription.UserId, subscription.Status })
            .HasDatabaseName("IX_Subscriptions_UserId_Status");
        builder.HasIndex(subscription => subscription.PlanId).HasDatabaseName("IX_Subscriptions_PlanId");
        // Expiry/renewal background job scans by status and period end.
        builder.HasIndex(subscription => new { subscription.Status, subscription.CurrentPeriodEnd })
            .HasDatabaseName("IX_Subscriptions_Status_CurrentPeriodEnd");
        // Provider callbacks are matched by the external payment identifier.
        builder.HasIndex(subscription => subscription.ExternalId).HasDatabaseName("IX_Subscriptions_ExternalId");
        // Admin queue of payments awaiting confirmation.
        builder.HasIndex(subscription => new { subscription.Status, subscription.PaidAt })
            .HasDatabaseName("IX_Subscriptions_Status_PaidAt");
    }
}

public sealed class SubscriptionUsageConfiguration : IEntityTypeConfiguration<SubscriptionUsage>
{
    public void Configure(EntityTypeBuilder<SubscriptionUsage> builder)
    {
        builder.ToEntityTable("SubscriptionUsage", table =>
            table.HasCheckConstraint("CK_SubscriptionUsage_UsedCount_NonNegative", "\"UsedCount\" >= 0"));

        builder.Property(usage => usage.EntitlementCode).RequiredText(64);
        builder.Property(usage => usage.PeriodStart).IsRequired();

        builder.HasOne(usage => usage.Subscription)
            .WithMany(subscription => subscription.Usages)
            .HasForeignKey(usage => usage.SubscriptionId)
            .OnDelete(DeleteBehavior.Cascade);

        // One counter row per entitlement per billing period (period window boundaries are stored in UTC).
        builder.HasIndex(usage => new { usage.SubscriptionId, usage.EntitlementCode, usage.PeriodStart })
            .IsUnique()
            .HasDatabaseName("UX_SubscriptionUsage_SubscriptionId_EntitlementCode_PeriodStart");
        builder.HasIndex(usage => usage.SubscriptionId).HasDatabaseName("IX_SubscriptionUsage_SubscriptionId");
    }
}
