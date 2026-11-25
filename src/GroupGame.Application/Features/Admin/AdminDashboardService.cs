using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>
/// Admin dashboard KPI + 30-day trends and the flexible statistics series (ТЗ §18, docs/API.md).
/// Trends and series are computed over a bounded window, so grouping happens in memory on purpose:
/// the query only pulls the timestamp columns of a limited period (documented in the report).
/// </summary>
public sealed class AdminDashboardService
{
    public const int DefaultTrendDays = 30;
    public const int MaxStatsRangeDays = 366;

    private readonly IAppDbContext _db;
    private readonly IClock _clock;

    public AdminDashboardService(IAppDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<AdminDashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var fromDate = today.AddDays(-(DefaultTrendDays - 1));
        var fromUtc = StartOfDay(fromDate);

        var kpis = new DashboardKpiDto(
            TotalUsers: await _db.Users.CountAsync(u => u.Status != AccountStatus.Deleted, cancellationToken),
            ActiveUsers: await _db.Users.CountAsync(u => u.Status == AccountStatus.Active, cancellationToken),
            NewUsersLast30Days: await _db.Users.CountAsync(u => u.CreatedAt >= fromUtc, cancellationToken),
            UpcomingGames: await _db.Games.CountAsync(g => (g.Status == GameStatus.Open
                                                            || g.Status == GameStatus.Full)
                                                           && g.StartDateTimeUtc > now, cancellationToken),
            InProgressGames: await _db.Games.CountAsync(g => g.Status == GameStatus.InProgress,
                cancellationToken),
            OpenComplaints: await _db.Complaints.CountAsync(c => c.Status == ComplaintStatus.New
                                                                 || c.Status == ComplaintStatus.InReview,
                cancellationToken),
            ActiveSubscriptions: await _db.Subscriptions.CountAsync(s => s.Status == SubscriptionStatus.Active
                                                                        && s.CurrentPeriodEnd > now,
                cancellationToken),
            CompletedGamesLast30Days: await _db.Games.CountAsync(g => g.Status == GameStatus.Completed
                                                                    && g.EndDateTimeUtc >= fromUtc,
                cancellationToken),
            CancelledGamesLast30Days: await _db.Games.CountAsync(g => g.Status == GameStatus.Cancelled
                                                                     && g.CancelledAt != null
                                                                     && g.CancelledAt >= fromUtc,
                cancellationToken),
            TotalGames: await _db.Games.CountAsync(cancellationToken));

        var userTimes = await _db.Users.Where(u => u.CreatedAt >= fromUtc)
            .Select(u => u.CreatedAt).ToListAsync(cancellationToken);
        var gameTimes = await _db.Games.Where(g => g.CreatedAt >= fromUtc)
            .Select(g => g.CreatedAt).ToListAsync(cancellationToken);
        var complaintTimes = await _db.Complaints.Where(c => c.CreatedAt >= fromUtc)
            .Select(c => c.CreatedAt).ToListAsync(cancellationToken);
        var subscriptionTimes = await _db.Subscriptions.Where(s => s.CreatedAt >= fromUtc)
            .Select(s => s.CreatedAt).ToListAsync(cancellationToken);

        return new AdminDashboardDto(kpis, BuildTrends(fromDate, today, userTimes, gameTimes, complaintTimes,
            subscriptionTimes));
    }

    /// <summary>Zero-filled daily trend series (extracted so the date bucketing is unit-tested).</summary>
    public static IReadOnlyList<DashboardTrendPointDto> BuildTrends(DateOnly fromDate, DateOnly toDate,
        IEnumerable<DateTimeOffset> userTimes, IEnumerable<DateTimeOffset> gameTimes,
        IEnumerable<DateTimeOffset> complaintTimes, IEnumerable<DateTimeOffset> subscriptionTimes)
    {
        int[] users = new int[toDate.DayNumber - fromDate.DayNumber + 1];
        int[] games = new int[users.Length];
        int[] complaints = new int[users.Length];
        int[] subscriptions = new int[users.Length];

        void Accumulate(IEnumerable<DateTimeOffset> times, int[] target)
        {
            foreach (var time in times)
            {
                var date = DateOnly.FromDateTime(time.UtcDateTime);
                var index = date.DayNumber - fromDate.DayNumber;
                if (index >= 0 && index < target.Length) target[index]++;
            }
        }

        Accumulate(userTimes, users);
        Accumulate(gameTimes, games);
        Accumulate(complaintTimes, complaints);
        Accumulate(subscriptionTimes, subscriptions);

        var points = new List<DashboardTrendPointDto>(users.Length);
        for (var i = 0; i < users.Length; i++)
        {
            points.Add(new DashboardTrendPointDto(fromDate.AddDays(i), users[i], games[i], complaints[i],
                subscriptions[i]));
        }

        return points;
    }

    // ---------------------------------------------------------------- stats

    public async Task<AdminStatsDto> GetStatsAsync(DateOnly? from, DateOnly? to, string? groupBy,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var toDate = to ?? today;
        var fromDate = from ?? toDate.AddDays(-(DefaultTrendDays - 1));
        if (fromDate > toDate)
        {
            throw AppExceptions.Validation("Параметр from не может быть позже to.");
        }

        if (toDate.DayNumber - fromDate.DayNumber > MaxStatsRangeDays)
        {
            throw AppExceptions.Validation($"Диапазон статистики не должен превышать {MaxStatsRangeDays} дней.");
        }

        var normalizedGroupBy = string.IsNullOrWhiteSpace(groupBy) ? "day" : groupBy.Trim().ToLowerInvariant();
        if (normalizedGroupBy is not ("day" or "week"))
        {
            throw AppExceptions.Validation("groupBy должен быть day или week.");
        }

        var fromUtc = StartOfDay(fromDate);
        var toUtc = StartOfDay(toDate.AddDays(1));

        var userTimes = await _db.Users.Where(u => u.CreatedAt >= fromUtc && u.CreatedAt < toUtc)
            .Select(u => u.CreatedAt).ToListAsync(cancellationToken);
        var gameCreated = await _db.Games.Where(g => g.CreatedAt >= fromUtc && g.CreatedAt < toUtc)
            .Select(g => g.CreatedAt).ToListAsync(cancellationToken);
        var gameCompleted = await _db.Games.Where(g => g.Status == GameStatus.Completed
                                                       && g.CompletedAt != null
                                                       && g.CompletedAt >= fromUtc && g.CompletedAt < toUtc)
            .Select(g => g.CompletedAt!.Value).ToListAsync(cancellationToken);
        var gameCancelled = await _db.Games.Where(g => g.Status == GameStatus.Cancelled
                                                       && g.CancelledAt != null
                                                       && g.CancelledAt >= fromUtc && g.CancelledAt < toUtc)
            .Select(g => g.CancelledAt!.Value).ToListAsync(cancellationToken);
        var complaintsCreated = await _db.Complaints.Where(c => c.CreatedAt >= fromUtc && c.CreatedAt < toUtc)
            .Select(c => c.CreatedAt).ToListAsync(cancellationToken);
        var complaintsResolved = await _db.Complaints.Where(c => c.ResolvedAt != null
                                                                 && c.ResolvedAt >= fromUtc
                                                                 && c.ResolvedAt < toUtc)
            .Select(c => c.ResolvedAt!.Value).ToListAsync(cancellationToken);
        var subscriptions = await _db.Subscriptions.Where(s => s.CreatedAt >= fromUtc && s.CreatedAt < toUtc)
            .Select(s => s.CreatedAt).ToListAsync(cancellationToken);

        var buckets = BuildBuckets(fromDate, toDate, normalizedGroupBy);
        var usersByBucket = CountByBucket(userTimes, normalizedGroupBy);
        var gamesByBucket = CountByBucket(gameCreated, normalizedGroupBy);
        var completedByBucket = CountByBucket(gameCompleted, normalizedGroupBy);
        var cancelledByBucket = CountByBucket(gameCancelled, normalizedGroupBy);
        var complaintsByBucket = CountByBucket(complaintsCreated, normalizedGroupBy);
        var resolvedByBucket = CountByBucket(complaintsResolved, normalizedGroupBy);
        var subscriptionsByBucket = CountByBucket(subscriptions, normalizedGroupBy);

        var points = buckets.Select(bucket => new AdminStatsPointDto(
            bucket,
            usersByBucket.GetValueOrDefault(bucket),
            gamesByBucket.GetValueOrDefault(bucket),
            completedByBucket.GetValueOrDefault(bucket),
            cancelledByBucket.GetValueOrDefault(bucket),
            complaintsByBucket.GetValueOrDefault(bucket),
            resolvedByBucket.GetValueOrDefault(bucket),
            subscriptionsByBucket.GetValueOrDefault(bucket))).ToList();

        var totals = new AdminStatsTotalsDto(points.Sum(p => p.NewUsers), points.Sum(p => p.GamesCreated),
            points.Sum(p => p.GamesCompleted), points.Sum(p => p.GamesCancelled),
            points.Sum(p => p.ComplaintsCreated), points.Sum(p => p.ComplaintsResolved),
            points.Sum(p => p.SubscriptionsActivated));

        return new AdminStatsDto(fromDate, toDate, normalizedGroupBy, points, totals);
    }

    /// <summary>First day of the bucket that contains <paramref name="date"/> (weeks start on Monday).</summary>
    public static DateOnly BucketStart(DateOnly date, string groupBy)
    {
        if (!string.Equals(groupBy, "week", StringComparison.OrdinalIgnoreCase)) return date;
        var offset = ((int)date.DayOfWeek + 6) % 7; // Monday=0 ... Sunday=6
        return date.AddDays(-offset);
    }

    public static IReadOnlyList<DateOnly> BuildBuckets(DateOnly fromDate, DateOnly toDate, string groupBy)
    {
        var step = string.Equals(groupBy, "week", StringComparison.OrdinalIgnoreCase) ? 7 : 1;
        var start = BucketStart(fromDate, groupBy);
        var buckets = new List<DateOnly>();
        for (var cursor = start; cursor <= toDate; cursor = cursor.AddDays(step))
        {
            buckets.Add(cursor);
        }

        return buckets;
    }

    public static IReadOnlyDictionary<DateOnly, int> CountByBucket(IEnumerable<DateTimeOffset> times,
        string groupBy)
    {
        var result = new Dictionary<DateOnly, int>();
        foreach (var time in times)
        {
            var bucket = BucketStart(DateOnly.FromDateTime(time.UtcDateTime), groupBy);
            result[bucket] = result.GetValueOrDefault(bucket) + 1;
        }

        return result;
    }

    private static DateTimeOffset StartOfDay(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}
