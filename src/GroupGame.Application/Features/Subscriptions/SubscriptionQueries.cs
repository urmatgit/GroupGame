using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Subscriptions;

/// <summary>Каталог активных тарифов с правами (публично).</summary>
public sealed record GetSubscriptionPlansQuery : IQuery<IReadOnlyList<SubscriptionPlanDto>>;

/// <summary>Текущая подписка пользователя, права и их использование.</summary>
public sealed record GetMySubscriptionQuery : IQuery<MySubscriptionDto>;

public sealed class GetSubscriptionPlansQueryHandler :
    IQueryHandler<GetSubscriptionPlansQuery, IReadOnlyList<SubscriptionPlanDto>>
{
    private readonly IAppDbContext _db;

    public GetSubscriptionPlansQueryHandler(IAppDbContext db) => _db = db;

    public async Task<IReadOnlyList<SubscriptionPlanDto>> HandleAsync(GetSubscriptionPlansQuery query,
        CancellationToken cancellationToken)
    {
        var plans = await _db.SubscriptionPlans.AsNoTracking()
            .Include(plan => plan.Entitlements)
            .ThenInclude(entry => entry.Entitlement)
            .Where(plan => plan.IsActive)
            .OrderBy(plan => plan.SortOrder)
            .ThenBy(plan => plan.PriceAmount)
            .ToListAsync(cancellationToken);

        return plans.Select(plan => new SubscriptionPlanDto(
                plan.Id,
                plan.Code,
                plan.Name,
                plan.Description,
                plan.PriceAmount,
                plan.Currency,
                plan.BillingPeriod,
                plan.IsActive,
                plan.Entitlements
                    .OrderBy(entry => entry.Entitlement.Code)
                    .Select(entry => new PlanEntitlementDto(entry.Entitlement.Code, entry.Entitlement.Name,
                        entry.LimitValue, entry.PeriodDays))
                    .ToList()))
            .ToList();
    }
}

public sealed class GetMySubscriptionQueryHandler : IQueryHandler<GetMySubscriptionQuery, MySubscriptionDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public GetMySubscriptionQueryHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<MySubscriptionDto> HandleAsync(GetMySubscriptionQuery query,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var now = _clock.UtcNow;

        var subscription = await SubscriptionSupport.FindActiveSubscriptionAsync(_db, userId, now,
            cancellationToken);
        if (subscription is null)
            return new MySubscriptionDto(null, Array.Empty<EntitlementStateDto>());

        var plan = await _db.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.Id == subscription.PlanId, cancellationToken)
            ?? throw new AppException(ErrorCodes.Internal, "Тариф подписки не найден.", 500);

        var entitlements = await SubscriptionSupport.BuildEntitlementStatesAsync(_db, subscription,
            cancellationToken);

        return new MySubscriptionDto(
            new SubscriptionDto(subscription.Id, plan.Code, plan.Name, subscription.Status,
                subscription.StartedAt, subscription.CurrentPeriodStart, subscription.CurrentPeriodEnd,
                subscription.AutoRenew, subscription.CancelledAt, subscription.Provider, entitlements),
            entitlements);
    }
}
