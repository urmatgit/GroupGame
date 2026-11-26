using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Admin;

/// <summary>
/// Чистые правила аналитики админ-панели: границы периодов, бакеты day/week, тренды за 30 дней.
/// Вынесены из обработчиков как статические хелперы (покрыты unit-тестами).
/// </summary>
public static class AdminAnalytics
{
    public const int DefaultTrendDays = 30;
    public const int MaxStatsRangeDays = 366;

    /// <summary>Zero-filled daily trend series (ТЗ §18: тренды за 30 дней по дням).</summary>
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

    public static DateTimeOffset StartOfDay(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}
