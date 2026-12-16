using System.Globalization;
using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Games.Jobs;

/// <summary>
/// Moves games through their time-driven lifecycle: Open/Full → InProgress → Completed. Idempotent:
/// only games in a pre-transition status are touched, so repeated runs are no-ops.
/// </summary>
public sealed class GameLifecycleProcessor
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ISystemSettings _settings;
    private readonly INotificationService _notifications;

    public GameLifecycleProcessor(IAppDbContext db, IClock clock, ISystemSettings settings,
        INotificationService notifications)
    {
        _db = db;
        _clock = clock;
        _settings = settings;
        _notifications = notifications;
    }

    public async Task<int> ProcessAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var windowHours = await _settings.GetIntAsync(SystemSettingKeys.RatingWindowHours, 48, cancellationToken);
        var autoCancelled = await AutoCancelUnderfilledAsync(now, cancellationToken);

        var games = await _db.Games
            .Where(game => (game.Status == GameStatus.Open ||
                            game.Status == GameStatus.Full ||
                            game.Status == GameStatus.InProgress) &&
                           game.StartDateTimeUtc <= now)
            .ToListAsync(cancellationToken);

        var changed = 0;
        foreach (var game in games)
        {
            if (game.EndDateTimeUtc <= now)
            {
                if (game.Status == GameStatus.Completed) continue;
                game.Status = GameStatus.Completed;
                game.CompletedAt = now;
                game.RatingsOpenAt ??= now.AddHours(windowHours);
                _db.GameHistory.Add(new GameHistory
                {
                    GameId = game.Id,
                    ChangeType = GameChangeType.Completed,
                    Description = "Игра автоматически завершена по времени окончания",
                    CreatedAt = now
                });
                changed++;
            }
            else if (game.StartDateTimeUtc <= now)
            {
                if (game.Status == GameStatus.InProgress) continue;
                game.Status = GameStatus.InProgress;
                _db.GameHistory.Add(new GameHistory
                {
                    GameId = game.Id,
                    ChangeType = GameChangeType.StatusRecalculated,
                    Description = "Игра началась (автоматический переход по времени)",
                    CreatedAt = now
                });
                changed++;
            }
        }

        if (changed > 0) await _db.SaveChangesAsync(cancellationToken);
        return changed + autoCancelled;
    }

    /// <summary>
    /// За несколько часов до старта (в момент дедлайна отмены) отменяет игру, если записано
    /// меньше MinParticipants, и уведомляет всех записавшихся и организатора.
    /// </summary>
    private async Task<int> AutoCancelUnderfilledAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var candidates = await _db.Games
            .Where(game => (game.Status == GameStatus.Open || game.Status == GameStatus.Full) &&
                           game.MinParticipants > 0 &&
                           game.StartDateTimeUtc > now)
            .ToListAsync(cancellationToken);
        if (candidates.Count == 0) return 0;

        var ids = candidates.Select(game => game.Id).ToList();
        var participants = await _db.GameParticipants.AsNoTracking()
            .Where(item => ids.Contains(item.GameId) &&
                           (item.Status == ParticipantStatus.Main || item.Status == ParticipantStatus.Waitlist))
            .Select(item => new { item.GameId, item.UserId, item.Status, item.GuestCount })
            .ToListAsync(cancellationToken);

        var changed = 0;
        foreach (var game in candidates)
        {
            if (game.CancellationDeadline > now) continue;

            var gameParticipants = participants.Where(item => item.GameId == game.Id).ToList();
            var occupiedSeats = gameParticipants
                .Where(item => item.Status == ParticipantStatus.Main)
                .Sum(item => 1 + item.GuestCount);
            if (occupiedSeats >= game.MinParticipants) continue;

            game.Status = GameStatus.Cancelled;
            game.CancelledAt = now;
            game.CancelledByUserId = null;
            game.CancelReason = $"Не набралось минимальное количество участников: {occupiedSeats} из {game.MinParticipants}.";
            _db.GameHistory.Add(new GameHistory
            {
                GameId = game.Id,
                ChangeType = GameChangeType.Cancelled,
                Description = $"Игра автоматически отменена: {game.CancelReason}",
                CreatedAt = now
            });
            changed++;

            var recipients = gameParticipants
                .Where(item => item.Status is ParticipantStatus.Main or ParticipantStatus.Waitlist)
                .Select(item => item.UserId)
                .Append(game.OrganizerId)
                .Distinct()
                .ToList();
            await _notifications.NotifyManyAsync(recipients, NotificationType.GameCancelled,
                "Игра отменена: не набралось участников",
                $"Игра «{game.Name}» отменена: {game.CancelReason}",
                new { gameId = game.Id, reason = "min_participants" }, cancellationToken);
        }

        if (changed > 0) await _db.SaveChangesAsync(cancellationToken);
        return changed;
    }
}

/// <summary>
/// Opens the rating window for completed games: makes submitted scores visible and notifies the
/// participants exactly once (idempotency is derived from existing RatingsOpen notifications).
/// </summary>
public sealed class RatingsWindowProcessor
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ISystemSettings _settings;
    private readonly INotificationService _notifications;

    public RatingsWindowProcessor(IAppDbContext db, IClock clock, ISystemSettings settings,
        INotificationService notifications)
    {
        _db = db;
        _clock = clock;
        _settings = settings;
        _notifications = notifications;
    }

    public async Task<int> OpenWindowsAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var windowHours = await _settings.GetIntAsync(SystemSettingKeys.RatingWindowHours, 48, cancellationToken);

        // Only windows that just opened are handled: the job runs every 10 minutes, so a game whose
        // window opened days ago was already processed (and must not spam old participants).
        var windowOpenedBefore = now.AddHours(-windowHours);
        var recentlyOpenedAfter = now.AddHours(-24);
        var completedRecentlyAfter = now.AddHours(-windowHours - 24);
        var games = await _db.Games
            .Where(game => game.Status == GameStatus.Completed &&
                           (game.RatingsOpenAt != null &&
                            game.RatingsOpenAt <= now &&
                            game.RatingsOpenAt >= recentlyOpenedAfter ||
                            game.RatingsOpenAt == null && game.CompletedAt != null &&
                            game.CompletedAt <= windowOpenedBefore &&
                            game.CompletedAt >= completedRecentlyAfter))
            .ToListAsync(cancellationToken);

        if (games.Count == 0) return 0;

        var gameIds = games.Select(game => game.Id).ToList();
        var alreadyNotified = await LoadNotifiedAsync(gameIds, NotificationType.RatingsOpen, cancellationToken);

        var processed = 0;
        foreach (var game in games)
        {
            var changedForGame = false;
            if (game.RatingsOpenAt is null)
            {
                game.RatingsOpenAt = (game.CompletedAt ?? now).AddHours(windowHours);
                changedForGame = true;
            }

            var ratings = await _db.Ratings
                .Where(rating => rating.GameId == game.Id && !rating.IsVisible)
                .ToListAsync(cancellationToken);
            foreach (var rating in ratings)
            {
                rating.IsVisible = true;
                rating.VisibleAt ??= now;
            }

            var participants = await _db.GameParticipants.AsNoTracking()
                .Where(participant => participant.GameId == game.Id &&
                                      participant.Status == ParticipantStatus.Main)
                .Select(participant => participant.UserId)
                .ToListAsync(cancellationToken);

            var recipients = participants
                .Where(userId => !alreadyNotified.Contains((userId, game.Id)))
                .ToList();

            if (recipients.Count > 0)
            {
                await _notifications.NotifyManyAsync(recipients, NotificationType.RatingsOpen,
                    "Оценки открыты",
                    $"Вы можете оценить участников и организатора игры «{game.Name}».",
                    new { gameId = game.Id }, cancellationToken);
                changedForGame = true;
            }

            if (changedForGame) processed++;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return processed;
    }

    private async Task<HashSet<(Guid UserId, Guid GameId)>> LoadNotifiedAsync(IReadOnlyCollection<Guid> gameIds,
        NotificationType type, CancellationToken cancellationToken)
    {
        var notifications = await _db.Notifications.AsNoTracking()
            .Where(notification => notification.Type == type)
            .Select(notification => new { notification.UserId, notification.DataJson })
            .ToListAsync(cancellationToken);

        var result = new HashSet<(Guid, Guid)>();
        foreach (var notification in notifications)
        {
            if (TryReadGameId(notification.DataJson) is { } gameId && gameIds.Contains(gameId))
            {
                result.Add((notification.UserId, gameId));
            }
        }

        return result;
    }

    internal static Guid? TryReadGameId(string? dataJson)
    {
        if (string.IsNullOrWhiteSpace(dataJson)) return null;
        try
        {
            using var document = JsonDocument.Parse(dataJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("gameId", out var property) &&
                Guid.TryParse(property.GetString(), out var gameId))
            {
                return gameId;
            }
        }
        catch (JsonException)
        {
            // A malformed payload must never break the notification worker.
        }

        return null;
    }
}

/// <summary>
/// Sends reminders before a game starts. Reminder hours are configurable ("notifications.reminder_hours",
/// default "24,12,3": the 12h reminder notifies a registered player one day ahead); a reminder is due once
/// the window is reached and is never sent twice for the same game.
/// </summary>
public sealed class GameReminderProcessor
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ISystemSettings _settings;
    private readonly INotificationService _notifications;

    public GameReminderProcessor(IAppDbContext db, IClock clock, ISystemSettings settings,
        INotificationService notifications)
    {
        _db = db;
        _clock = clock;
        _settings = settings;
        _notifications = notifications;
    }

    public async Task<int> SendRemindersAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var configured = await _settings.GetStringAsync(SystemSettingKeys.ReminderHours, cancellationToken);
        var hours = ParseReminderHours(configured);
        var maxHours = hours.Max();

        var games = await _db.Games.AsNoTracking()
            .Where(game => (game.Status == GameStatus.Open || game.Status == GameStatus.Full) &&
                           game.StartDateTimeUtc > now &&
                           game.StartDateTimeUtc <= now.AddHours(maxHours))
            .OrderBy(game => game.StartDateTimeUtc)
            .ToListAsync(cancellationToken);

        if (games.Count == 0) return 0;

        var gameIds = games.Select(game => game.Id).ToList();
        var participants = await _db.GameParticipants.AsNoTracking()
            .Where(participant => gameIds.Contains(participant.GameId) &&
                                  participant.Status == ParticipantStatus.Main)
            .Select(participant => new { participant.GameId, participant.UserId })
            .ToListAsync(cancellationToken);
        var participantsByGame = participants
            .GroupBy(item => item.GameId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.UserId).ToList());

        var alreadySent = await LoadSentRemindersAsync(cancellationToken);
        var sent = 0;

        foreach (var game in games)
        {
            if (!participantsByGame.TryGetValue(game.Id, out var recipients) || recipients.Count == 0) continue;

            // Only the closest due reminder is sent: a game that starts in two hours gets the "3h"
            // notification instead of both "24h" and "3h" (see BUSINESS_RULES R40).
            var dueHour = hours
                .Where(hour => game.StartDateTimeUtc.AddHours(-hour) <= now)
                .OrderBy(hour => hour)
                .Cast<int?>()
                .FirstOrDefault();
            if (dueHour is null) continue;

            var hourValue = dueHour.Value;
            var (type, title) = hourValue switch
            {
                >= 24 => (NotificationType.Reminder24h, "Напоминание: игра через 24 часа"),
                >= 12 => (NotificationType.Reminder12h, "Напоминание: игра через 12 часов"),
                _ => (NotificationType.Reminder3h, "Напоминание: игра скоро начнётся")
            };
            var message =
                $"Напоминаем: игра «{game.Name}» начнётся {game.StartDateTimeUtc:u} ({game.TimeZoneId}).";

            var targets = recipients
                .Where(userId => !alreadySent.Contains((userId, game.Id, type)))
                .ToList();
            if (targets.Count == 0) continue;

            await _notifications.NotifyManyAsync(targets, type, title, message,
                new { gameId = game.Id }, cancellationToken);
            foreach (var userId in targets) alreadySent.Add((userId, game.Id, type));
            sent += targets.Count;
        }

        return sent;
    }

    private async Task<HashSet<(Guid UserId, Guid GameId, NotificationType Type)>> LoadSentRemindersAsync(
        CancellationToken cancellationToken)
    {
        var since = _clock.UtcNow.AddDays(-7);
        var notifications = await _db.Notifications.AsNoTracking()
            .Where(notification => (notification.Type == NotificationType.Reminder24h ||
                                    notification.Type == NotificationType.Reminder12h ||
                                    notification.Type == NotificationType.Reminder3h) &&
                                   notification.CreatedAt >= since)
            .Select(notification => new { notification.UserId, notification.Type, notification.DataJson })
            .ToListAsync(cancellationToken);

        var result = new HashSet<(Guid, Guid, NotificationType)>();
        foreach (var notification in notifications)
        {
            if (RatingsWindowProcessor.TryReadGameId(notification.DataJson) is { } gameId)
            {
                result.Add((notification.UserId, gameId, notification.Type));
            }
        }

        return result;
    }

    private static int[] ParseReminderHours(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured)) return new[] { 24, 12, 3 };
        var parsed = configured
            .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hour)
                ? hour
                : -1)
            .Where(hour => hour is > 0 and <= 24 * 14)
            .Distinct()
            .ToArray();
        return parsed.Length == 0 ? new[] { 24, 12, 3 } : parsed;
    }
}
