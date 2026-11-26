using System.Text.Json;
using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Admin;
using GroupGame.Application.Features.Identity;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroupGame.Application.Features.Subscriptions;

/// <summary>
/// «Оплата» на странице-симуляторе внешнего платёжного сервиса. Переводит подписку из
/// <c>Pending</c> в <c>PendingApproval</c>: платёж проведён, ждёт подтверждения администратора.
/// </summary>
public sealed record SimulateSubscriptionPaymentCommand(Guid SubscriptionId) : ICommand<SubscriptionDto>;

/// <summary>Администратор подтверждает оплату — подписка активируется (ТЗ §14.3, §15).</summary>
public sealed record ConfirmSubscriptionPaymentCommand(Guid SubscriptionId) : ICommand<AdminSubscriptionDto>;

/// <summary>Администратор отклоняет оплату — подписка переходит в <c>Cancelled</c>.</summary>
public sealed record RejectSubscriptionPaymentCommand(Guid SubscriptionId, string? Reason = null)
    : ICommand<AdminSubscriptionDto>;

public sealed class SimulateSubscriptionPaymentCommandHandler
    : ICommandHandler<SimulateSubscriptionPaymentCommand, SubscriptionDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IPaymentGateway _paymentGateway;
    private readonly ILogger<SimulateSubscriptionPaymentCommandHandler> _logger;

    public SimulateSubscriptionPaymentCommandHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IPaymentGateway paymentGateway, ILogger<SimulateSubscriptionPaymentCommandHandler> logger)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _paymentGateway = paymentGateway;
        _logger = logger;
    }

    public async Task<SubscriptionDto> HandleAsync(SimulateSubscriptionPaymentCommand command,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var subscription = await _db.Subscriptions
            .FirstOrDefaultAsync(entity => entity.Id == command.SubscriptionId && entity.UserId == userId,
                cancellationToken)
            ?? throw AppExceptions.NotFound("Подписка не найдена.");

        if (subscription.Status == SubscriptionStatus.PendingApproval)
        {
            return await SubscriptionSupport.MapSubscriptionAsync(_db, subscription, cancellationToken);
        }

        if (subscription.Status != SubscriptionStatus.Pending)
        {
            throw AppExceptions.Conflict("Платёж по этой подписке уже не ожидает оплаты.");
        }

        if (!string.Equals(_paymentGateway.ProviderName, PaymentGatewayNames.Simulated,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(ErrorCodes.PaymentUnavailable,
                "Симулятор оплаты доступен только в режимах Development и Test. " +
                "В Production оплата выполняется через реальный платёжный сервис, " +
                "а подписку активирует администратор.", 503);
        }

        var now = _clock.UtcNow;
        subscription.PaidAt = now;
        subscription.Status = SubscriptionStatus.PendingApproval;
        subscription.UpdatedAt = now;
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Simulated payment {PaymentId} for subscription {SubscriptionId} awaits admin approval",
            subscription.ExternalId, subscription.Id);

        return await SubscriptionSupport.MapSubscriptionAsync(_db, subscription, cancellationToken);
    }
}

public sealed class ConfirmSubscriptionPaymentCommandHandler
    : ICommandHandler<ConfirmSubscriptionPaymentCommand, AdminSubscriptionDto>
{
    private readonly IAppDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly INotificationService _notifications;

    public ConfirmSubscriptionPaymentCommandHandler(IAppDbContext db, IUnitOfWork unitOfWork,
        ICurrentUser currentUser, IClock clock, IAuditLogger audit, INotificationService notifications)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _audit = audit;
        _notifications = notifications;
    }

    public async Task<AdminSubscriptionDto> HandleAsync(ConfirmSubscriptionPaymentCommand command,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);

        var subscription = await _db.Subscriptions
            .FirstOrDefaultAsync(entity => entity.Id == command.SubscriptionId, cancellationToken)
            ?? throw AppExceptions.NotFound("Подписка не найдена.");

        if (subscription.Status != SubscriptionStatus.PendingApproval)
        {
            throw AppExceptions.Conflict("Оплата не ожидает подтверждения администратора.");
        }

        var plan = await _db.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.Id == subscription.PlanId, cancellationToken)
            ?? throw AppExceptions.NotFound("Тариф подписки не найден.");

        // Новая оплаченная подписка заменяет ранее активную.
        var active = await _db.Subscriptions
            .Where(entity => entity.UserId == subscription.UserId
                             && entity.Id != subscription.Id
                             && entity.Status == SubscriptionStatus.Active
                             && entity.CurrentPeriodEnd > now)
            .ToListAsync(cancellationToken);
        foreach (var previous in active)
        {
            previous.Status = SubscriptionStatus.Cancelled;
            previous.CancelledAt ??= now;
            previous.AutoRenew = false;
            previous.UpdatedAt = now;
        }

        subscription.Status = SubscriptionStatus.Active;
        subscription.StartedAt = now;
        subscription.CurrentPeriodStart = now;
        subscription.CurrentPeriodEnd = plan.BillingPeriod == BillingPeriod.Year
            ? now.AddYears(1)
            : now.AddMonths(1);
        subscription.ConfirmedAt = now;
        subscription.ConfirmedByUserId = _currentUser.RequireUserId();
        subscription.AutoRenew = true;
        subscription.UpdatedAt = now;

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await _audit.LogAsync("subscription.payment_confirm", "Subscription", subscription.Id,
            JsonSerializer.Serialize(new { subscription.ExternalId, subscription.PlanId, subscription.UserId }),
            cancellationToken);

        await _notifications.NotifyAsync(subscription.UserId, NotificationType.SubscriptionChanged,
            "Подписка активирована",
            $"Оплата подтверждена администратором: тариф «{plan.Name}» активен до {subscription.CurrentPeriodEnd:u}.",
            new { subscriptionId = subscription.Id }, cancellationToken);

        return await AdminSubscriptionReads.LoadAsync(_db, subscription.Id, cancellationToken);
    }
}

public sealed class RejectSubscriptionPaymentCommandHandler
    : ICommandHandler<RejectSubscriptionPaymentCommand, AdminSubscriptionDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly INotificationService _notifications;
    private readonly IValidator<RejectSubscriptionPaymentCommand> _validator;

    public RejectSubscriptionPaymentCommandHandler(IAppDbContext db, IClock clock, IAuditLogger audit,
        INotificationService notifications, IValidator<RejectSubscriptionPaymentCommand> validator)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
        _notifications = notifications;
        _validator = validator;
    }

    public async Task<AdminSubscriptionDto> HandleAsync(RejectSubscriptionPaymentCommand command,
        CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var subscription = await _db.Subscriptions
            .FirstOrDefaultAsync(entity => entity.Id == command.SubscriptionId, cancellationToken)
            ?? throw AppExceptions.NotFound("Подписка не найдена.");

        if (subscription.Status is not (SubscriptionStatus.Pending or SubscriptionStatus.PendingApproval))
        {
            throw AppExceptions.Conflict("Оплата по этой подписке не ожидает рассмотрения.");
        }

        var now = _clock.UtcNow;
        subscription.Status = SubscriptionStatus.Cancelled;
        subscription.CancelledAt = now;
        subscription.AutoRenew = false;
        subscription.UpdatedAt = now;
        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync("subscription.payment_reject", "Subscription", subscription.Id,
            JsonSerializer.Serialize(new { command.Reason, subscription.ExternalId }), cancellationToken);

        await _notifications.NotifyAsync(subscription.UserId, NotificationType.SubscriptionChanged,
            "Оплата отклонена",
            string.IsNullOrWhiteSpace(command.Reason)
                ? "Администратор отклонил оплату подписки. Попробуйте оформить подписку ещё раз."
                : $"Администратор отклонил оплату подписки: {command.Reason}",
            new { subscriptionId = subscription.Id }, cancellationToken);

        return await AdminSubscriptionReads.LoadAsync(_db, subscription.Id, cancellationToken);
    }
}

public sealed class SimulateSubscriptionPaymentCommandValidator
    : AbstractValidator<SimulateSubscriptionPaymentCommand>
{
    public SimulateSubscriptionPaymentCommandValidator()
    {
        RuleFor(command => command.SubscriptionId).NotEmpty().WithMessage("Подписка обязательна.");
    }
}

public sealed class ConfirmSubscriptionPaymentCommandValidator
    : AbstractValidator<ConfirmSubscriptionPaymentCommand>
{
    public ConfirmSubscriptionPaymentCommandValidator()
    {
        RuleFor(command => command.SubscriptionId).NotEmpty().WithMessage("Подписка обязательна.");
    }
}

public sealed class RejectSubscriptionPaymentCommandValidator
    : AbstractValidator<RejectSubscriptionPaymentCommand>
{
    public RejectSubscriptionPaymentCommandValidator()
    {
        RuleFor(command => command.SubscriptionId).NotEmpty().WithMessage("Подписка обязательна.");
        RuleFor(command => command.Reason).MaximumLength(500)
            .WithMessage("Причина не должна превышать 500 символов.");
    }
}
