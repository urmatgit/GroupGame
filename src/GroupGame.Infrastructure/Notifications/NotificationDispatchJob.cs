using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Quartz;

namespace GroupGame.Infrastructure.Notifications;

/// <summary>
/// Asynchronous push dispatcher (Quartz). Every run takes due notifications
/// (<c>PushNextAttemptAt &lt;= now</c>, not sent, attempts below the limit), sends them through
/// <see cref="IPushSender"/> and updates the outbox state:
/// success → <c>PushSentAt</c>; failure → attempts++, exponential backoff, parked after max attempts.
/// Runs are idempotent on the database state and never crash the host (ТЗ §16, ADR 0001).
/// </summary>
[DisallowConcurrentExecution]
public sealed class NotificationDispatchJob : IJob
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NotificationDispatchJob> _logger;

    public NotificationDispatchJob(IServiceScopeFactory scopeFactory, ILogger<NotificationDispatchJob> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task Execute(IJobExecutionContext context)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var provider = scope.ServiceProvider;
            var db = provider.GetRequiredService<IAppDbContext>();
            var sender = provider.GetRequiredService<IPushSender>();
            var clock = provider.GetRequiredService<IClock>();
            var options = provider.GetRequiredService<IOptions<NotificationOptions>>().Value;

            var sent = await DispatchAsync(db, sender, clock, options, context.CancellationToken);
            if (sent > 0)
            {
                _logger.LogInformation("Push-диспетчер: отправлено {Sent} уведомлений", sent);
            }
        }
        catch (Exception exception)
        {
            // A failing job must never take the host down; the next tick retries the same rows.
            _logger.LogError(exception, "Ошибка фоновой доставки push-уведомлений");
        }
    }

    /// <summary>One dispatcher pass. Extracted for integration tests and direct invocation.</summary>
    public static async Task<int> DispatchAsync(IAppDbContext db, IPushSender sender, IClock clock,
        NotificationOptions options, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var maxAttempts = Math.Max(1, options.MaxPushAttempts);
        var batchSize = Math.Clamp(options.BatchSize, 1, 500);

        var batch = await db.Notifications
            .Where(n => n.PushSentAt == null
                        && n.PushNextAttemptAt != null
                        && n.PushNextAttemptAt <= now
                        && n.PushAttempts < maxAttempts)
            .OrderBy(n => n.PushNextAttemptAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        if (batch.Count == 0) return 0;

        var userIds = batch.Select(n => n.UserId).Distinct().ToArray();
        var devices = await db.PushDevices
            .AsNoTracking()
            .Where(d => d.IsActive && d.ExpoPushToken != "" && userIds.Contains(d.UserId))
            .Select(d => new { d.UserId, d.ExpoPushToken })
            .ToListAsync(cancellationToken);

        var tokensByUser = devices
            .GroupBy(d => d.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyCollection<string>)g
                .Select(d => d.ExpoPushToken).Distinct().ToArray());

        var sentCount = 0;
        foreach (var notification in batch)
        {
            if (!tokensByUser.TryGetValue(notification.UserId, out var tokens) || tokens.Count == 0)
            {
                // Nothing to deliver to: park the row immediately instead of retrying for hours.
                notification.PushAttempts = maxAttempts;
                notification.PushNextAttemptAt = null;
                notification.PushError = "NO_ACTIVE_PUSH_DEVICES";
                continue;
            }

            try
            {
                await sender.SendAsync(tokens, notification.Title, notification.Message,
                    ParseData(notification.DataJson), cancellationToken);

                notification.PushSentAt = now;
                notification.PushNextAttemptAt = null;
                notification.PushError = null;
                sentCount++;
            }
            catch (Exception exception)
            {
                notification.PushAttempts += 1;
                var error = exception.Message;
                notification.PushError = error.Length > 1000 ? error[..1000] : error;
                notification.PushNextAttemptAt = notification.PushAttempts >= maxAttempts
                    ? null
                    : now.AddMinutes(BackoffMinutes(options, notification.PushAttempts));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return sentCount;
    }

    /// <summary>Exponential backoff: 2, 5, 15, 60, 240 minutes by default; the last step repeats.</summary>
    public static int BackoffMinutes(NotificationOptions options, int attempt)
    {
        var schedule = options.BackoffMinutes is { Length: > 0 } configured
            ? configured
            : new[] { 2, 5, 15, 60, 240 };
        var index = Math.Clamp(attempt - 1, 0, schedule.Length - 1);
        return Math.Max(1, schedule[index]);
    }

    private static IReadOnlyDictionary<string, string>? ParseData(string? dataJson)
    {
        if (string.IsNullOrWhiteSpace(dataJson)) return null;
        try
        {
            using var document = JsonDocument.Parse(dataJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;

            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                result[property.Name] = property.Value.ValueKind switch
                {
                    JsonValueKind.String => property.Value.GetString() ?? string.Empty,
                    JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
                    _ => property.Value.GetRawText()
                };
            }

            return result.Count == 0 ? null : result;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
