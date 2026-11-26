using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>Обновить набор системных настроек (валидация по типу ключа, запись в AuditLog).</summary>
public sealed record UpdateAdminSettingsCommand(IReadOnlyList<SystemSettingInputDto>? Settings)
    : ICommand<SystemSettingsDto>;

public sealed class UpdateAdminSettingsCommandHandler
    : ICommandHandler<UpdateAdminSettingsCommand, SystemSettingsDto>
{
    private readonly IAppDbContext _db;
    private readonly ISystemSettings _settings;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLogger _audit;

    public UpdateAdminSettingsCommandHandler(IAppDbContext db, ISystemSettings settings,
        ICurrentUser currentUser, IAuditLogger audit)
    {
        _db = db;
        _settings = settings;
        _currentUser = currentUser;
        _audit = audit;
    }

    public async Task<SystemSettingsDto> HandleAsync(UpdateAdminSettingsCommand command,
        CancellationToken cancellationToken)
    {
        if (command.Settings is null || command.Settings.Count == 0)
        {
            throw AppExceptions.Validation("Передайте хотя бы одну настройку (settings).");
        }

        var actorId = _currentUser.RequireUserId();
        var updatedKeys = new List<string>();

        foreach (var input in command.Settings)
        {
            var key = (input.Key ?? string.Empty).Trim();
            if (key.Length == 0) throw AppExceptions.Validation("Ключ настройки обязателен.");

            var descriptor = AdminSettingsValidation.Describe(key);
            var value = descriptor.Validate(input.Value ?? string.Empty);
            await _settings.SetAsync(key, value, descriptor.Type, actorId, cancellationToken);
            updatedKeys.Add(key);
        }

        await _audit.LogAsync("settings.update", "SystemSetting", null,
            JsonSerializer.Serialize(new { keys = updatedKeys }), cancellationToken);

        return await AdminSettingsReads.GetAsync(_db, null, cancellationToken);
    }
}

/// <summary>Разделяемое чтение системных настроек (используется запросом и командой после изменения).</summary>
internal static class AdminSettingsReads
{
    public static async Task<SystemSettingsDto> GetAsync(IAppDbContext db, string? search,
        CancellationToken cancellationToken)
    {
        var settings = db.SystemSettings.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            settings = settings.Where(setting => EF.Functions.ILike(setting.Key, pattern));
        }

        var all = await settings.OrderBy(setting => setting.Key).ToListAsync(cancellationToken);
        var visible = all
            .Where(setting => !Features.Notifications.NotificationPreferencesStore.IsUserScopedKey(setting.Key))
            .Select(setting => new SystemSettingDto(setting.Key, setting.Value, setting.ValueType,
                setting.Description, setting.UpdatedAt, setting.UpdatedByUserId))
            .ToList();

        return new SystemSettingsDto(visible);
    }
}
