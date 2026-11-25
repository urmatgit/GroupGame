using System.Text.RegularExpressions;
using FluentValidation;

namespace GroupGame.Application.Features.Users;

public sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    private static readonly Regex LanguagePattern = new("^[a-z]{2}(-[A-Z]{2})?$", RegexOptions.Compiled);
    private static readonly Regex PhonePattern = new(@"^[+]?[0-9()\-\s]{5,32}$", RegexOptions.Compiled);
    private static readonly Regex UrlPattern = new(@"^(/|https?://)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public UpdateProfileRequestValidator()
    {
        When(x => x.FirstName is not null, () =>
            RuleFor(x => x.FirstName!).NotEmpty().WithMessage("Имя не может быть пустым.")
                .MaximumLength(100).WithMessage("Имя не должно превышать 100 символов."));

        When(x => x.LastName is not null, () =>
            RuleFor(x => x.LastName!).NotEmpty().WithMessage("Фамилия не может быть пустой.")
                .MaximumLength(100).WithMessage("Фамилия не должна превышать 100 символов."));

        When(x => x.PhotoUrl is not null, () =>
            RuleFor(x => x.PhotoUrl!).MaximumLength(512)
                .Must(v => v.Length == 0 || UrlPattern.IsMatch(v))
                .WithMessage("Фото задаётся URL вида https://… или относительным путём /uploads/…"));

        When(x => x.PhoneNumber is not null, () =>
            RuleFor(x => x.PhoneNumber!).Must(v => v.Length == 0 || PhonePattern.IsMatch(v))
                .WithMessage("Некорректный формат телефона."));

        When(x => x.PreferredLanguage is not null, () =>
            RuleFor(x => x.PreferredLanguage!).Must(LanguagePattern.IsMatch)
                .WithMessage("Язык задаётся в формате ru или en-US."));
    }
}

public sealed class UpdateSportsRequestValidator : AbstractValidator<UpdateSportsRequest>
{
    public UpdateSportsRequestValidator()
    {
        RuleFor(x => x.Sports).NotNull().WithMessage("Список видов спорта обязателен.");
        RuleFor(x => x.Sports)
            .Must(s => s is null || s.Count <= 20).WithMessage("Нельзя указать больше 20 видов спорта.");
        RuleForEach(x => x.Sports).ChildRules(item =>
        {
            item.RuleFor(i => i.SportId).NotEmpty()
                .WithMessage("Идентификатор вида спорта обязателен.");
        });
        RuleFor(x => x.Sports)
            .Must(s => s is null || s.Select(i => i.SportId).Distinct().Count() == s.Count)
            .WithMessage("Виды спорта не должны повторяться.");
    }
}
