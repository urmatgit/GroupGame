using GroupGame.Application.Features.Admin;
using Xunit;

namespace GroupGame.UnitTests.Admin;

/// <summary>Unit tests for admin analytics date bucketing (dashboard trends and stats series).</summary>
public sealed class AdminAnalyticsTests
{
    [Theory]
    [InlineData("2026-11-23", "2026-11-23")] // Monday
    [InlineData("2026-11-25", "2026-11-23")] // Wednesday → Monday
    [InlineData("2026-11-29", "2026-11-23")] // Sunday → Monday
    public void BucketStart_WeekStartsOnMonday(string date, string expected)
    {
        var actual = AdminDashboardService.BucketStart(DateOnly.Parse(date), "week");
        Assert.Equal(DateOnly.Parse(expected), actual);
    }

    [Fact]
    public void BucketStart_Day_ReturnsSameDate()
    {
        var date = new DateOnly(2026, 11, 25);
        Assert.Equal(date, AdminDashboardService.BucketStart(date, "day"));
    }

    [Fact]
    public void BuildBuckets_Day_ReturnsEveryDayInclusive()
    {
        var buckets = AdminDashboardService.BuildBuckets(new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 22),
            "day");

        Assert.Equal(3, buckets.Count);
        Assert.Equal(new DateOnly(2026, 11, 20), buckets[0]);
        Assert.Equal(new DateOnly(2026, 11, 22), buckets[2]);
    }

    [Fact]
    public void BuildBuckets_Week_StartsAtMondayOfFirstWeek()
    {
        // 2026-11-20 is Friday, the range ends on 2026-11-30 (Monday).
        var buckets = AdminDashboardService.BuildBuckets(new DateOnly(2026, 11, 20),
            new DateOnly(2026, 11, 30), "week");

        Assert.Equal(new DateOnly(2026, 11, 16), buckets[0]);
        Assert.Equal(new DateOnly(2026, 11, 23), buckets[1]);
        Assert.Equal(new DateOnly(2026, 11, 30), buckets[2]);
    }

    [Fact]
    public void CountByBucket_GroupsTimestampsByDay()
    {
        var times = new[]
        {
            At(2026, 11, 20, 1),
            At(2026, 11, 20, 23),
            At(2026, 11, 21, 10)
        };

        var grouped = AdminDashboardService.CountByBucket(times, "day");

        Assert.Equal(2, grouped[new DateOnly(2026, 11, 20)]);
        Assert.Equal(1, grouped[new DateOnly(2026, 11, 21)]);
    }

    [Fact]
    public void CountByBucket_GroupsWeekendIntoSameWeek()
    {
        var times = new[]
        {
            At(2026, 11, 21, 9), // Saturday
            At(2026, 11, 22, 19) // Sunday
        };

        var grouped = AdminDashboardService.CountByBucket(times, "week");

        Assert.Equal(2, grouped[new DateOnly(2026, 11, 16)]);
    }

    [Fact]
    public void BuildTrends_ZeroFillsEveryDayAndCountsEvents()
    {
        var trends = AdminDashboardService.BuildTrends(
            new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 22),
            new[] { At(2026, 11, 20, 8), At(2026, 11, 22, 8) },
            new[] { At(2026, 11, 21, 12) },
            Array.Empty<DateTimeOffset>(),
            Array.Empty<DateTimeOffset>());

        Assert.Equal(3, trends.Count);
        Assert.Equal(new DashboardTrendPointDto(new DateOnly(2026, 11, 20), 1, 0, 0, 0), trends[0]);
        Assert.Equal(new DashboardTrendPointDto(new DateOnly(2026, 11, 21), 0, 1, 0, 0), trends[1]);
        Assert.Equal(new DashboardTrendPointDto(new DateOnly(2026, 11, 22), 1, 0, 0, 0), trends[2]);
    }

    [Fact]
    public void BuildTrends_IgnoresEventsOutsideWindow()
    {
        var trends = AdminDashboardService.BuildTrends(
            new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 20),
            new[] { At(2026, 11, 19, 8), At(2026, 11, 21, 8), At(2026, 11, 20, 8) },
            Array.Empty<DateTimeOffset>(), Array.Empty<DateTimeOffset>(), Array.Empty<DateTimeOffset>());

        var single = Assert.Single(trends);
        Assert.Equal(1, single.NewUsers);
    }

    private static DateTimeOffset At(int year, int month, int day, int hour) =>
        new(new DateTime(year, month, day, hour, 0, 0, DateTimeKind.Utc));
}
