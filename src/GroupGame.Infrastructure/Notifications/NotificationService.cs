using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Notifications;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroupGame.Infrastructure.Notifications;

/// <summary>
/// Creates the mandatory in-app notification row and decides whether an asynchronous push is queued.
/// The row itself is the push outbox (<c>PushNextAttemptAt</c>): the dispatcher job picks it up, retries
/// with exponential backoff and finally parks it with <c>PushError</c> (ТЗ §16, BUSINESS_RULES R40–R42).
/// Other features only depend on <see cref="INotificationService"/> and never touch push state.
/// </summary>
public sealed class NotificationService : INotificationService
{
    private static readonly JsonSerializerOptions DataJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ISystemSettings _settings;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(IAppDbContext db, IClock clock, ISystemSettings settings,
        ILogger<NotificationService> logger)
    {
        _db = db;
        _clock = clock;
        _settings = settings;
        _logger = logger;
    }

    public Task NotifyAsync(Guid userId, NotificationType type, string title, string message,
        object? data = null, CancellationToken cancellationToken = default) =>
        NotifyCoreAsync(new[] { userId }, type, title, message, data, cancellationToken);

    public async Task NotifyManyAsync(IEnumerable<Guid> userIds, NotificationType type, string title,
        string message, object? data = null, CancellationToken cancellationToken = default)
    {
        var recipients = userIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        await NotifyCoreAsync(recipients, type, title, message, data, cancellationToken);
    }

    private async Task NotifyCoreAsync(IReadOnlyCollection<Guid> userIds, NotificationType type, string title,
        string message, object? data, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0) return;

        title = string.IsNullOrWhiteSpace(title) ? "Уведомление" : title.Trim();
        message ??= string.Empty;

        var now = _clock.UtcNow;
        var platformPushEnabled = await _settings.GetBoolAsync(SystemSettingKeys.PushEnabled, true,
            cancellationToken);
        var preferences = await NotificationPreferencesStore.LoadManyAsync(_db, userIds, cancellationToken);
        var dataJson = SerializeData(data);

        // Язык получателей и параметры шаблона (название игры из data.gameId) для локализации.
        var languages = await _db.Users.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .Select(user => new { user.Id, user.PreferredLanguage })
            .ToDictionaryAsync(item => item.Id, item => item.PreferredLanguage, cancellationToken);
        var parameters = await BuildTemplateParametersAsync(dataJson, cancellationToken);

        var queuedForPush = 0;
        foreach (var userId in userIds)
        {
            var userPreferences = preferences.TryGetValue(userId, out var stored)
                ? stored
                : UserNotificationPreferences.Default;

            var language = languages.TryGetValue(userId, out var preferred) ? preferred : UserLanguages.Default;
            var notificationTitle = title;
            var notificationMessage = message;
            if (NotificationLocalization.TryLocalize(type, language, parameters, out var localizedTitle,
                    out var localizedMessage))
            {
                notificationTitle = localizedTitle;
                notificationMessage = localizedMessage;
            }

            // In-app is mandatory (ТЗ §16). The inbox hides a type only if the user explicitly opted out
            // of the in-app channel; push/e-mail are independent channels of the same row.
            var notification = new Notification
            {
                UserId = userId,
                Type = type,
                Title = notificationTitle,
                Message = notificationMessage,
                DataJson = dataJson,
                CreatedAt = now
            };

            if (NotificationPreferenceRules.ShouldQueuePush(platformPushEnabled, userPreferences, type))
            {
                notification.PushNextAttemptAt = now;
                queuedForPush++;
            }

            _db.Notifications.Add(notification);
        }

        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogDebug("Создано уведомлений {Count} типа {Type}; в очередь push: {Push}", userIds.Count, type,
            queuedForPush);
    }

    /// <summary>
    /// Параметры для локализованных шаблонов: все простые поля data + название игры,
    /// подгруженное по gameId (чтобы не менять каждый вызов уведомления).
    /// </summary>
    private async Task<Dictionary<string, string?>> BuildTemplateParametersAsync(string? dataJson,
        CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(dataJson)) return parameters;

        string? gameId = null;
        try
        {
            using var document = JsonDocument.Parse(dataJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return parameters;
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array) continue;
                parameters[property.Name] = property.Value.ValueKind == JsonValueKind.Null
                    ? null
                    : property.Value.ToString();
            }

            gameId = parameters.TryGetValue("gameId", out var value) && !string.IsNullOrWhiteSpace(value)
                ? value
                : null;
        }
        catch (JsonException)
        {
            return parameters;
        }

        if (gameId is not null && Guid.TryParse(gameId, out var parsedGameId))
        {
            var gameName = await _db.Games.AsNoTracking()
                .Where(game => game.Id == parsedGameId)
                .Select(game => game.Name)
                .FirstOrDefaultAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(gameName)) parameters["gameName"] = gameName;
        }

        return parameters;
    }

    private static string? SerializeData(object? data)
    {
        if (data is null) return null;
        try
        {
            return JsonSerializer.Serialize(data, DataJsonOptions);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
