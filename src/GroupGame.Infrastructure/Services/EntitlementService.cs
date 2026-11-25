using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Subscriptions;
using GroupGame.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroupGame.Infrastructure.Services;

/// <summary>
/// Subscription-based entitlements (ТЗ §15). A right is granted only by the plan of the user's
/// currently active subscription; a user without a subscription is "free" and has no rights.
/// Limits are counted per subscription period through <see cref="SubscriptionUsage"/>.
/// Platform administrators bypass plan restrictions so they can moderate content.
/// </summary>
public sealed class EntitlementService : IEntitlementService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ILogger<EntitlementService> _logger;

    public EntitlementService(IAppDbContext db, IClock clock, ILogger<EntitlementService> logger)
    {
        _db = db;
        _clock = clock;
        _logger = logger;
    }

    public async Task<bool> HasEntitlementAsync(Guid userId, string entitlementCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(entitlementCode)) return false;

        var now = _clock.UtcNow;

        if (await IsAdministratorAsync(userId, cancellationToken)) return true;

        var subscription = await FindActiveSubscriptionAsync(userId, now, cancellationToken);
        if (subscription is null) return false;

        var limit = await FindPlanLimitAsync(subscription.PlanId, entitlementCode, cancellationToken);
        if (limit is null) return false;
        if (limit.LimitValue is null) return true;

        var used = await FindUsageCountAsync(subscription.Id, entitlementCode,
            subscription.CurrentPeriodStart, cancellationToken);

        return !EntitlementPolicy.IsLimitReached(limit.LimitValue, used);
    }

    public async Task EnsureEntitlementAsync(Guid userId, string entitlementCode,
        CancellationToken cancellationToken = default)
    {
        if (!await HasEntitlementAsync(userId, entitlementCode, cancellationToken))
            throw AppExceptions.EntitlementRequired(entitlementCode);
    }

    /// <summary>
    /// Consumes one usage of a limited entitlement. The increment is executed atomically in SQL so two
    /// concurrent requests cannot both read the same counter; the limit is re-checked afterwards.
    /// </summary>
    public async Task RegisterUsageAsync(Guid userId, string entitlementCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(entitlementCode))
            throw AppExceptions.Validation("Код права обязателен.");

        var now = _clock.UtcNow;
        var subscription = await FindActiveSubscriptionAsync(userId, now, cancellationToken)
            ?? throw AppExceptions.EntitlementRequired(entitlementCode);

        var limit = await FindPlanLimitAsync(subscription.PlanId, entitlementCode, cancellationToken)
            ?? throw AppExceptions.EntitlementRequired(entitlementCode);

        if (limit.LimitValue is null)
        {
            // Unlimited within the plan: nothing to track (keeps SubscriptionUsage small).
            return;
        }

        var used = await FindUsageCountAsync(subscription.Id, entitlementCode,
            subscription.CurrentPeriodStart, cancellationToken);

        if (EntitlementPolicy.IsLimitReached(limit.LimitValue, used))
            throw LimitReached(entitlementCode);

        var incremented = await _db.SubscriptionUsages
            .Where(u => u.SubscriptionId == subscription.Id
                        && u.EntitlementCode == entitlementCode
                        && u.PeriodStart == subscription.CurrentPeriodStart)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.UsedCount, u => u.UsedCount + 1), cancellationToken);

        if (incremented == 0)
        {
            _db.SubscriptionUsages.Add(new SubscriptionUsage
            {
                SubscriptionId = subscription.Id,
                EntitlementCode = entitlementCode,
                PeriodStart = subscription.CurrentPeriodStart,
                UsedCount = 1
            });

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // A concurrent request created the counter row first — increment it atomically and re-check.
                await _db.SubscriptionUsages
                    .Where(u => u.SubscriptionId == subscription.Id
                                && u.EntitlementCode == entitlementCode
                                && u.PeriodStart == subscription.CurrentPeriodStart)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(u => u.UsedCount, u => u.UsedCount + 1), cancellationToken);

                var current = await FindUsageCountAsync(subscription.Id, entitlementCode,
                    subscription.CurrentPeriodStart, cancellationToken);
                if (EntitlementPolicy.IsLimitReached(limit.LimitValue, current))
                    throw LimitReached(entitlementCode);
            }
        }

        _logger.LogInformation("Entitlement usage registered: user {UserId}, code {Code}", userId, entitlementCode);
    }

    // --------------------------------------------------------------------- helpers

    public async Task<Subscription?> FindActiveSubscriptionAsync(Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        await _db.Subscriptions.AsNoTracking()
            .Where(s => s.UserId == userId
                        && s.Status == Domain.Enums.SubscriptionStatus.Active
                        && s.CurrentPeriodEnd > now)
            .OrderByDescending(s => s.CurrentPeriodStart)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<PlanLimit?> FindPlanLimitAsync(Guid planId, string entitlementCode,
        CancellationToken cancellationToken)
    {
        var rows = await _db.PlanEntitlements.AsNoTracking()
            .Where(pe => pe.PlanId == planId && pe.Entitlement.Code == entitlementCode)
            .Take(1)
            .Select(pe => new PlanLimit(pe.LimitValue))
            .ToListAsync(cancellationToken);

        return rows.Count == 0 ? null : rows[0];
    }

    private sealed record PlanLimit(int? LimitValue);

    private async Task<int> FindUsageCountAsync(Guid subscriptionId, string entitlementCode,
        DateTimeOffset periodStart, CancellationToken cancellationToken) =>
        await _db.SubscriptionUsages.AsNoTracking()
            .Where(u => u.SubscriptionId == subscriptionId
                        && u.EntitlementCode == entitlementCode
                        && u.PeriodStart == periodStart)
            .Select(u => (int?)u.UsedCount)
            .FirstOrDefaultAsync(cancellationToken) ?? 0;

    private async Task<bool> IsAdministratorAsync(Guid userId, CancellationToken cancellationToken) =>
        await _db.UserRoles.AsNoTracking()
            .AnyAsync(ur => ur.UserId == userId && ur.Role.Name == SystemRoles.Administrator,
                cancellationToken);

    private static AppException LimitReached(string entitlementCode) =>
        new(ErrorCodes.EntitlementRequired,
            $"Лимит права {entitlementCode} на текущий период исчерпан.",
            StatusCodes.Status403Forbidden);
}
