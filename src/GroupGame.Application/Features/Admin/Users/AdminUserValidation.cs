using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Admin.Users;

public sealed class ChangeUserStatusCommandValidator : AbstractValidator<ChangeUserStatusCommand>
{
    public ChangeUserStatusCommandValidator()
    {
        RuleFor(command => command.Status)
            .Must(status => status is AccountStatus.Active or AccountStatus.Suspended or AccountStatus.Blocked)
            .WithMessage("Статус может быть Active, Suspended или Blocked.");

        RuleFor(command => command.Reason)
            .MaximumLength(500).WithMessage("Причина не должна превышать 500 символов.");

        RuleFor(command => command.Reason)
            .NotEmpty().WithMessage("Причина обязательна при блокировке или приостановке.")
            .When(command => command.Status is AccountStatus.Suspended or AccountStatus.Blocked);
    }
}

public sealed class ChangeUserRolesCommandValidator : AbstractValidator<ChangeUserRolesCommand>
{
    public ChangeUserRolesCommandValidator()
    {
        RuleFor(command => command.Roles).NotNull().WithMessage("Список ролей обязателен.");
        RuleFor(command => command.Roles).NotEmpty()
            .WithMessage("У пользователя должна остаться хотя бы одна роль.");
        RuleFor(command => command.Roles)
            .Must(roles => roles is not null
                           && roles.Distinct(StringComparer.Ordinal).Count() == roles.Count)
            .WithMessage("Роли не должны повторяться.");
        RuleForEach(command => command.Roles)
            .Must(role => SystemRoles.All.Contains(role))
            .WithMessage($"Допустимые роли: {string.Join(", ", SystemRoles.All)}.");
    }
}
