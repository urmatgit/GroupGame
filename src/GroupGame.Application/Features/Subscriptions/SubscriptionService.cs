using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Identity;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroupGame.Application.Features.Subscriptions;

public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    /// <summary>Shared secret for the payment-provider callback signature (HMAC-SHA256 of the raw body).</summary>
    public string WebhookSecret { get; set; } = "development-billing-webhook-secret-change-me";
}

/// <summary>
/// Plan catalogue, own subscription and the MVP "checkout" plus an idempotent billing webhook stub.
/// Real payment providers (Google Play / App Store / web) plug into the same webhook contract later.
/// </summary>
public sealed class SubscriptionService
{
    private readonly IAppDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly BillingOptions _billing;
    private readonly ILogger<SubscriptionService> _logger;
    private readonly IValidator<CheckoutRequest> _checkoutValidator;
    private readonly IValidator<CancelSubscriptionRequest> _cancelValidator;

    public SubscriptionService(
        IAppDbContext db,
        IUnitOfWork unitOfWork,
        IClock clock,
        IOptions<BillingOptions> billing,
        ILogger<SubscriptionService> logger,
        IValidator<CheckoutRequest> checkoutValidator,
        IValidator<CancelSubscriptionRequest> cancelValidator)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _billing = billing.Value;
        _logger = logger;
        _checkoutValidator = checkoutValidator;
        _cancelValidator = cancelValidator;
    }

    // ------------------------------------------------------------------ catalogue

    public async Task<IReadOnlyList<SubscriptionPlanDto>> GetPlansAsync(CancellationToken cancellationToken = default)
    {
        var plans = await _db.SubscriptionPlans.AsNoTracking()
            .Include(p => p.Entitlements)
            .ThenInclude(pe => pe.Entitlement)
            .Where(p => p.IsActive)
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.PriceAmount)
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
                    .OrderBy(pe => pe.Entitlement.Code)
                    .Select(pe => new PlanEntitlementDto(pe.Entitlement.Code, pe.Entitlement.Name,
                        pe.LimitValue, pe.PeriodDays))
                    .ToList()))
            .ToList();
    }

    // ------------------------------------------------------------------------ me

    public async Task<MySubscriptionDto> GetMySubscriptionAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var subscription = await FindActiveSubscriptionAsync(userId, now, cancellationToken);
        if (subscription is null)
            return new MySubscriptionDto(null, Array.Empty<EntitlementStateDto>());

        var plan = await _db.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == subscription.PlanId, cancellationToken)
            ?? throw new AppException(ErrorCodes.Internal, "Тариф подписки не найден.", 500);

        var entitlements = await BuildEntitlementStatesAsync(subscription, cancellationToken);

        return new MySubscriptionDto(
            new SubscriptionDto(subscription.Id, plan.Code, plan.Name, subscription.Status,
                subscription.StartedAt, subscription.CurrentPeriodStart, subscription.CurrentPeriodEnd,
                subscription.AutoRenew, subscription.CancelledAt, subscription.Provider, entitlements),
            entitlements);
    }

    // -------------------------------------------------------------------- checkout

    /// <summary>
    /// MVP test activation: no real payment provider is charged, the requested plan is activated
    /// immediately. Re-activating the already active plan is idempotent.
    /// </summary>
    public async Task<SubscriptionDto> CheckoutAsync(Guid userId, CheckoutRequest request,
        CancellationToken cancellationToken = default)
    {
        await _checkoutValidator.EnsureValidAsync(request, cancellationToken);

        var now = _clock.UtcNow;
        var plan = await _db.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Code == request.PlanCode && p.IsActive, cancellationToken)
            ?? throw AppExceptions.NotFound("Тариф не найден или недоступен.");

        var current = await FindActiveSubscriptionAsync(userId, now, cancellationToken);
        if (current is not null && current.PlanId == plan.Id)
        {
            return await MapSubscriptionAsync(current, cancellationToken);
        }

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        var subscription = await ActivatePlanCoreAsync(userId, plan, request.Provider, null, now,
            cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        _logger.LogInformation("Test checkout: user {UserId} activated plan {PlanCode}", userId, plan.Code);
        return await MapSubscriptionAsync(subscription, cancellationToken);
    }

    public async Task<SubscriptionDto> CancelAsync(Guid userId, CancelSubscriptionRequest request,
        CancellationToken cancellationToken = default)
    {
        await _cancelValidator.EnsureValidAsync(request, cancellationToken);

        var now = _clock.UtcNow;
        var subscription = await _db.Subscriptions
            .FirstOrDefaultAsync(s => s.UserId == userId
                                      && s.Status == SubscriptionStatus.Active
                                      && s.CurrentPeriodEnd > now, cancellationToken)
            ?? throw AppExceptions.NotFound("Активная подписка не найдена.");

        subscription.AutoRenew = false;
        subscription.CancelledAt ??= now;
        subscription.UpdatedAt = now;

        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Subscription {SubscriptionId} cancelled by user {UserId} ({Reason})",
            subscription.Id, userId, request.Reason ?? "no reason");

        return await MapSubscriptionAsync(subscription, cancellationToken);
    }

    // --------------------------------------------------------------------- webhook

    /// <summary>
    /// Idempotent payment-provider callback. The raw body must be signed with HMAC-SHA256 using
    /// <see cref="BillingOptions.WebhookSecret"/>; each event id is processed at most once.
    /// </summary>
    public async Task<WebhookResultDto> HandleWebhookAsync(string rawBody, string? signature,
        CancellationToken cancellationToken = default)
    {
        if (!VerifySignature(rawBody, signature))
            throw new AppException("INVALID_SIGNATURE", "Неверная подпись платёжного вебхука.",
                StatusCodes.Status401Unauthorized);

        BillingWebhookPayload payload;
        try
        {
            payload = JsonSerializer.Deserialize<BillingWebhookPayload>(rawBody,
                          new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                      ?? throw new JsonException("empty body");
        }
        catch (JsonException)
        {
            throw AppExceptions.Validation("Некорректный JSON вебхука.");
        }

        if (string.IsNullOrWhiteSpace(payload.EventId))
            throw AppExceptions.Validation("Поле eventId обязательно.");
        if (string.IsNullOrWhiteSpace(payload.Type))
            throw AppExceptions.Validation("Поле type обязательно.");

        var eventKey = BuildEventKey(payload.EventId);
        if (await _db.SystemSettings.AsNoTracking().AnyAsync(s => s.Key == eventKey, cancellationToken))
        {
            return new WebhookResultDto("Duplicate", true, null);
        }

        var now = _clock.UtcNow;
        var status = "Ignored";
        Guid? subscriptionId = null;

        User? user = null;
        if (payload.UserId is { } userId)
        {
            user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId
                                                            && u.Status != AccountStatus.Deleted,
                cancellationToken);
        }

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            var normalizedType = payload.Type.Trim().ToLowerInvariant();
            var isActivation = normalizedType is "subscription.activated" or "subscription.renewed"
                or "payment.succeeded";

            if (isActivation && user is not null && !string.IsNullOrWhiteSpace(payload.PlanCode))
            {
                var plan = await _db.SubscriptionPlans.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Code == payload.PlanCode && p.IsActive, cancellationToken);

                if (plan is not null)
                {
                    var provider = ParseProvider(payload.Provider);
                    var subscription = await ActivatePlanCoreAsync(user.Id, plan, provider,
                        payload.ExternalId, now, cancellationToken);
                    await _db.SaveChangesAsync(cancellationToken);
                    subscriptionId = subscription.Id;
                    status = "Activated";
                }
            }
            else if (normalizedType == "subscription.cancelled" && user is not null)
            {
                var active = await FindActiveSubscriptionAsync(user.Id, now, cancellationToken);
                if (active is not null)
                {
                    active.AutoRenew = false;
                    active.CancelledAt = now;
                    active.UpdatedAt = now;
                    subscriptionId = active.Id;
                    status = "Cancelled";
                }
            }

            _db.SystemSettings.Add(new SystemSetting
            {
                Key = eventKey,
                Value = JsonSerializer.Serialize(new
                {
                    payload.EventId,
                    payload.Type,
                    payload.UserId,
                    payload.PlanCode,
                    payload.ExternalId,
                    Status = status,
                    ProcessedAt = now
                }),
                ValueType = SystemSettingValueType.Json,
                Description = "Обработанный платёжный вебхук (идемпотентность)",
                UpdatedAt = now
            });

            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A concurrent delivery of the same event won the unique key race: roll back and report duplicate.
            return new WebhookResultDto("Duplicate", true, null);
        }

        // Fresh instances are not tracked after ExecuteUpdate-free flow; the map below reloads from the database.
        return new WebhookResultDto(status, false, subscriptionId);
    }

    // --------------------------------------------------------------------- helpers

    private async Task<Subscription?> FindActiveSubscriptionAsync(Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        // Tracking on purpose: the same helper is used by cancel/webhook flows that persist changes.
        await _db.Subscriptions
            .Where(s => s.UserId == userId
                        && s.Status == SubscriptionStatus.Active
                        && s.CurrentPeriodEnd > now)
            .OrderByDescending(s => s.CurrentPeriodStart)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Cancels the currently active plan (if any) and adds a new active subscription row.</summary>
    private async Task<Subscription> ActivatePlanCoreAsync(Guid userId, SubscriptionPlan plan,
        PaymentProvider provider, string? externalId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var active = await _db.Subscriptions
            .Where(s => s.UserId == userId
                        && s.Status == SubscriptionStatus.Active
                        && s.CurrentPeriodEnd > now)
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

        _db.Subscriptions.Add(subscription);
        return subscription;
    }

    private async Task<SubscriptionDto> MapSubscriptionAsync(Subscription subscription,
        CancellationToken cancellationToken)
    {
        var plan = await _db.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == subscription.PlanId, cancellationToken)
            ?? throw new AppException(ErrorCodes.Internal, "Тариф подписки не найден.", 500);

        var entitlements = await BuildEntitlementStatesAsync(subscription, cancellationToken);

        return new SubscriptionDto(subscription.Id, plan.Code, plan.Name, subscription.Status,
            subscription.StartedAt, subscription.CurrentPeriodStart, subscription.CurrentPeriodEnd,
            subscription.AutoRenew, subscription.CancelledAt, subscription.Provider, entitlements);
    }

    private async Task<IReadOnlyList<EntitlementStateDto>> BuildEntitlementStatesAsync(
        Subscription subscription, CancellationToken cancellationToken)
    {
        var planEntitlements = await _db.PlanEntitlements.AsNoTracking()
            .Where(pe => pe.PlanId == subscription.PlanId)
            .Select(pe => new
            {
                pe.Entitlement.Code,
                pe.Entitlement.Name,
                pe.LimitValue,
                pe.PeriodDays
            })
            .ToListAsync(cancellationToken);

        var codes = planEntitlements.Select(pe => pe.Code).ToList();
        var usages = codes.Count == 0
            ? new List<SubscriptionUsage>()
            : await _db.SubscriptionUsages.AsNoTracking()
                .Where(u => u.SubscriptionId == subscription.Id && codes.Contains(u.EntitlementCode))
                .ToListAsync(cancellationToken);

        var states = new List<EntitlementStateDto>(planEntitlements.Count);
        foreach (var entitlement in planEntitlements.OrderBy(pe => pe.Code))
        {
            var used = usages.FirstOrDefault(u => u.EntitlementCode == entitlement.Code
                                                  && u.PeriodStart == subscription.CurrentPeriodStart)?.UsedCount ?? 0;

            states.Add(new EntitlementStateDto(entitlement.Code, entitlement.Name, entitlement.LimitValue,
                entitlement.PeriodDays, used, EntitlementPolicy.Remaining(entitlement.LimitValue, used)));
        }

        return states;
    }

    private bool VerifySignature(string rawBody, string? signature)
    {
        if (string.IsNullOrWhiteSpace(_billing.WebhookSecret)) return false;
        if (string.IsNullOrWhiteSpace(signature)) return false;

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_billing.WebhookSecret));
        var computed = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(rawBody)));

        var expected = Encoding.ASCII.GetBytes(computed);
        var actual = Encoding.ASCII.GetBytes(signature.Trim().ToUpperInvariant());
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    private static string BuildEventKey(string eventId)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(eventId)));
        return $"billing.webhook.{hash[..40]}";
    }

    private static PaymentProvider ParseProvider(string? provider) =>
        Enum.TryParse<PaymentProvider>(provider, true, out var parsed) ? parsed : PaymentProvider.Manual;
}
