using System.Security.Claims;
using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Infrastructure.Services;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

public sealed class CurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public CurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

    public Guid? UserId
    {
        get
        {
            var raw = Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? Principal?.FindFirstValue("sub");
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }

    public string? Email => Principal?.FindFirstValue(ClaimTypes.Email) ?? Principal?.FindFirstValue("email");

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true && UserId is not null;

    public IReadOnlyCollection<string> Roles =>
        Principal?.FindAll(ClaimTypes.Role).Select(c => c.Value).Distinct().ToArray()
        ?? Array.Empty<string>();

    public bool IsInRole(string role) => Principal?.IsInRole(role) == true;

    public Guid RequireUserId() => UserId ?? throw GroupGame.Application.Common.AppExceptions.Unauthorized();
}

public sealed class AuditLogger : IAuditLogger
{
    private readonly GroupGameDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IHttpContextAccessor _accessor;
    private readonly IClock _clock;

    public AuditLogger(GroupGameDbContext db, ICurrentUser currentUser, IHttpContextAccessor accessor, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _accessor = accessor;
        _clock = clock;
    }

    public async Task LogAsync(string action, string entityType, Guid? entityId, string? detailsJson = null,
        CancellationToken cancellationToken = default)
    {
        var roles = _currentUser.Roles;
        _db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = _currentUser.UserId,
            ActorRole = roles.Contains(SystemRoles.Administrator) ? SystemRoles.Administrator
                : roles.Contains(SystemRoles.Moderator) ? SystemRoles.Moderator
                : roles.Contains(SystemRoles.User) ? SystemRoles.User
                : "Anonymous",
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            DetailsJson = detailsJson,
            IpAddress = _accessor.HttpContext?.Connection.RemoteIpAddress?.ToString(),
            CreatedAt = _clock.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class SystemSettings : ISystemSettings
{
    private readonly GroupGameDbContext _db;
    private readonly IClock _clock;

    public SystemSettings(GroupGameDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<string?> GetStringAsync(string key, CancellationToken cancellationToken = default) =>
        await _db.SystemSettings.AsNoTracking()
            .Where(s => s.Key == key)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<int> GetIntAsync(string key, int fallback, CancellationToken cancellationToken = default)
    {
        var raw = await GetStringAsync(key, cancellationToken);
        return int.TryParse(raw, out var value) ? value : fallback;
    }

    public async Task<decimal> GetDecimalAsync(string key, decimal fallback, CancellationToken cancellationToken = default)
    {
        var raw = await GetStringAsync(key, cancellationToken);
        return decimal.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : fallback;
    }

    public async Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken cancellationToken = default)
    {
        var raw = await GetStringAsync(key, cancellationToken);
        return bool.TryParse(raw, out var value) ? value : fallback;
    }

    public async Task SetAsync(string key, string value, SystemSettingValueType type, Guid? updatedByUserId,
        CancellationToken cancellationToken = default)
    {
        var setting = await _db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (setting is null)
        {
            setting = new SystemSetting { Key = key, Value = value, ValueType = type };
            _db.SystemSettings.Add(setting);
        }
        else
        {
            setting.Value = value;
            setting.ValueType = type;
        }

        setting.UpdatedAt = _clock.UtcNow;
        setting.UpdatedByUserId = updatedByUserId;
        await _db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Stores uploaded images under wwwroot/uploads and returns a relative public URL.</summary>
public sealed class LocalFileStorage : IFileStorage
{
    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp", "image/gif"
    };

    private const long MaxFileSizeBytes = 5 * 1024 * 1024;
    private readonly string _webRoot;

    public LocalFileStorage(IHttpContextAccessor accessor)
    {
        _webRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
    }

    public async Task<string> SaveImageAsync(Stream content, string fileName, string contentType,
        CancellationToken cancellationToken = default)
    {
        if (!AllowedContentTypes.Contains(contentType))
        {
            throw GroupGame.Application.Common.AppExceptions.Validation(
                "Допустимы только изображения JPEG, PNG, WEBP или GIF.");
        }

        if (content.CanSeek && content.Length > MaxFileSizeBytes)
        {
            throw GroupGame.Application.Common.AppExceptions.Validation("Размер файла не должен превышать 5 МБ.");
        }

        // Расширение берём из проверенного Content-Type, а не из клиентского имени файла:
        // так `.html`/`.svg`, загруженные под видом изображения, всё равно сохраняются как картинка
        // и раздаются с nosniff (защита от stored-XSS/фишинга с домена API).
        var extension = contentType.ToLowerInvariant() switch
        {
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            _ => ".jpg"
        };

        var relativeDir = Path.Combine("uploads", DateTime.UtcNow.ToString("yyyy", System.Globalization.CultureInfo.InvariantCulture),
            DateTime.UtcNow.ToString("MM", System.Globalization.CultureInfo.InvariantCulture));
        var absoluteDir = Path.Combine(_webRoot, relativeDir);
        Directory.CreateDirectory(absoluteDir);

        var name = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        var absolutePath = Path.Combine(absoluteDir, name);
        await using (var target = File.Create(absolutePath))
        {
            await content.CopyToAsync(target, cancellationToken);
        }

        return "/" + Path.Combine(relativeDir, name).Replace('\\', '/');
    }
}
