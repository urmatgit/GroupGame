using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>
/// Platform settings editor (ТЗ §18: «системные настройки»). Values are validated by the declared type of
/// every known <see cref="SystemSettingKeys"/> entry; unknown keys are rejected so the admin panel cannot
/// silently create configuration nobody reads. User-scoped notification preference rows are filtered out.
/// </summary>
public sealed class AdminSettingsService
{
    private readonly IAppDbContext _db;
    private readonly ISystemSettings _settings;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLogger _audit;

    public AdminSettingsService(IAppDbContext db, ISystemSettings settings, IClock clock,
        ICurrentUser currentUser, IAuditLogger audit)
    {
        _db = db;
        _settings = settings;
        _clock = clock;
        _currentUser = currentUser;
        _audit = audit;
    }

    public async Task<SystemSettingsDto> GetAsync(string? search, CancellationToken cancellationToken = default)
    {
        var query = _db.SystemSettings.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var lowered = search.Trim().ToLowerInvariant();
            query = query.Where(s => EF.Functions.ILike(s.Key, $"%{lowered}%"));
        }

        var all = await query.OrderBy(s => s.Key).ToListAsync(cancellationToken);
        var settings = all
            .Where(s => !Features.Notifications.NotificationPreferencesStore.IsUserScopedKey(s.Key))
            .Select(s => new SystemSettingDto(s.Key, s.Value, s.ValueType, s.Description, s.UpdatedAt,
                s.UpdatedByUserId))
            .ToList();

        return new SystemSettingsDto(settings);
    }

    public async Task<SystemSettingsDto> UpdateAsync(UpdateSystemSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Settings is null || request.Settings.Count == 0)
        {
            throw AppExceptions.Validation("Передайте хотя бы одну настройку (settings).");
        }

        var actorId = _currentUser.RequireUserId();
        var updatedKeys = new List<string>();

        foreach (var input in request.Settings)
        {
            var key = (input.Key ?? string.Empty).Trim();
            if (key.Length == 0) throw AppExceptions.Validation("Ключ настройки обязателен.");

            var descriptor = Describe(key);
            var value = descriptor.Validate(input.Value ?? string.Empty);
            await _settings.SetAsync(key, value, descriptor.Type, actorId, cancellationToken);
            updatedKeys.Add(key);
        }

        await _audit.LogAsync("settings.update", "SystemSetting", null,
            System.Text.Json.JsonSerializer.Serialize(new { keys = updatedKeys }),
            cancellationToken);

        return await GetAsync(null, cancellationToken);
    }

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
            throw AppExceptions.Validation("Ожидается список часов напоминаний, например «24,3».");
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

        return string.Join(',', hours.Distinct().OrderByDescending(h => h));
    }
}
