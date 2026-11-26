using System.Text.Json;
using System.Text.RegularExpressions;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

// -------------------------------------------------------------------- commands

public sealed record CreateAdminPlanCommand(string? Code, string? Name, string? Description,
    decimal? PriceAmount, string? Currency, BillingPeriod? BillingPeriod, bool? IsActive, int? SortOrder,
    IReadOnlyList<PlanEntitlementInputDto>? Entitlements) : ICommand<AdminPlanDto>;

public sealed record UpdateAdminPlanCommand(Guid PlanId, string? Name, string? Description,
    decimal? PriceAmount, string? Currency, BillingPeriod? BillingPeriod, bool? IsActive, int? SortOrder)
    : ICommand<AdminPlanDto>;

/// <summary>Мягкое удаление: запрещено, пока есть активные/ожидающие подписки на тариф.</summary>
public sealed record DeleteAdminPlanCommand(Guid PlanId) : ICommand;

public sealed record SetAdminPlanEntitlementsCommand(Guid PlanId,
    IReadOnlyList<PlanEntitlementInputDto>? Entitlements) : ICommand<AdminPlanDto>;

// -------------------------------------------------------------------- validation

/// <summary>Правила и справочные проверки тарифов (общие для всех команд).</summary>
internal static class AdminPlanValidation
{
    private static readonly Regex PlanCodePattern =
        new("^[a-z0-9][a-z0-9_-]{1,31}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string RequireCode(string? code)
    {
        var normalized = (code ?? string.Empty).Trim().ToLowerInvariant();
        if (!PlanCodePattern.IsMatch(normalized))
        {
            throw AppExceptions.Validation("code тарифа: 2–32 символа, латиница/цифры/«-»/«_».");
        }

        return normalized;
    }

    public static string RequireText(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) throw AppExceptions.Validation($"Поле «{field}» обязательно.");
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw AppExceptions.Validation($"Поле «{field}» не должно превышать {maxLength} символов.");
        }

        return trimmed;
    }

    public static string? TrimOrNull(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    public static decimal ValidatePrice(decimal price)
    {
        if (price < 0) throw AppExceptions.Validation("priceAmount не может быть отрицательной.");
        if (price > 10_000_000m) throw AppExceptions.Validation("priceAmount слишком велика.");
        return decimal.Round(price, 2);
    }

    public static string ValidateCurrency(string? currency)
    {
        var normalized = (currency ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(char.IsLetter))
        {
            throw AppExceptions.Validation("currency должен быть ISO 4217 кодом из 3 букв.");
        }

        return normalized;
    }

    public static async Task<int> NextSortOrderAsync(IAppDbContext db, CancellationToken cancellationToken) =>
        await db.SubscriptionPlans.AnyAsync(cancellationToken)
            ? await db.SubscriptionPlans.MaxAsync(plan => plan.SortOrder, cancellationToken) + 1
            : 1;

    public sealed record ResolvedEntitlement(Guid EntitlementId, string Code, int? LimitValue,
        int? PeriodDays);

    public static async Task<IReadOnlyList<ResolvedEntitlement>> ResolveEntitlementsAsync(IAppDbContext db,
        IReadOnlyList<PlanEntitlementInputDto>? inputs, CancellationToken cancellationToken)
    {
        if (inputs is null || inputs.Count == 0) return Array.Empty<ResolvedEntitlement>();

        var catalogue = await db.Entitlements.AsNoTracking().ToListAsync(cancellationToken);
        var resolved = new List<ResolvedEntitlement>(inputs.Count);
        var usedIds = new HashSet<Guid>();

        foreach (var input in inputs)
        {
            Entitlement? entitlement = null;
            if (input.EntitlementId is not null)
            {
                entitlement = catalogue.FirstOrDefault(item => item.Id == input.EntitlementId.Value);
            }

            if (entitlement is null && !string.IsNullOrWhiteSpace(input.Code))
            {
                var code = input.Code.Trim().ToUpperInvariant();
                entitlement = catalogue.FirstOrDefault(item =>
                    item.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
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
                throw AppExceptions.Validation(
                    "limitValue должен быть положительным или пустым (без ограничения).");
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
}

/// <summary>Единый формат записи админского действия с тарифом в AuditLog.</summary>
internal static class AdminPlanAudit
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public static Task WriteAsync(IAuditLogger audit, ICurrentUser currentUser, string action, Guid planId,
        object details, CancellationToken cancellationToken) =>
        audit.LogAsync(action, "SubscriptionPlan", planId,
            JsonSerializer.Serialize(new { actorUserId = currentUser.UserId, details }, AuditJson),
            cancellationToken);
}

// -------------------------------------------------------------------- handlers

public sealed class CreateAdminPlanCommandHandler
    : ICommandHandler<CreateAdminPlanCommand, AdminPlanDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public CreateAdminPlanCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
    }

    public async Task<AdminPlanDto> HandleAsync(CreateAdminPlanCommand command,
        CancellationToken cancellationToken)
    {
        var code = AdminPlanValidation.RequireCode(command.Code);
        var name = AdminPlanValidation.RequireText(command.Name, "name", 128);
        if (await _db.SubscriptionPlans.AnyAsync(plan => plan.Code == code, cancellationToken))
        {
            throw AppExceptions.Conflict("Тариф с таким кодом уже существует.");
        }

        var plan = new SubscriptionPlan
        {
            Code = code,
            Name = name,
            Description = AdminPlanValidation.TrimOrNull(command.Description, 2000),
            PriceAmount = AdminPlanValidation.ValidatePrice(command.PriceAmount ?? 0m),
            Currency = AdminPlanValidation.ValidateCurrency(command.Currency ?? "RUB"),
            BillingPeriod = command.BillingPeriod ?? BillingPeriod.Month,
            IsActive = command.IsActive ?? true,
            SortOrder = command.SortOrder
                        ?? await AdminPlanValidation.NextSortOrderAsync(_db, cancellationToken)
        };
        _db.SubscriptionPlans.Add(plan);

        var entitlements = await AdminPlanValidation.ResolveEntitlementsAsync(_db, command.Entitlements,
            cancellationToken);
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
        await AdminPlanAudit.WriteAsync(_audit, _currentUser, "plans.create", plan.Id,
            new { plan.Code, plan.Name, plan.PriceAmount, entitlements = entitlements.Count },
            cancellationToken);

        return await AdminPlanReads.GetPlanAsync(_db, plan.Id, cancellationToken);
    }
}

public sealed class UpdateAdminPlanCommandHandler
    : ICommandHandler<UpdateAdminPlanCommand, AdminPlanDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public UpdateAdminPlanCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
    }

    public async Task<AdminPlanDto> HandleAsync(UpdateAdminPlanCommand command,
        CancellationToken cancellationToken)
    {
        var plan = await _db.SubscriptionPlans
                       .FirstOrDefaultAsync(item => item.Id == command.PlanId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Тариф не найден.");

        if (command.Name is not null) plan.Name = AdminPlanValidation.RequireText(command.Name, "name", 128);
        if (command.Description is not null)
            plan.Description = AdminPlanValidation.TrimOrNull(command.Description, 2000);
        if (command.PriceAmount is not null)
            plan.PriceAmount = AdminPlanValidation.ValidatePrice(command.PriceAmount.Value);
        if (command.Currency is not null) plan.Currency = AdminPlanValidation.ValidateCurrency(command.Currency);
        if (command.BillingPeriod is not null) plan.BillingPeriod = command.BillingPeriod.Value;
        if (command.IsActive is not null) plan.IsActive = command.IsActive.Value;
        if (command.SortOrder is not null) plan.SortOrder = command.SortOrder.Value;

        await _db.SaveChangesAsync(cancellationToken);
        await AdminPlanAudit.WriteAsync(_audit, _currentUser, "plans.update", plan.Id,
            new { plan.Name, plan.PriceAmount, plan.IsActive, plan.SortOrder }, cancellationToken);

        return await AdminPlanReads.GetPlanAsync(_db, plan.Id, cancellationToken);
    }
}

public sealed class DeleteAdminPlanCommandHandler : ICommandHandler<DeleteAdminPlanCommand>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public DeleteAdminPlanCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
    }

    public async Task HandleAsync(DeleteAdminPlanCommand command, CancellationToken cancellationToken)
    {
        var plan = await _db.SubscriptionPlans
                       .FirstOrDefaultAsync(item => item.Id == command.PlanId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Тариф не найден.");

        var activeSubscriptions = await _db.Subscriptions.CountAsync(
            subscription => subscription.PlanId == command.PlanId
                            && (subscription.Status == SubscriptionStatus.Active
                                || subscription.Status == SubscriptionStatus.Pending), cancellationToken);
        if (activeSubscriptions > 0)
        {
            throw AppExceptions.Conflict(
                $"У тарифа есть активные подписки ({activeSubscriptions}): деактивируйте тариф (isActive=false) вместо удаления.");
        }

        plan.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        await AdminPlanAudit.WriteAsync(_audit, _currentUser, "plans.deactivate", plan.Id,
            new { plan.Code }, cancellationToken);
    }
}

public sealed class SetAdminPlanEntitlementsCommandHandler
    : ICommandHandler<SetAdminPlanEntitlementsCommand, AdminPlanDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public SetAdminPlanEntitlementsCommandHandler(IAppDbContext db, IAuditLogger audit,
        ICurrentUser currentUser)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
    }

    public async Task<AdminPlanDto> HandleAsync(SetAdminPlanEntitlementsCommand command,
        CancellationToken cancellationToken)
    {
        var plan = await _db.SubscriptionPlans
                       .FirstOrDefaultAsync(item => item.Id == command.PlanId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Тариф не найден.");

        var entitlements = await AdminPlanValidation.ResolveEntitlementsAsync(_db, command.Entitlements,
            cancellationToken);

        var existing = await _db.PlanEntitlements
            .Where(link => link.PlanId == command.PlanId)
            .ToListAsync(cancellationToken);
        _db.PlanEntitlements.RemoveRange(existing);

        foreach (var entitlement in entitlements)
        {
            _db.PlanEntitlements.Add(new PlanEntitlement
            {
                PlanId = command.PlanId,
                EntitlementId = entitlement.EntitlementId,
                LimitValue = entitlement.LimitValue,
                PeriodDays = entitlement.PeriodDays
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        await AdminPlanAudit.WriteAsync(_audit, _currentUser, "plans.entitlements", plan.Id,
            new { codes = entitlements.Select(entitlement => entitlement.Code).ToArray() },
            cancellationToken);

        return await AdminPlanReads.GetPlanAsync(_db, plan.Id, cancellationToken);
    }
}
