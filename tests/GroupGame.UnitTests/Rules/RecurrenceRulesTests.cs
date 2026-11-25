using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using Xunit;

namespace GroupGame.UnitTests.Rules;

/// <summary>
/// Recurring-template expansion must be deterministic and idempotent (the generator relies on the
/// unique index (TemplateId, StartDateTimeUtc)) and DST-safe (occurrences keep the local wall time).
/// </summary>
public sealed class RecurrenceRulesTests
{
    // 2026-01-01 is a Thursday.
    private static readonly DateOnly StartDate = new(2026, 1, 1);

    private static readonly TimeZoneInfo Moscow = RecurrenceRules.ResolveTimeZone("Europe/Moscow");

    private static GameTemplate Template(
        RecurrenceType recurrence = RecurrenceType.Daily,
        DateOnly? startDate = null,
        TimeOnly? startTime = null,
        int durationMinutes = 120,
        int daysMask = 0,
        DateOnly? endDate = null,
        int? occurrences = null,
        string timeZoneId = "Europe/Moscow",
        TemplateStatus status = TemplateStatus.Active,
        DateOnly? generatedUntil = null) => new()
    {
        Name = "Тестовая игра",
        StartDate = startDate ?? StartDate,
        StartTimeLocal = startTime ?? new TimeOnly(18, 0),
        DurationMinutes = durationMinutes,
        Recurrence = recurrence,
        DaysOfWeek = daysMask,
        EndDate = endDate,
        OccurrencesCount = occurrences,
        TimeZoneId = timeZoneId,
        Status = status,
        GeneratedUntil = generatedUntil,
        MaxPlayers = 12
    };

    private static IReadOnlyList<DateTimeOffset> Enumerate(GameTemplate template, DateTimeOffset? from = null,
        DateTimeOffset? horizon = null, TimeZoneInfo? tz = null) =>
        RecurrenceRules.EnumerateStartTimes(template,
            from ?? new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            horizon ?? new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero),
            tz ?? Moscow);

    [Theory]
    [InlineData(DayOfWeek.Monday, 0)]
    [InlineData(DayOfWeek.Tuesday, 1)]
    [InlineData(DayOfWeek.Wednesday, 2)]
    [InlineData(DayOfWeek.Thursday, 3)]
    [InlineData(DayOfWeek.Friday, 4)]
    [InlineData(DayOfWeek.Saturday, 5)]
    [InlineData(DayOfWeek.Sunday, 6)]
    public void DayBit_MapsIsoWeekdayToBitIndex(DayOfWeek day, int expected)
    {
        Assert.Equal(expected, RecurrenceRules.DayBit(day));
    }

    [Fact]
    public void MaskOf_CombinesSelectedDays()
    {
        var mask = RecurrenceRules.MaskOf(DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday);

        Assert.Equal(1 | 4 | 16, mask);
        Assert.True(RecurrenceRules.IsDaySelected(mask, DayOfWeek.Monday));
        Assert.True(RecurrenceRules.IsDaySelected(mask, DayOfWeek.Friday));
        Assert.False(RecurrenceRules.IsDaySelected(mask, DayOfWeek.Tuesday));
    }

    [Fact]
    public void EnumerateStartTimes_Daily_GeneratesEveryDayWithinHorizon()
    {
        var result = Enumerate(Template());

        Assert.Equal(5, result.Count);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 15, 0, 0, TimeSpan.Zero), result[0]);
        Assert.Equal(new DateTimeOffset(2026, 1, 5, 15, 0, 0, TimeSpan.Zero), result[^1]);
    }

    [Fact]
    public void EnumerateStartTimes_Daily_RespectsEndDate()
    {
        var result = Enumerate(Template(endDate: new DateOnly(2026, 1, 3)));

        Assert.Equal(3, result.Count);
        Assert.Equal(new DateTimeOffset(2026, 1, 3, 15, 0, 0, TimeSpan.Zero), result[^1]);
    }

    [Fact]
    public void EnumerateStartTimes_WeeklyWithoutMask_UsesStartDateWeekday()
    {
        var template = Template(RecurrenceType.Weekly);

        var result = Enumerate(template, horizon: new DateTimeOffset(2026, 1, 20, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(3, result.Count); // Jan 1, 8, 15 — all Thursdays
        Assert.All(result, occurrence => Assert.Equal(DayOfWeek.Thursday, occurrence.UtcDateTime.DayOfWeek));
    }

    [Fact]
    public void EnumerateStartTimes_WeeklyWithMask_GeneratesOnlySelectedWeekdays()
    {
        var template = Template(RecurrenceType.Weekly,
            daysMask: RecurrenceRules.MaskOf(DayOfWeek.Monday, DayOfWeek.Wednesday));

        var result = Enumerate(template, horizon: new DateTimeOffset(2026, 1, 15, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(4, result.Count); // Jan 5, 7, 12, 14
        Assert.All(result, occurrence =>
            Assert.Contains(occurrence.UtcDateTime.DayOfWeek, new[] { DayOfWeek.Monday, DayOfWeek.Wednesday }));
    }

    [Fact]
    public void EnumerateStartTimes_SelectedDays_UsesMaskOnly()
    {
        var template = Template(RecurrenceType.SelectedDays,
            daysMask: RecurrenceRules.MaskOf(DayOfWeek.Tuesday, DayOfWeek.Thursday, DayOfWeek.Saturday));

        var result = Enumerate(template, horizon: new DateTimeOffset(2026, 1, 11, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(5, result.Count); // Jan 1, 3, 6, 8, 10
        Assert.All(result, occurrence =>
            Assert.Contains(occurrence.UtcDateTime.DayOfWeek,
                new[] { DayOfWeek.Tuesday, DayOfWeek.Thursday, DayOfWeek.Saturday }));
    }

    [Fact]
    public void EnumerateStartTimes_SelectedDaysWithEmptyMask_GeneratesNothing()
    {
        var template = Template(RecurrenceType.SelectedDays, daysMask: 0);

        Assert.Empty(Enumerate(template, horizon: new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void EnumerateStartTimes_OccurrencesCount_LimitsNumberOfGeneratedInstances()
    {
        var template = Template(occurrences: 3);

        var result = Enumerate(template, horizon: new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(3, result.Count);
        Assert.Equal(new DateTimeOffset(2026, 1, 3, 15, 0, 0, TimeSpan.Zero), result[^1]);
    }

    [Fact]
    public void EnumerateStartTimes_OccurrencesCount_StopsEvenAfterLongGap()
    {
        var template = Template(RecurrenceType.Weekly, occurrences: 2);

        var result = Enumerate(template, horizon: new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(2, result.Count);
        Assert.Equal(new DateTimeOffset(2026, 1, 8, 15, 0, 0, TimeSpan.Zero), result[^1]);
    }

    [Fact]
    public void EnumerateStartTimes_IsIdempotent_WhenGeneratedUntilIsBookmarked()
    {
        var template = Template();
        var horizon = new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);

        var firstRun = Enumerate(template, horizon: horizon);
        Assert.Equal(10, firstRun.Count); // Jan 1..10, nothing generated yet

        template.GeneratedUntil = DateOnly.FromDateTime(firstRun[^1].UtcDateTime);
        var secondRun = Enumerate(template, horizon: horizon);

        Assert.Empty(secondRun);
    }

    [Fact]
    public void EnumerateStartTimes_GeneratedUntil_AdvanceCursorToNextDay()
    {
        var template = Template(generatedUntil: new DateOnly(2026, 1, 3));

        var result = Enumerate(template, horizon: new DateTimeOffset(2026, 1, 6, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(3, result.Count);
        Assert.Equal(new DateTimeOffset(2026, 1, 4, 15, 0, 0, TimeSpan.Zero), result[0]);
    }

    [Fact]
    public void EnumerateStartTimes_ArchivedTemplate_GeneratesNothing()
    {
        var template = Template(status: TemplateStatus.Archived);

        Assert.Empty(Enumerate(template, horizon: new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void EnumerateStartTimes_SkipsOccurrencesThatAlreadyFinished()
    {
        // 18:00 MSK = 15:00 UTC; the game lasts 120 minutes, so the Jan 1 instance ends at 17:00 UTC.
        var from = new DateTimeOffset(2026, 1, 1, 18, 0, 0, TimeSpan.Zero);

        var result = Enumerate(Template(), from: from, horizon: new DateTimeOffset(2026, 1, 3, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(2, result.Count);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 15, 0, 0, TimeSpan.Zero), result[0]);
    }

    [Fact]
    public void EnumerateStartTimes_IsDeterministic()
    {
        var template = Template(RecurrenceType.Weekly,
            daysMask: RecurrenceRules.MaskOf(DayOfWeek.Monday, DayOfWeek.Thursday));

        var first = Enumerate(template, horizon: new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero));
        var second = Enumerate(template, horizon: new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(first, second);
    }

    [Fact]
    public void EnumerateStartTimes_ConvertsLocalTimeToUtc()
    {
        var result = Enumerate(Template(), horizon: new DateTimeOffset(2026, 1, 1, 23, 0, 0, TimeSpan.Zero));

        Assert.Single(result);
        Assert.Equal(TimeSpan.Zero, result[0].Offset);
        Assert.Equal(15, result[0].UtcDateTime.Hour); // 18:00 MSK
    }

    [Fact]
    public void EnumerateStartTimes_CapsGeneratedPerRun()
    {
        var template = Template(status: TemplateStatus.Active);

        var result = Enumerate(template,
            horizon: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddDays(RecurrenceRules.MaxHorizonDays));

        Assert.Equal(RecurrenceRules.MaxGeneratedPerRun, result.Count);
        Assert.Equal(120, result.Count);
    }

    [Fact]
    public void EnumerateStartTimes_KeepsLocalWallTimeAcrossDst()
    {
        var berlin = RecurrenceRules.ResolveTimeZone("Europe/Berlin");
        var template = Template(RecurrenceType.Weekly,
            startDate: new DateOnly(2026, 3, 22), // Sunday before the March DST switch
            startTime: new TimeOnly(10, 0),
            daysMask: RecurrenceRules.MaskOf(DayOfWeek.Sunday),
            timeZoneId: "Europe/Berlin");

        var result = Enumerate(template,
            from: new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero),
            horizon: new DateTimeOffset(2026, 4, 6, 0, 0, 0, TimeSpan.Zero),
            tz: berlin);

        Assert.Equal(3, result.Count);
        Assert.Equal(new DateTimeOffset(2026, 3, 22, 9, 0, 0, TimeSpan.Zero), result[0]);  // CET  +1
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 8, 0, 0, TimeSpan.Zero), result[1]);  // CEST +2
        Assert.Equal(new DateTimeOffset(2026, 4, 5, 8, 0, 0, TimeSpan.Zero), result[2]);
    }

    [Fact]
    public void LocalToUtc_ConvertsMoscowLocalTime()
    {
        var utc = RecurrenceRules.LocalToUtc(new DateOnly(2026, 11, 25), new TimeOnly(18, 0), Moscow);

        Assert.Equal(new DateTimeOffset(2026, 11, 25, 15, 0, 0, TimeSpan.Zero), utc);
    }

    [Fact]
    public void LocalToUtc_SpringForwardInvalidTime_IsShiftedForward()
    {
        var berlin = RecurrenceRules.ResolveTimeZone("Europe/Berlin");

        // 2026-03-29 02:30 does not exist in Berlin (clocks jump 02:00 -> 03:00).
        var utc = RecurrenceRules.LocalToUtc(new DateOnly(2026, 3, 29), new TimeOnly(2, 30), berlin);

        Assert.Equal(new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero), utc);
    }

    [Fact]
    public void LocalToUtc_FallBackAmbiguousTime_IsResolvedDeterministically()
    {
        var berlin = RecurrenceRules.ResolveTimeZone("Europe/Berlin");

        // 2026-10-25 02:30 is ambiguous; the earlier instant (CEST, +02:00) is picked.
        var utc = RecurrenceRules.LocalToUtc(new DateOnly(2026, 10, 25), new TimeOnly(2, 30), berlin);

        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), utc);
    }

    [Theory]
    [InlineData(1, 17)]  // winter, CET (+01:00): 18:00 -> 17:00 UTC
    [InlineData(7, 16)]  // summer, CEST (+02:00): 18:00 -> 16:00 UTC
    public void LocalToUtc_AppliesSeasonalOffset(int month, int expectedUtcHour)
    {
        var berlin = RecurrenceRules.ResolveTimeZone("Europe/Berlin");

        var utc = RecurrenceRules.LocalToUtc(new DateOnly(2026, month, 15), new TimeOnly(18, 0), berlin);

        Assert.Equal(expectedUtcHour, utc.UtcDateTime.Hour);
        Assert.Equal(TimeSpan.Zero, utc.Offset);
    }

    [Fact]
    public void IsMatchingDay_DailyMatchesEveryDay()
    {
        var template = Template();

        for (var offset = 0; offset < 7; offset++)
        {
            Assert.True(RecurrenceRules.IsMatchingDay(template, StartDate.AddDays(offset)));
        }
    }

    [Fact]
    public void IsMatchingDay_WeeklyWithoutMask_MatchesStartWeekdayOnly()
    {
        var template = Template(RecurrenceType.Weekly);

        Assert.True(RecurrenceRules.IsMatchingDay(template, StartDate));            // Thursday
        Assert.False(RecurrenceRules.IsMatchingDay(template, StartDate.AddDays(1))); // Friday
    }

    [Fact]
    public void OccurrencesBefore_WithoutLimit_ReturnsNull()
    {
        Assert.Null(RecurrenceRules.OccurrencesBefore(Template(), new DateOnly(2026, 1, 5)));
    }

    [Fact]
    public void OccurrencesBefore_CountsMatchingDatesStrictlyBeforeTheDate()
    {
        var template = Template(occurrences: 10);

        Assert.Equal(0, RecurrenceRules.OccurrencesBefore(template, StartDate));
        Assert.Equal(3, RecurrenceRules.OccurrencesBefore(template, StartDate.AddDays(3)));
    }

    [Fact]
    public void ResolveTimeZone_UnknownIdFallsBackToUtc()
    {
        Assert.Equal(TimeZoneInfo.Utc, RecurrenceRules.ResolveTimeZone("Not/ARealZone"));
        Assert.Equal(TimeZoneInfo.Utc, RecurrenceRules.ResolveTimeZone(""));
        Assert.Equal(TimeZoneInfo.Utc, RecurrenceRules.ResolveTimeZone("   "));
    }

    [Fact]
    public void ResolveTimeZone_KnownIanaIdReturnsExpectedOffset()
    {
        var timeZone = RecurrenceRules.ResolveTimeZone("Europe/Moscow");

        Assert.NotEqual(TimeZoneInfo.Utc, timeZone);
        Assert.Equal(TimeSpan.FromHours(3), timeZone.GetUtcOffset(new DateTime(2026, 1, 15, 12, 0, 0)));
    }
}
