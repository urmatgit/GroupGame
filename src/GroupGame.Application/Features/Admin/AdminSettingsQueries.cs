using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Notifications;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>Системные настройки платформы (ключ-значение) для админ-панели.</summary>
public sealed record GetAdminSettingsQuery(string? Search) : IQuery<SystemSettingsDto>;

public sealed class GetAdminSettingsQueryHandler : IQueryHandler<GetAdminSettingsQuery, SystemSettingsDto>
{
    private readonly IAppDbContext _db;

    public GetAdminSettingsQueryHandler(IAppDbContext db) => _db = db;

    public Task<SystemSettingsDto> HandleAsync(GetAdminSettingsQuery query,
        CancellationToken cancellationToken) =>
        AdminSettingsReads.GetAsync(_db, query.Search, cancellationToken);
}

/// <summary>
/// Валидация значений системных настроек по объявленному типу каждого известного ключа.
/// Неизвестные ключи отклоняются, чтобы админка не создавала «мёртвую» конфигурацию.
/// </summary>
public static class AdminSettingsValidation
{
    public static IReadOnlyList<string> KnownKeys { get; } = new[]
    {
        SystemSettingKeys.DefaultCancellationDeadlineHours,
        SystemSettingKeys.RatingWindowHours,
        SystemSettingKeys.DefaultMaxPlayers,
        SystemSettingKeys.NoShowLimitPerMonth,
        SystemSettingKeys.TemplateHorizonDays,
        SystemSettingKeys.ReminderHours,
        SystemSettingKeys.PushEnabled,
        SystemSettingKeys.SupportEmail,
        SystemSettingKeys.DefaultCurrency,
        SystemSettingKeys.DefaultTimeZone
    };

    /// <summary>Declared type + validator for every known system setting.</summary>
    public static (SystemSettingValueType Type, Func<string, string> Validate) Describe(string key) => key switch
    {
        SystemSettingKeys.DefaultCancellationDeadlineHours =>
            (SystemSettingValueType.Integer, value => ValidateInteger(value, 1, 168, key)),
        SystemSettingKeys.RatingWindowHours =>
            (SystemSettingValueType.Integer, value => ValidateInteger(value, 0, 720, key)),
        SystemSettingKeys.DefaultMaxPlayers =>
            (SystemSettingValueType.Integer, value => ValidateInteger(value, 2, 100, key)),
        SystemSettingKeys.NoShowLimitPerMonth =>
            (SystemSettingValueType.Integer, value => ValidateInteger(value, 0, 100, key)),
        SystemSettingKeys.TemplateHorizonDays =>
            (SystemSettingValueType.Integer, value => ValidateInteger(value, 1, 365, key)),
        SystemSettingKeys.ReminderHours =>
            (SystemSettingValueType.String, ValidateReminderHours),
        SystemSettingKeys.PushEnabled =>
            (SystemSettingValueType.Boolean, ValidateBoolean),
        SystemSettingKeys.SupportEmail =>
            (SystemSettingValueType.String, ValidateEmail),
        SystemSettingKeys.DefaultCurrency =>
            (SystemSettingValueType.String, ValidateCurrency),
        SystemSettingKeys.DefaultTimeZone =>
            (SystemSettingValueType.String, ValidateTimeZone),
        _ => throw AppExceptions.Validation(
            $"Неизвестный ключ настройки: «{key}». Допустимые ключи: {string.Join(", ", KnownKeys)}.")
    };

    private static string ValidateInteger(string value, int min, int max, string key)
    {
        if (!int.TryParse(value.Trim(), out var parsed) || parsed < min || parsed > max)
        {
            throw AppExceptions.Validation($"Настройка {key}: ожидается целое число от {min} до {max}.");
        }

        return parsed.ToString();
    }

    private static string ValidateBoolean(string value)
    {
        if (!bool.TryParse(value.Trim(), out var parsed))
        {
            throw AppExceptions.Validation("Ожидается булево значение true/false.");
        }

        return parsed ? "true" : "false";
    }

    private static string ValidateEmail(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length is < 5 or > 256 || !trimmed.Contains('@') || trimmed.StartsWith('@')
            || trimmed.EndsWith('@'))
        {
            throw AppExceptions.Validation("Ожидается корректный e-mail адрес.");
        }

        return trimmed;
    }

    private static string ValidateCurrency(string value)
    {
        var normalized = value.Trim().ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(char.IsLetter))
        {
            throw AppExceptions.Validation("Ожидается ISO 4217 код валюты из 3 букв (например, RUB).");
        }

        return normalized;
    }

    private static string ValidateTimeZone(string value)
    {
        var trimmed = value.Trim();
        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(trimmed);
        }
        catch (Exception)
        {
            throw AppExceptions.Validation($"Неизвестный часовой пояс IANA: «{trimmed}».");
        }

        return trimmed;
    }

    private static string ValidateReminderHours(string value)
    {
        var parts = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            throw AppExceptions.Validation("Ожидается список часов напоминаний, например «24,12,3».");
        }

        var hours = new List<int>(parts.Length);
        foreach (var part in parts)
        {
            if (!int.TryParse(part, out var parsed) || parsed < 1 || parsed > 72)
            {
                throw AppExceptions.Validation("Часы напоминаний: целые числа от 1 до 72, через запятую.");
            }

            hours.Add(parsed);
        }

        return string.Join(',', hours.Distinct().OrderByDescending(hoursValue => hoursValue));
    }
}
