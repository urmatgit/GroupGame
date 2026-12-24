using FluentValidation;

namespace GroupGame.Application.Features.Subscriptions;

public sealed class CheckoutCommandValidator : AbstractValidator<CheckoutCommand>
{
    public CheckoutCommandValidator()
    {
        RuleFor(command => command.PlanCode)
            .NotEmpty().WithMessage("Код тарифа обязателен.")
            .MaximumLength(64).WithMessage("Код тарифа не должен превышать 64 символа.")
            .Matches("^[a-z0-9][a-z0-9_-]*$").WithMessage("Код тарифа содержит недопустимые символы.");
        RuleFor(command => command.AcceptOrganizerAgreement)
            .Equal(true)
            .WithMessage("Необходимо принять Соглашение организатора.");
    }
}

public sealed class CancelSubscriptionCommandValidator : AbstractValidator<CancelSubscriptionCommand>
{
    public CancelSubscriptionCommandValidator() =>
        RuleFor(command => command.Reason).MaximumLength(500)
            .WithMessage("Причина не должна превышать 500 символов.");
}
