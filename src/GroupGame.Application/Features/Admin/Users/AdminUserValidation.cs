using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Admin.Users;

public sealed class ChangeUserStatusRequestValidator : AbstractValidator<ChangeUserStatusRequest>
{
    public ChangeUserStatusRequestValidator()
    {
        RuleFor(x => x.Status)
            .Must(s => s is AccountStatus.Active or AccountStatus.Suspended or AccountStatus.Blocked)
            .WithMessage("Статус может быть Active, Suspended или Blocked.");

        RuleFor(x => x.Reason)
            .MaximumLength(500).WithMessage("Причина не должна превышать 500 символов.");

        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Причина обязательна при блокировке или приостановке.")
            .When(x => x.Status is AccountStatus.Suspended or AccountStatus.Blocked);
    }
}

public sealed class ChangeUserRolesRequestValidator : AbstractValidator<ChangeUserRolesRequest>
{
    public ChangeUserRolesRequestValidator()
    {
        RuleFor(x => x.Roles).NotNull().WithMessage("Список ролей обязателен.");
        RuleFor(x => x.Roles).NotEmpty().WithMessage("У пользователя должна остаться хотя бы одна роль.");
        RuleFor(x => x.Roles)
            .Must(roles => roles is not null && roles.Distinct(StringComparer.Ordinal).Count() == roles.Count)
            .WithMessage("Роли не должны повторяться.");
        RuleForEach(x => x.Roles)
            .Must(role => SystemRoles.All.Contains(role))
            .WithMessage($"Допустимые роли: {string.Join(", ", SystemRoles.All)}.");
    }
}
