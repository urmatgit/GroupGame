using System.Text.Json;
using System.Text.RegularExpressions;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>
/// Subscription plans CRUD + plan entitlements (ТЗ §15/§18, docs/API.md §Админ-панель).
/// Plans are never physically deleted while active subscriptions exist; they are deactivated instead,
/// so billing history stays readable. Every mutation is audited.
/// </summary>
public sealed partial class AdminPlansService
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public AdminPlansService(IAppDbContext db, IClock clock, IAuditLogger audit, ICurrentUser currentUser)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
        _currentUser = currentUser;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{1,31}$")]
    private static partial Regex PlanCodePattern();

    // ---------------------------------------------------------------- plans

    public async Task<IReadOnlyList<AdminPlanDto>> GetPlansAsync(CancellationToken cancellationToken = default)
    {
        var plans = await _db.SubscriptionPlans.AsNoTracking()
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Name)
            .Select(p => new AdminPlanDto(p.Id, p.Code, p.Name, p.Description, p.PriceAmount, p.Currency,
                p.BillingPeriod, p.IsActive, p.SortOrder,
                p.Entitlements.Select(e => new PlanEntitlementDto(e.EntitlementId, e.Entitlement.Code,
                    e.Entitlement.Name, e.LimitValue, e.PeriodDays)).ToList(),
                0, p.CreatedAt, p.UpdatedAt))
            .ToListAsync(cancellationToken);

        var planIds = plans.Select(p => p.Id).ToArray();
        if (planIds.Length == 0) return plans;

        var activeSubscriptionCounts = await _db.Subscriptions.AsNoTracking()
            .Where(s => planIds.Contains(s.PlanId) && s.Status == SubscriptionStatus.Active)
            .GroupBy(s => s.PlanId)
            .Select(group => new { PlanId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var counts = activeSubscriptionCounts.ToDictionary(row => row.PlanId, row => row.Count);

        return plans
            .Select(plan => plan with { ActiveSubscriptions = counts.GetValueOrDefault(plan.Id) })
            .ToList();
    }

    public async Task<AdminPlanDto> CreatePlanAsync(CreatePlanRequest request,
        CancellationToken cancellationToken = default)
    {
        var code = (request.Code ?? string.Empty).Trim().ToLowerInvariant();
        if (!PlanCodePattern().IsMatch(code))
        {
            throw AppExceptions.Validation("code тарифа: 2–32 символа, латиница/цифры/«-»/«_».");
        }

        var name = RequireText(request.Name, "name", 128);
        if (await _db.SubscriptionPlans.AnyAsync(p => p.Code == code, cancellationToken))
        {
            throw AppExceptions.Conflict("Тариф с таким кодом уже существует.");
        }

        var sortOrder = request.SortOrder
                        ?? (await _db.SubscriptionPlans.AnyAsync(cancellationToken)
                            ? await _db.SubscriptionPlans.MaxAsync(p => p.SortOrder, cancellationToken) + 1
                            : 1);

        var plan = new SubscriptionPlan
        {
            Code = code,
            Name = name,
            Description = TrimOrNull(request.Description, 2000),
            PriceAmount = ValidatePrice(request.PriceAmount ?? 0m),
            Currency = ValidateCurrency(request.Currency ?? "RUB"),
            BillingPeriod = request.BillingPeriod ?? BillingPeriod.Month,
            IsActive = request.IsActive ?? true,
            SortOrder = sortOrder
        };
        _db.SubscriptionPlans.Add(plan);

        var entitlements = await ResolveEntitlementsAsync(request.Entitlements, cancellationToken);
        foreach (var entitlement in entitlements)
        {
            _db.PlanEntitlements.Add(new PlanEntitlement
            {
                Plan = plan,
                EntitlementId = entitlement.EntitlementId,
                LimitValue = entitlement.LimitValue,
                PeriodDays = entitlement.PeriodDays
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("plans.create", "SubscriptionPlan", plan.Id,
            new { plan.Code, plan.Name, plan.PriceAmount, entitlements = entitlements.Count }, cancellationToken);

        return await GetPlanAsync(plan.Id, cancellationToken);
    }

    public async Task<AdminPlanDto> UpdatePlanAsync(Guid id, UpdatePlanRequest request,
        CancellationToken cancellationToken = default)
    {
        var plan = await _db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
                   ?? throw AppExceptions.NotFound("Тариф не найден.");

        if (request.Name is not null) plan.Name = RequireText(request.Name, "name", 128);
        if (request.Description is not null) plan.Description = TrimOrNull(request.Description, 2000);
        if (request.PriceAmount is not null) plan.PriceAmount = ValidatePrice(request.PriceAmount.Value);
        if (request.Currency is not null) plan.Currency = ValidateCurrency(request.Currency);
        if (request.BillingPeriod is not null) plan.BillingPeriod = request.BillingPeriod.Value;
        if (request.IsActive is not null) plan.IsActive = request.IsActive.Value;
        if (request.SortOrder is not null) plan.SortOrder = request.SortOrder.Value;

        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("plans.update", "SubscriptionPlan", plan.Id,
            new { plan.Name, plan.PriceAmount, plan.IsActive, plan.SortOrder }, cancellationToken);

        return await GetPlanAsync(plan.Id, cancellationToken);
    }

    /// <summary>Soft delete: refused while the plan has active subscriptions.</summary>
    public async Task DeletePlanAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var plan = await _db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
                   ?? throw AppExceptions.NotFound("Тариф не найден.");

        var activeSubscriptions = await _db.Subscriptions.CountAsync(
            s => s.PlanId == id && (s.Status == SubscriptionStatus.Active
                                    || s.Status == SubscriptionStatus.Pending), cancellationToken);
        if (activeSubscriptions > 0)
        {
            throw AppExceptions.Conflict(
                $"У тарифа есть активные подписки ({activeSubscriptions}): деактивируйте тариф (isActive=false) вместо удаления.");
        }

        plan.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("plans.deactivate", "SubscriptionPlan", plan.Id, new { plan.Code }, cancellationToken);
    }

    public async Task<AdminPlanDto> SetEntitlementsAsync(Guid id, UpdatePlanEntitlementsRequest request,
        CancellationToken cancellationToken = default)
    {
        var plan = await _db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
                   ?? throw AppExceptions.NotFound("Тариф не найден.");

        var entitlements = await ResolveEntitlementsAsync(request.Entitlements, cancellationToken);

        var existing = await _db.PlanEntitlements.Where(pe => pe.PlanId == id).ToListAsync(cancellationToken);
        _db.PlanEntitlements.RemoveRange(existing);

        foreach (var entitlement in entitlements)
        {
            _db.PlanEntitlements.Add(new PlanEntitlement
            {
                PlanId = id,
                EntitlementId = entitlement.EntitlementId,
                LimitValue = entitlement.LimitValue,
                PeriodDays = entitlement.PeriodDays
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        await AuditAsync("plans.entitlements", "SubscriptionPlan", plan.Id,
            new { codes = entitlements.Select(e => e.Code).ToArray() }, cancellationToken);

        return await GetPlanAsync(plan.Id, cancellationToken);
    }

    private async Task<AdminPlanDto> GetPlanAsync(Guid id, CancellationToken cancellationToken)
    {
        var plans = await GetPlansAsync(cancellationToken);
        return plans.FirstOrDefault(p => p.Id == id) ?? throw AppExceptions.NotFound("Тариф не найден.");
    }

    private sealed record ResolvedEntitlement(Guid EntitlementId, string Code, int? LimitValue, int? PeriodDays);

    private async Task<IReadOnlyList<ResolvedEntitlement>> ResolveEntitlementsAsync(
        IReadOnlyList<PlanEntitlementInputDto>? inputs, CancellationToken cancellationToken)
    {
        if (inputs is null || inputs.Count == 0) return Array.Empty<ResolvedEntitlement>();

        var catalogue = await _db.Entitlements.AsNoTracking().ToListAsync(cancellationToken);
        var resolved = new List<ResolvedEntitlement>(inputs.Count);
        var usedIds = new HashSet<Guid>();

        foreach (var input in inputs)
        {
            Entitlement? entitlement = null;
            if (input.EntitlementId is not null)
            {
                entitlement = catalogue.FirstOrDefault(e => e.Id == input.EntitlementId.Value);
            }

            if (entitlement is null && !string.IsNullOrWhiteSpace(input.Code))
            {
                var code = input.Code.Trim().ToUpperInvariant();
                entitlement = catalogue.FirstOrDefault(e => e.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            }

            if (entitlement is null)
            {
                throw AppExceptions.Validation(
                    $"Право не найдено: {(string.IsNullOrWhiteSpace(input.Code) ? input.EntitlementId?.ToString() : input.Code)}.");
            }

            if (!usedIds.Add(entitlement.Id))
            {
                throw AppExceptions.Validation($"Право {entitlement.Code} указано дважды.");
            }

            if (input.LimitValue is <= 0)
            {
                throw AppExceptions.Validation("limitValue должен быть положительным или пустым (без ограничения).");
            }

            if (input.PeriodDays is <= 0)
            {
                throw AppExceptions.Validation("periodDays должен быть положительным или пустым.");
            }

            resolved.Add(new ResolvedEntitlement(entitlement.Id, entitlement.Code, input.LimitValue,
                input.PeriodDays));
        }

        return resolved;
    }

    // ---------------------------------------------------------------- helpers

    private static string RequireText(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) throw AppExceptions.Validation($"Поле «{field}» обязательно.");
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw AppExceptions.Validation($"Поле «{field}» не должно превышать {maxLength} символов.");
        }

        return trimmed;
    }

    private static string? TrimOrNull(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static decimal ValidatePrice(decimal price)
    {
        if (price < 0) throw AppExceptions.Validation("priceAmount не может быть отрицательной.");
        if (price > 10_000_000m) throw AppExceptions.Validation("priceAmount слишком велика.");
        return decimal.Round(price, 2);
    }

    private static string ValidateCurrency(string? currency)
    {
        var normalized = (currency ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(char.IsLetter))
        {
            throw AppExceptions.Validation("currency должен быть ISO 4217 кодом из 3 букв.");
        }

        return normalized;
    }

    private Task AuditAsync(string action, string entityType, Guid entityId, object details,
        CancellationToken cancellationToken) =>
        _audit.LogAsync(action, entityType, entityId,
            JsonSerializer.Serialize(new { actorUserId = _currentUser.UserId, details }, AuditJson),
            cancellationToken);
}
