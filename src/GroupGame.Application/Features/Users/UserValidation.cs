using System.Text.RegularExpressions;
using FluentValidation;

namespace GroupGame.Application.Features.Users;

public sealed class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    private static readonly Regex LanguagePattern = new("^[a-z]{2}(-[A-Z]{2})?$", RegexOptions.Compiled);
    private static readonly Regex PhonePattern = new(@"^[+]?[0-9()\-\s]{5,32}$", RegexOptions.Compiled);
    private static readonly Regex UrlPattern = new(@"^(/|https?://)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public UpdateProfileCommandValidator()
    {
        When(command => command.FirstName is not null, () =>
            RuleFor(command => command.FirstName!).NotEmpty().WithMessage("Имя не может быть пустым.")
                .MaximumLength(100).WithMessage("Имя не должно превышать 100 символов."));

        When(command => command.LastName is not null, () =>
            RuleFor(command => command.LastName!).NotEmpty().WithMessage("Фамилия не может быть пустой.")
                .MaximumLength(100).WithMessage("Фамилия не должна превышать 100 символов."));

        When(command => command.PhotoUrl is not null, () =>
            RuleFor(command => command.PhotoUrl!).MaximumLength(512)
                .Must(value => value.Length == 0 || UrlPattern.IsMatch(value))
                .WithMessage("Фото задаётся URL вида https://… или относительным путём /uploads/…"));

        When(command => command.PhoneNumber is not null, () =>
            RuleFor(command => command.PhoneNumber!)
                .Must(value => value.Length == 0 || PhonePattern.IsMatch(value))
                .WithMessage("Некорректный формат телефона."));

        When(command => command.PreferredLanguage is not null, () =>
            RuleFor(command => command.PreferredLanguage!).Must(LanguagePattern.IsMatch)
                .WithMessage("Язык задаётся в формате ru или en-US."));
    }
}

public sealed class UpdateSportsCommandValidator : AbstractValidator<UpdateSportsCommand>
{
    public UpdateSportsCommandValidator()
    {
        RuleFor(command => command.Sports).NotNull().WithMessage("Список видов спорта обязателен.");
        RuleFor(command => command.Sports)
            .Must(sports => sports is null || sports.Count <= 20)
            .WithMessage("Нельзя указать больше 20 видов спорта.");
        RuleForEach(command => command.Sports).ChildRules(item =>
        {
            item.RuleFor(sport => sport.SportId).NotEmpty()
                .WithMessage("Идентификатор вида спорта обязателен.");
        });
        RuleFor(command => command.Sports)
            .Must(sports => sports is null
                            || sports.Select(item => item.SportId).Distinct().Count() == sports.Count)
            .WithMessage("Виды спорта не должны повторяться.");
    }
}
