using System.Text.RegularExpressions;
using FluentValidation;
using GroupGame.Application.Common;
using Microsoft.AspNetCore.Http;

namespace GroupGame.Application.Features.Identity;

/// <summary>
/// Canonical e-mail normalisation used for the unique index. The original value stays in
/// <c>Users.Email</c> for display purposes; lookups always go through the normalised form.
/// </summary>
public static class EmailNormalizer
{
    public static string Normalize(string email) => (email ?? string.Empty).Trim().ToUpperInvariant();

    public static string TrimForStorage(string email) => (email ?? string.Empty).Trim();

    public static bool LooksLikePlaceholder(string? email) =>
        string.IsNullOrWhiteSpace(email) || email.EndsWith("@deleted.local", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Server-side password policy (ТЗ §5/§22): length 8..128 and at least one letter plus one digit.
/// Kept as a pure helper so it is shared by the register and reset-password flows and unit-tested directly.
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
/// Runs FluentValidation validators and rethrows failures as the canonical
/// <see cref="AppException"/> with a 400 status and per-field errors (RFC 7807 <c>errors</c>).
/// </summary>
public static class ValidationSupport
{
    public static async Task EnsureValidAsync<T>(this IValidator<T> validator, T instance,
        CancellationToken cancellationToken = default)
    {
        var result = await validator.ValidateAsync(instance, cancellationToken);
        if (result.IsValid) return;

        var errors = result.Errors
            .GroupBy(e => string.IsNullOrEmpty(e.PropertyName) ? "request" : e.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

        throw new AppException(ErrorCodes.Validation, "Проверьте корректность отправленных данных.",
            StatusCodes.Status400BadRequest, errors);
    }
}

internal static class PasswordRules
{
    public static IRuleBuilderOptionsConditions<T, string> ValidPassword<T>(this IRuleBuilder<T, string> ruleBuilder) =>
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

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    private static readonly Regex LanguagePattern = new("^[a-z]{2}(-[A-Z]{2})?$", RegexOptions.Compiled);

    public RegisterRequestValidator()
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Password).ValidPassword();
        RuleFor(x => x.FirstName).NotEmpty().WithMessage("Имя обязательно.")
            .MaximumLength(100).WithMessage("Имя не должно превышать 100 символов.");
        RuleFor(x => x.LastName).NotEmpty().WithMessage("Фамилия обязательна.")
            .MaximumLength(100).WithMessage("Фамилия не должна превышать 100 символов.");
        RuleFor(x => x.PreferredLanguage)
            .Must(v => string.IsNullOrEmpty(v) || LanguagePattern.IsMatch(v))
            .WithMessage("Язык задаётся в формате ru или en-US.");
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().WithMessage("Email обязателен.").MaximumLength(EmailRules.MaxLength);
        RuleFor(x => x.Password).NotEmpty().WithMessage("Пароль обязателен.");
    }
}

public sealed class RefreshRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshRequestValidator() =>
        RuleFor(x => x.RefreshToken).NotEmpty().WithMessage("Refresh token обязателен.");
}

public sealed class LogoutRequestValidator : AbstractValidator<LogoutRequest>
{
    public LogoutRequestValidator() =>
        RuleFor(x => x.RefreshToken).NotEmpty().WithMessage("Refresh token обязателен.");
}

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator() => RuleFor(x => x.Email).ValidEmail();
}

public sealed class ResendConfirmationRequestValidator : AbstractValidator<ResendConfirmationRequest>
{
    public ResendConfirmationRequestValidator() => RuleFor(x => x.Email).ValidEmail();
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Token).NotEmpty().WithMessage("Токен обязателен.");
        RuleFor(x => x.NewPassword).ValidPassword();
    }
}

public sealed class ConfirmEmailRequestValidator : AbstractValidator<ConfirmEmailRequest>
{
    public ConfirmEmailRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().WithMessage("Идентификатор пользователя обязателен.");
        RuleFor(x => x.Token).NotEmpty().WithMessage("Токен обязателен.");
    }
}
