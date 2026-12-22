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

/// <summary>Stores validated images under wwwroot/uploads/&lt;owner&gt; and returns a relative public URL.</summary>
public sealed class LocalFileStorage : IFileStorage
{
    private static readonly Dictionary<string, string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
        ["image/gif"] = ".gif"
    };

    private const long MaxFileSizeBytes = 5 * 1024 * 1024;
    private const long MaxBytesPerUser = 50 * 1024 * 1024;
    private readonly string _webRoot;

    public LocalFileStorage(IHttpContextAccessor accessor)
    {
        _webRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
    }

    public async Task<string> SaveImageAsync(Stream content, string fileName, string contentType,
        Guid ownerUserId, CancellationToken cancellationToken = default)
    {
        if (ownerUserId == Guid.Empty)
            throw GroupGame.Application.Common.AppExceptions.Validation("Не передан владелец загружаемого файла.");

        if (!AllowedContentTypes.TryGetValue(contentType, out var expectedExtension))
        {
            throw GroupGame.Application.Common.AppExceptions.Validation(
                "Допустимы только изображения JPEG, PNG, WEBP или GIF.");
        }

        // Never trust Content-Type, file name, CanSeek or Length from the client.
        var bytes = await ReadBoundedAsync(content, MaxFileSizeBytes, cancellationToken);
        if (!TryDetectImage(bytes.AsSpan(), out var detectedExtension))
        {
            throw GroupGame.Application.Common.AppExceptions.Validation(
                "Содержимое файла не является изображением JPEG, PNG, WEBP или GIF.");
        }

        if (!string.Equals(expectedExtension, detectedExtension, StringComparison.OrdinalIgnoreCase))
        {
            throw GroupGame.Application.Common.AppExceptions.Validation(
                "Content-Type не соответствует содержимому файла.");
        }

        var ownerDirRelative = Path.Combine("uploads", ownerUserId.ToString("N"));
        var ownerDirAbsolute = Path.Combine(_webRoot, ownerDirRelative);
        Directory.CreateDirectory(ownerDirAbsolute);

        var usedBytes = await CalculateDirectorySizeAsync(ownerDirAbsolute, cancellationToken);
        if (usedBytes + bytes.Length > MaxBytesPerUser)
        {
            throw GroupGame.Application.Common.AppExceptions.Validation(
                "Превышен лимит загруженных изображений для аккаунта (50 МБ). Удалите старые изображения.");
        }

        var relativeDir = Path.Combine(
            ownerDirRelative,
            DateTime.UtcNow.ToString("yyyy", System.Globalization.CultureInfo.InvariantCulture),
            DateTime.UtcNow.ToString("MM", System.Globalization.CultureInfo.InvariantCulture));
        var absoluteDir = Path.Combine(_webRoot, relativeDir);
        Directory.CreateDirectory(absoluteDir);

        var name = $"{Guid.NewGuid():N}{detectedExtension}";
        var absolutePath = Path.Combine(absoluteDir, name);

        await File.WriteAllBytesAsync(absolutePath, bytes, cancellationToken);
        return "/" + Path.Combine(relativeDir, name).Replace('\\', '/');
    }

    public Task DeleteAsync(string? publicUrl, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(publicUrl) || !publicUrl.StartsWith("/uploads/", StringComparison.Ordinal))
            return Task.CompletedTask;

        var uploadsRoot = Path.GetFullPath(Path.Combine(_webRoot, "uploads"));
        var relative = publicUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(_webRoot, relative));
        var rootWithSeparator = uploadsRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        // Path traversal guard: only delete files strictly inside wwwroot/uploads.
        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.Ordinal)) return Task.CompletedTask;

        try
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
        }
        catch (IOException)
        {
            // Cleanup failure must not fail the business operation.
        }

        return Task.CompletedTask;
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream source, long limit,
        CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                throw GroupGame.Application.Common.AppExceptions.Validation(
                    "Размер файла не должен превышать 5 МБ.");
            }
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
        return buffer.ToArray();
    }

    private static async Task<long> CalculateDirectorySizeAsync(string directory,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(directory)) return 0;
        long total = 0;
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { total += new FileInfo(file).Length; }
            catch (IOException) { /* file removed concurrently */ }
        }
        await Task.CompletedTask;
        return total;
    }

    private static bool TryDetectImage(ReadOnlySpan<byte> data, out string extension)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            extension = ".jpg";
            return true;
        }
        if (data.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            extension = ".png";
            return true;
        }
        if (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8))
        {
            extension = ".gif";
            return true;
        }
        if (data.Length >= 12
            && data[..4].SequenceEqual("RIFF"u8)
            && data[8..12].SequenceEqual("WEBP"u8))
        {
            extension = ".webp";
            return true;
        }
        extension = string.Empty;
        return false;
    }
}
