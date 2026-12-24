using System.Text.RegularExpressions;
using FluentValidation;
using GroupGame.Application.Common;
using Microsoft.AspNetCore.Http;

namespace GroupGame.Application.Features.Identity;

/// <summary>
/// Каноническая нормализация email для уникального индекса: в БД хранится нормализованная форма,
/// исходное значение остаётся в <c>Users.Email</c> для отображения.
/// </summary>
public static class EmailNormalizer
{
    public static string Normalize(string email) => (email ?? string.Empty).Trim().ToUpperInvariant();

    public static string TrimForStorage(string email) => (email ?? string.Empty).Trim();

    public static bool LooksLikePlaceholder(string? email) =>
        string.IsNullOrWhiteSpace(email) || email.EndsWith("@deleted.local", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Серверная политика пароля (ТЗ §5/§22): длина 8..128 и хотя бы одна буква + одна цифра.
/// Чистый хелпер, общий для регистрации и сброса пароля, покрыт unit-тестами.
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    public static IReadOnlyList<string> Validate(string? password)
    {
        var errors = new List<string>();
        var value = password ?? string.Empty;

        if (value.Length < MinLength)
        {
            errors.Add($"Пароль должен содержать не менее {MinLength} символов.");
        }

        if (value.Length > MaxLength)
        {
            errors.Add($"Пароль не должен превышать {MaxLength} символов.");
        }

        if (!value.Any(char.IsLetter))
        {
            errors.Add("Пароль должен содержать хотя бы одну букву.");
        }

        if (!value.Any(char.IsDigit))
        {
            errors.Add("Пароль должен содержать хотя бы одну цифру.");
        }

        return errors;
    }

    public static bool IsValid(string? password) => Validate(password).Count == 0;
}

/// <summary>
/// Запускает FluentValidation-валидаторы и бросает канонический <see cref="AppException"/>
/// (400 + errors по полям, RFC 7807). Поведение и сообщения не меняются при CQRS-рефакторинге.
/// </summary>
public static class ValidationSupport
{
    public static async Task EnsureValidAsync<T>(this IValidator<T> validator, T instance,
        CancellationToken cancellationToken = default)
    {
        var result = await validator.ValidateAsync(instance, cancellationToken);
        if (result.IsValid) return;

        var errors = result.Errors
            .GroupBy(error => string.IsNullOrEmpty(error.PropertyName) ? "request" : error.PropertyName)
            .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());

        throw new AppException(ErrorCodes.Validation, "Проверьте корректность отправленных данных.",
            StatusCodes.Status400BadRequest, errors);
    }
}

internal static class PasswordRules
{
    public static IRuleBuilderOptionsConditions<T, string> ValidPassword<T>(
        this IRuleBuilder<T, string> ruleBuilder) =>
        ruleBuilder.Custom((password, context) =>
        {
            foreach (var error in PasswordPolicy.Validate(password))
            {
                context.AddFailure("Password", error);
            }
        });
}

internal static class EmailRules
{
    public const int MaxLength = 254;

    public static IRuleBuilderOptions<T, string> ValidEmail<T>(this IRuleBuilder<T, string> ruleBuilder) =>
        ruleBuilder.NotEmpty().WithMessage("Email обязателен.")
            .MaximumLength(MaxLength).WithMessage($"Email не должен превышать {MaxLength} символов.")
            .EmailAddress().WithMessage("Некорректный формат email.");
}

public sealed class RegisterCommandValidator : AbstractValidator<RegisterCommand>
{
    private static readonly Regex LanguagePattern = new("^[a-z]{2}(-[A-Z]{2})?$", RegexOptions.Compiled);

    public RegisterCommandValidator()
    {
        RuleFor(command => command.Email).ValidEmail();
        RuleFor(command => command.Password).ValidPassword();
        RuleFor(command => command.FirstName).NotEmpty().WithMessage("Имя обязательно.")
            .MaximumLength(100).WithMessage("Имя не должно превышать 100 символов.");
        RuleFor(command => command.LastName).NotEmpty().WithMessage("Фамилия обязательна.")
            .MaximumLength(100).WithMessage("Фамилия не должна превышать 100 символов.");
        RuleFor(command => command.PreferredLanguage)
            .Must(value => string.IsNullOrEmpty(value) || LanguagePattern.IsMatch(value))
            .WithMessage("Язык задаётся в формате ru или en-US.");
        RuleFor(command => command.AcceptTerms)
            .Equal(true)
            .WithMessage("Необходимо принять Пользовательское соглашение.");
    }
}

public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(command => command.Email).NotEmpty().WithMessage("Email обязателен.")
            .MaximumLength(EmailRules.MaxLength);
        RuleFor(command => command.Password).NotEmpty().WithMessage("Пароль обязателен.");
    }
}

public sealed class RefreshTokenCommandValidator : AbstractValidator<RefreshTokenCommand>
{
    public RefreshTokenCommandValidator() =>
        RuleFor(command => command.RefreshToken).NotEmpty().WithMessage("Refresh token обязателен.");
}

public sealed class LogoutCommandValidator : AbstractValidator<LogoutCommand>
{
    public LogoutCommandValidator() =>
        RuleFor(command => command.RefreshToken).NotEmpty().WithMessage("Refresh token обязателен.");
}

public sealed class ForgotPasswordCommandValidator : AbstractValidator<ForgotPasswordCommand>
{
    public ForgotPasswordCommandValidator() => RuleFor(command => command.Email).ValidEmail();
}

public sealed class ResendConfirmationCommandValidator : AbstractValidator<ResendConfirmationCommand>
{
    public ResendConfirmationCommandValidator() => RuleFor(command => command.Email).ValidEmail();
}

public sealed class ResetPasswordCommandValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordCommandValidator()
    {
        RuleFor(command => command.Email).ValidEmail();
        RuleFor(command => command.Token).NotEmpty().WithMessage("Токен обязателен.");
        RuleFor(command => command.NewPassword).ValidPassword();
    }
}

public sealed class ConfirmEmailCommandValidator : AbstractValidator<ConfirmEmailCommand>
{
    public ConfirmEmailCommandValidator()
    {
        RuleFor(command => command.UserId).NotEmpty().WithMessage("Идентификатор пользователя обязателен.");
        RuleFor(command => command.Token).NotEmpty().WithMessage("Токен обязателен.");
    }
}
