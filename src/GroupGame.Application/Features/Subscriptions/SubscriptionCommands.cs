using System.Text.Json;
using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Payments;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Identity;
using GroupGame.Application.Features.Legal;
using GroupGame.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroupGame.Application.Features.Subscriptions;

/// <summary>MVP-активация тарифа без реального платежа (повторная активация текущего плана идемпотентна).</summary>
public sealed record CheckoutCommand(string PlanCode, PaymentProvider Provider = PaymentProvider.Manual,
    bool AcceptOrganizerAgreement = false) : ICommand<SubscriptionDto>;

/// <summary>Отмена автопродления; доступ к правам сохраняется до конца текущего периода.</summary>
public sealed record CancelSubscriptionCommand(string? Reason) : ICommand<SubscriptionDto>;

/// <summary>
/// Идемпотентный платёжный callback. Сырое тело должно быть подписано HMAC-SHA256
/// (<see cref="BillingOptions.WebhookSecret"/>); каждый eventId обрабатывается не более одного раза.
/// </summary>
public sealed record HandleBillingWebhookCommand(string RawBody, string? Signature) : ICommand<WebhookResultDto>;

public sealed class CheckoutCommandHandler : ICommandHandler<CheckoutCommand, SubscriptionDto>
{
    private readonly IAppDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IValidator<CheckoutCommand> _validator;
    private readonly IAuditLogger _audit;
    private readonly IPaymentGateway _paymentGateway;
    private readonly ILogger<CheckoutCommandHandler> _logger;

    public CheckoutCommandHandler(IAppDbContext db, IUnitOfWork unitOfWork, ICurrentUser currentUser,
        IClock clock, IValidator<CheckoutCommand> validator, IAuditLogger audit, IPaymentGateway paymentGateway,
        ILogger<CheckoutCommandHandler> logger)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _validator = validator;
        _audit = audit;
        _paymentGateway = paymentGateway;
        _logger = logger;
    }

    public async Task<SubscriptionDto> HandleAsync(CheckoutCommand command, CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var now = _clock.UtcNow;
        var plan = await _db.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.Code == command.PlanCode && entity.IsActive,
                cancellationToken)
            ?? throw AppExceptions.NotFound("Тариф не найден или недоступен.");

        var userId = _currentUser.RequireUserId();

        await _audit.LogAsync("legal.organizer_agreement.accepted", "User", userId,
            JsonSerializer.Serialize(new
            {
                document = LegalDocumentCatalog.OrganizerAgreementCode,
                version = LegalDocumentCatalog.Version
            }), cancellationToken);

        var current = await SubscriptionSupport.FindActiveSubscriptionAsync(_db, userId, now,
            cancellationToken);
        if (current is not null && current.PlanId == plan.Id)
        {
            return await SubscriptionSupport.MapSubscriptionAsync(_db, current, cancellationToken);
        }

        // Идемпотентность: уже созданный и ещё не оплаченный/не подтверждённый платёж по этому
        // тарифу переиспользуется — клиент снова покажет симулятор оплаты.
        var awaitingPayment = await _db.Subscriptions
            .Where(subscription => subscription.UserId == userId
                                   && subscription.PlanId == plan.Id
                                   && (subscription.Status == SubscriptionStatus.Pending
                                       || subscription.Status == SubscriptionStatus.PendingApproval))
            .OrderByDescending(subscription => subscription.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (awaitingPayment is not null)
        {
            return await SubscriptionSupport.MapSubscriptionAsync(_db, awaitingPayment, cancellationToken);
        }

        // Платёж создаёт заменяемый IPaymentGateway: в MVP — симулятор внешнего сервиса.
        // Подписка остаётся неоплаченной (Pending) до «оплаты» на странице-симуляторе,
        // а активируется только после подтверждения администратором.
        var payment = await _paymentGateway.CreatePaymentAsync(
            new PaymentRequest(userId, plan.Code, plan.PriceAmount, plan.Currency,
                $"Подписка «{plan.Name}»"), cancellationToken);
        if (payment.Status == PaymentResultStatus.Failed)
        {
            throw new AppException(ErrorCodes.PaymentUnavailable,
                payment.FailureReason ?? "Онлайн-оплата недоступна.", 503);
        }

        var provider = string.Equals(payment.ProviderName, PaymentGatewayNames.Simulated,
            StringComparison.OrdinalIgnoreCase)
            ? PaymentProvider.Simulated
            : command.Provider;

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        var pending = new Domain.Entities.Subscription
        {
            UserId = userId,
            PlanId = plan.Id,
            Status = SubscriptionStatus.Pending,
            StartedAt = now,
            CurrentPeriodStart = now,
            CurrentPeriodEnd = plan.BillingPeriod == BillingPeriod.Year
                ? now.AddYears(1)
                : now.AddMonths(1),
            AutoRenew = true,
            Provider = provider,
            ExternalId = payment.ProviderPaymentId,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.Subscriptions.Add(pending);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        _logger.LogInformation("Checkout created: user {UserId} plan {PlanCode}, payment {PaymentId} ({Provider})",
            userId, plan.Code, payment.ProviderPaymentId, payment.ProviderName);

        return await SubscriptionSupport.MapSubscriptionAsync(_db, pending, cancellationToken);
    }
}

public sealed class CancelSubscriptionCommandHandler : ICommandHandler<CancelSubscriptionCommand, SubscriptionDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IValidator<CancelSubscriptionCommand> _validator;
    private readonly ILogger<CancelSubscriptionCommandHandler> _logger;

    public CancelSubscriptionCommandHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IValidator<CancelSubscriptionCommand> validator,
        ILogger<CancelSubscriptionCommandHandler> logger)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _validator = validator;
        _logger = logger;
    }

    public async Task<SubscriptionDto> HandleAsync(CancelSubscriptionCommand command,
        CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var userId = _currentUser.RequireUserId();
        var now = _clock.UtcNow;

        var subscription = await _db.Subscriptions
            .FirstOrDefaultAsync(entity => entity.UserId == userId
                                           && entity.Status == SubscriptionStatus.Active
                                           && entity.CurrentPeriodEnd > now, cancellationToken)
            ?? throw AppExceptions.NotFound("Активная подписка не найдена.");

        subscription.AutoRenew = false;
        subscription.CancelledAt ??= now;
        subscription.UpdatedAt = now;

        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Subscription {SubscriptionId} cancelled by user {UserId} ({Reason})",
            subscription.Id, userId, command.Reason ?? "no reason");

        return await SubscriptionSupport.MapSubscriptionAsync(_db, subscription, cancellationToken);
    }
}

public sealed class HandleBillingWebhookCommandHandler : ICommandHandler<HandleBillingWebhookCommand, WebhookResultDto>
{
    private readonly IAppDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly BillingOptions _billing;
    private readonly IPaymentGateway _paymentGateway;
    private readonly ILogger<HandleBillingWebhookCommandHandler> _logger;

    public HandleBillingWebhookCommandHandler(IAppDbContext db, IUnitOfWork unitOfWork, IClock clock,
        IOptions<BillingOptions> billing, IPaymentGateway paymentGateway,
        ILogger<HandleBillingWebhookCommandHandler> logger)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _billing = billing.Value;
        _paymentGateway = paymentGateway;
        _logger = logger;
    }

    public async Task<WebhookResultDto> HandleAsync(HandleBillingWebhookCommand command,
        CancellationToken cancellationToken)
    {
        // Webhook is not a payment channel while the provider is disabled (Production default).
        if (string.Equals(_paymentGateway.ProviderName, DisabledPaymentGateway.ProviderCode,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException("BILLING_UNAVAILABLE",
                "Платёжный вебхук отключён: платёжный провайдер не настроен.",
                StatusCodes.Status503ServiceUnavailable);
        }

        if (string.IsNullOrWhiteSpace(_billing.WebhookSecret))
        {
            throw new AppException("BILLING_UNAVAILABLE",
                "Платёжный вебхук не настроен: не задан Billing:WebhookSecret.",
                StatusCodes.Status503ServiceUnavailable);
        }

        if (!SubscriptionSupport.VerifySignature(_billing, command.RawBody, command.Signature))
            throw new AppException("INVALID_SIGNATURE", "Неверная подпись платёжного вебхука.",
                StatusCodes.Status401Unauthorized);

        BillingWebhookPayload payload;
        try
        {
            payload = JsonSerializer.Deserialize<BillingWebhookPayload>(command.RawBody,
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

        var eventKey = SubscriptionSupport.BuildEventKey(payload.EventId);
        if (await _db.SystemSettings.AsNoTracking()
                .AnyAsync(setting => setting.Key == eventKey, cancellationToken))
        {
            return new WebhookResultDto("Duplicate", true, null);
        }

        var now = _clock.UtcNow;
        var status = "Ignored";
        Guid? subscriptionId = null;

        Domain.Entities.User? user = null;
        if (payload.UserId is { } userId)
        {
            user = await _db.Users.FirstOrDefaultAsync(entity => entity.Id == userId
                                                                 && entity.Status != AccountStatus.Deleted,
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
                    .FirstOrDefaultAsync(entity => entity.Code == payload.PlanCode && entity.IsActive,
                        cancellationToken);

                if (plan is not null)
                {
                    var subscription = await SubscriptionSupport.ActivatePlanCoreAsync(_db, user.Id, plan,
                        SubscriptionSupport.ParseProvider(payload.Provider), payload.ExternalId, now,
                        cancellationToken);
                    await _db.SaveChangesAsync(cancellationToken);
                    subscriptionId = subscription.Id;
                    status = "Activated";
                }
            }
            else if (normalizedType == "subscription.cancelled" && user is not null)
            {
                // Отслеживаемая сущность: отмена должна сохраниться, read-only хелпер здесь не подходит.
                var active = await _db.Subscriptions
                    .FirstOrDefaultAsync(subscription => subscription.UserId == user.Id
                                                         && subscription.Status == SubscriptionStatus.Active
                                                         && subscription.CurrentPeriodEnd > now,
                        cancellationToken);
                if (active is not null)
                {
                    active.AutoRenew = false;
                    active.CancelledAt = now;
                    active.UpdatedAt = now;
                    subscriptionId = active.Id;
                    status = "Cancelled";
                }
            }

            _db.SystemSettings.Add(new Domain.Entities.SystemSetting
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
            // Конкурентная доставка того же события выиграла гонку уникального ключа.
            _logger.LogWarning("Duplicate billing webhook event {EventId} discarded", payload.EventId);
            return new WebhookResultDto("Duplicate", true, null);
        }

        return new WebhookResultDto(status, false, subscriptionId);
    }
}
