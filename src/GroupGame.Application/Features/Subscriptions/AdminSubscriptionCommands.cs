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

namespace GroupGame.Application.Features.Subscriptions;

/// <summary>
/// Администратор вручную активирует подписку пользователю (без оплаты, провайдер Manual).
/// Повторная активация заменяет текущую активную подписку; срок можно задать в месяцах.
/// </summary>
public sealed record ActivateUserSubscriptionCommand(Guid UserId, string PlanCode,
    int? DurationMonths = null, string? Reason = null) : ICommand<AdminSubscriptionDto>;

/// <summary>Администратор приостанавливает подписку: права перестают действовать, период сохраняется.</summary>
public sealed record PauseUserSubscriptionCommand(Guid SubscriptionId, string? Reason = null)
    : ICommand<AdminSubscriptionDto>;

/// <summary>Администратор снимает приостановку; если период истёк, он продлевается на новый.</summary>
public sealed record ResumeUserSubscriptionCommand(Guid SubscriptionId) : ICommand<AdminSubscriptionDto>;

/// <summary>Администратор удаляет подписку пользователя вместе со счётчиками использования.</summary>
public sealed record DeleteUserSubscriptionCommand(Guid SubscriptionId) : ICommand;

/// <summary>Все подписки пользователя (карточка пользователя в админ-панели).</summary>
public sealed record GetUserSubscriptionsQuery(Guid UserId) : IQuery<IReadOnlyList<AdminSubscriptionDto>>;

public sealed class ActivateUserSubscriptionCommandHandler
    : ICommandHandler<ActivateUserSubscriptionCommand, AdminSubscriptionDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly IValidator<ActivateUserSubscriptionCommand> _validator;

    public ActivateUserSubscriptionCommandHandler(IAppDbContext db, IClock clock, IAuditLogger audit,
        IValidator<ActivateUserSubscriptionCommand> validator)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
        _validator = validator;
    }

    public async Task<AdminSubscriptionDto> HandleAsync(ActivateUserSubscriptionCommand command,
        CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var userExists = await _db.Users.AnyAsync(user => user.Id == command.UserId, cancellationToken);
        if (!userExists) throw AppExceptions.NotFound("Пользователь не найден.");

        var plan = await _db.SubscriptionPlans
            .FirstOrDefaultAsync(entity => entity.Code == command.PlanCode && entity.IsActive,
                cancellationToken)
            ?? throw AppExceptions.NotFound("Тариф не найден или недоступен.");

        var now = _clock.UtcNow;
        var subscription = await SubscriptionSupport.ActivatePlanCoreAsync(_db, command.UserId, plan,
            PaymentProvider.Manual, null, now, cancellationToken);

        if (command.DurationMonths is { } months && months > 0)
        {
            subscription.CurrentPeriodStart = now;
            subscription.CurrentPeriodEnd = now.AddMonths(months);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("subscription.admin_activate", "Subscription", subscription.Id,
            JsonSerializer.Serialize(new
            {
                command.UserId,
                command.PlanCode,
                command.DurationMonths,
                command.Reason
            }), cancellationToken);

        return await AdminSubscriptionReads.LoadAsync(_db, subscription.Id, cancellationToken);
    }
}

public sealed class PauseUserSubscriptionCommandHandler
    : ICommandHandler<PauseUserSubscriptionCommand, AdminSubscriptionDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly IValidator<PauseUserSubscriptionCommand> _validator;

    public PauseUserSubscriptionCommandHandler(IAppDbContext db, IClock clock, IAuditLogger audit,
        IValidator<PauseUserSubscriptionCommand> validator)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
        _validator = validator;
    }

    public async Task<AdminSubscriptionDto> HandleAsync(PauseUserSubscriptionCommand command,
        CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var subscription = await _db.Subscriptions
            .FirstOrDefaultAsync(entity => entity.Id == command.SubscriptionId, cancellationToken)
            ?? throw AppExceptions.NotFound("Подписка не найдена.");

        if (subscription.Status is SubscriptionStatus.Cancelled or SubscriptionStatus.Expired)
        {
            throw AppExceptions.Conflict("Нельзя приостановить отменённую или истёкшую подписку.");
        }

        if (subscription.Status != SubscriptionStatus.Suspended)
        {
            var now = _clock.UtcNow;
            subscription.Status = SubscriptionStatus.Suspended;
            subscription.UpdatedAt = now;
            await _db.SaveChangesAsync(cancellationToken);
            await _audit.LogAsync("subscription.admin_pause", "Subscription", subscription.Id,
                JsonSerializer.Serialize(new { command.Reason }), cancellationToken);
        }

        return await AdminSubscriptionReads.LoadAsync(_db, subscription.Id, cancellationToken);
    }
}

public sealed class ResumeUserSubscriptionCommandHandler
    : ICommandHandler<ResumeUserSubscriptionCommand, AdminSubscriptionDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;

    public ResumeUserSubscriptionCommandHandler(IAppDbContext db, IClock clock, IAuditLogger audit)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
    }

    public async Task<AdminSubscriptionDto> HandleAsync(ResumeUserSubscriptionCommand command,
        CancellationToken cancellationToken)
    {
        var subscription = await _db.Subscriptions
            .FirstOrDefaultAsync(entity => entity.Id == command.SubscriptionId, cancellationToken)
            ?? throw AppExceptions.NotFound("Подписка не найдена.");

        if (subscription.Status != SubscriptionStatus.Suspended)
        {
            throw AppExceptions.Conflict("Подписка не приостановлена.");
        }

        var now = _clock.UtcNow;
        if (subscription.CurrentPeriodEnd <= now)
        {
            // Пока подписка была на паузе, оплаченный период истёк — начинаем новый.
            var plan = await _db.SubscriptionPlans.AsNoTracking()
                .FirstOrDefaultAsync(entity => entity.Id == subscription.PlanId, cancellationToken)
                ?? throw AppExceptions.NotFound("Тариф подписки не найден.");
            subscription.CurrentPeriodStart = now;
            subscription.CurrentPeriodEnd = plan.BillingPeriod == BillingPeriod.Year
                ? now.AddYears(1)
                : now.AddMonths(1);
        }

        subscription.Status = SubscriptionStatus.Active;
        subscription.UpdatedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("subscription.admin_resume", "Subscription", subscription.Id,
            null, cancellationToken);

        return await AdminSubscriptionReads.LoadAsync(_db, subscription.Id, cancellationToken);
    }
}

public sealed class DeleteUserSubscriptionCommandHandler
    : ICommandHandler<DeleteUserSubscriptionCommand>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;

    public DeleteUserSubscriptionCommandHandler(IAppDbContext db, IAuditLogger audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task HandleAsync(DeleteUserSubscriptionCommand command, CancellationToken cancellationToken)
    {
        var subscription = await _db.Subscriptions
            .FirstOrDefaultAsync(entity => entity.Id == command.SubscriptionId, cancellationToken)
            ?? throw AppExceptions.NotFound("Подписка не найдена.");

        var usages = await _db.SubscriptionUsages
            .Where(usage => usage.SubscriptionId == subscription.Id)
            .ToListAsync(cancellationToken);
        if (usages.Count > 0) _db.SubscriptionUsages.RemoveRange(usages);

        _db.Subscriptions.Remove(subscription);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("subscription.admin_delete", "Subscription", subscription.Id,
            JsonSerializer.Serialize(new { subscription.UserId, subscription.PlanId, subscription.Status }),
            cancellationToken);
    }
}

public sealed class GetUserSubscriptionsQueryHandler
    : IQueryHandler<GetUserSubscriptionsQuery, IReadOnlyList<AdminSubscriptionDto>>
{
    private readonly IAppDbContext _db;

    public GetUserSubscriptionsQueryHandler(IAppDbContext db) => _db = db;

    public async Task<IReadOnlyList<AdminSubscriptionDto>> HandleAsync(GetUserSubscriptionsQuery query,
        CancellationToken cancellationToken) =>
        await _db.Subscriptions.AsNoTracking()
            .Where(subscription => subscription.UserId == query.UserId)
            .OrderByDescending(subscription => subscription.CreatedAt)
            .Take(100)
            .Select(subscription => new AdminSubscriptionDto(subscription.Id, subscription.UserId,
                subscription.User.FirstName + " " + subscription.User.LastName, subscription.User.Email,
                subscription.PlanId, subscription.Plan.Name, subscription.Status, subscription.StartedAt,
                subscription.CurrentPeriodStart, subscription.CurrentPeriodEnd, subscription.CancelledAt,
                subscription.AutoRenew, subscription.Provider, subscription.ExternalId, subscription.CreatedAt, subscription.PaidAt, subscription.ConfirmedAt, subscription.ConfirmedByUserId))
            .ToListAsync(cancellationToken);
}

/// <summary>Общее чтение DTO подписки для админ-команд после изменения.</summary>
internal static class AdminSubscriptionReads
{
    public static async Task<AdminSubscriptionDto> LoadAsync(IAppDbContext db, Guid subscriptionId,
        CancellationToken cancellationToken) =>
        await db.Subscriptions.AsNoTracking()
            .Where(subscription => subscription.Id == subscriptionId)
            .Select(subscription => new AdminSubscriptionDto(subscription.Id, subscription.UserId,
                subscription.User.FirstName + " " + subscription.User.LastName, subscription.User.Email,
                subscription.PlanId, subscription.Plan.Name, subscription.Status, subscription.StartedAt,
                subscription.CurrentPeriodStart, subscription.CurrentPeriodEnd, subscription.CancelledAt,
                subscription.AutoRenew, subscription.Provider, subscription.ExternalId, subscription.CreatedAt, subscription.PaidAt, subscription.ConfirmedAt, subscription.ConfirmedByUserId))
            .FirstOrDefaultAsync(cancellationToken)
        ?? throw AppExceptions.NotFound("Подписка не найдена.");
}

public sealed class ActivateUserSubscriptionCommandValidator
    : AbstractValidator<ActivateUserSubscriptionCommand>
{
    public ActivateUserSubscriptionCommandValidator()
    {
        RuleFor(command => command.UserId).NotEmpty().WithMessage("Пользователь обязателен.");
        RuleFor(command => command.PlanCode).NotEmpty().WithMessage("Код тарифа обязателен.")
            .MaximumLength(64).WithMessage("Код тарифа не должен превышать 64 символа.")
            .Matches("^[a-z0-9][a-z0-9_-]*$").WithMessage("Код тарифа содержит недопустимые символы.");
        RuleFor(command => command.DurationMonths)
            .InclusiveBetween(1, 120).When(command => command.DurationMonths.HasValue)
            .WithMessage("Срок подписки: от 1 до 120 месяцев.");
        RuleFor(command => command.Reason).MaximumLength(500)
            .WithMessage("Причина не должна превышать 500 символов.");
    }
}

public sealed class PauseUserSubscriptionCommandValidator : AbstractValidator<PauseUserSubscriptionCommand>
{
    public PauseUserSubscriptionCommandValidator()
    {
        RuleFor(command => command.SubscriptionId).NotEmpty().WithMessage("Подписка обязательна.");
        RuleFor(command => command.Reason).MaximumLength(500)
            .WithMessage("Причина не должна превышать 500 символов.");
    }
}
