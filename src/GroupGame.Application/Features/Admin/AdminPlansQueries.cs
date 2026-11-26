using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>Список тарифов с правами и количеством активных подписок (админ-панель, ТЗ §15/§18).</summary>
public sealed record GetAdminPlansQuery : IQuery<IReadOnlyList<AdminPlanDto>>;

public sealed class GetAdminPlansQueryHandler : IQueryHandler<GetAdminPlansQuery, IReadOnlyList<AdminPlanDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminPlansQueryHandler(IAppDbContext db) => _db = db;

    public Task<IReadOnlyList<AdminPlanDto>> HandleAsync(GetAdminPlansQuery query,
        CancellationToken cancellationToken) =>
        AdminPlanReads.GetPlansAsync(_db, cancellationToken);
}

/// <summary>Разделяемые чтения тарифов (используются запросом и командами после изменения).</summary>
internal static class AdminPlanReads
{
    public static async Task<IReadOnlyList<AdminPlanDto>> GetPlansAsync(IAppDbContext db,
        CancellationToken cancellationToken)
    {
        var plans = await db.SubscriptionPlans.AsNoTracking()
            .OrderBy(plan => plan.SortOrder).ThenBy(plan => plan.Name)
            .Select(plan => new AdminPlanDto(plan.Id, plan.Code, plan.Name, plan.Description,
                plan.PriceAmount, plan.Currency, plan.BillingPeriod, plan.IsActive, plan.SortOrder,
                plan.Entitlements.Select(entitlement => new PlanEntitlementDto(
                    entitlement.EntitlementId, entitlement.Entitlement.Code, entitlement.Entitlement.Name,
                    entitlement.LimitValue, entitlement.PeriodDays)).ToList(),
                0, plan.CreatedAt, plan.UpdatedAt))
            .ToListAsync(cancellationToken);

        var planIds = plans.Select(plan => plan.Id).ToArray();
        if (planIds.Length == 0) return plans;

        var activeSubscriptionCounts = await db.Subscriptions.AsNoTracking()
            .Where(subscription => planIds.Contains(subscription.PlanId)
                                   && subscription.Status == SubscriptionStatus.Active)
            .GroupBy(subscription => subscription.PlanId)
            .Select(group => new { PlanId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var counts = activeSubscriptionCounts.ToDictionary(row => row.PlanId, row => row.Count);

        return plans
            .Select(plan => plan with { ActiveSubscriptions = counts.GetValueOrDefault(plan.Id) })
            .ToList();
    }

    public static async Task<AdminPlanDto> GetPlanAsync(IAppDbContext db, Guid id,
        CancellationToken cancellationToken)
    {
        var plans = await GetPlansAsync(db, cancellationToken);
        return plans.FirstOrDefault(plan => plan.Id == id)
               ?? throw AppExceptions.NotFound("Тариф не найден.");
    }
}
