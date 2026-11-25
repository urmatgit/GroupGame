using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;

namespace GroupGame.Domain.Rules;

/// <summary>
/// Recurring-template expansion. Occurrences are produced in the template's own IANA time zone and
/// converted to UTC (DST-safe), which is what the database stores.
/// </summary>
public static class RecurrenceRules
{
    public const int MaxHorizonDays = 180;
    public const int MaxGeneratedPerRun = 120;

    /// <summary>ISO weekday 1..7 (Monday..Sunday) to bit index 0..6.</summary>
    public static int DayBit(DayOfWeek day) => ((int)day + 6) % 7;

    public static bool IsDaySelected(int mask, DayOfWeek day) => (mask & (1 << DayBit(day))) != 0;

    public static int MaskOf(params DayOfWeek[] days) => days.Aggregate(0, (mask, d) => mask | (1 << DayBit(d)));

    /// <summary>
    /// Enumerates template occurrences starting from the first not-yet-generated date up to
    /// <paramref name="horizonEndUtc"/>. Deterministic and idempotent: the same inputs produce the same
    /// dates, so the generator can rely on the unique index (TemplateId, StartDateTimeUtc).
    /// </summary>
    public static IReadOnlyList<DateTimeOffset> EnumerateStartTimes(
        GameTemplate template,
        DateTimeOffset fromUtc,
        DateTimeOffset horizonEndUtc,
        TimeZoneInfo? timeZone = null)
    {
        var results = new List<DateTimeOffset>();
        if (template.Status == TemplateStatus.Archived) return results;

        var tz = timeZone ?? ResolveTimeZone(template.TimeZoneId);
        var limitDate = DateOnly.FromDateTime(horizonEndUtc.UtcDateTime);
        if (template.EndDate is { } endDate && endDate < limitDate) limitDate = endDate;

        var cursor = template.StartDate;
        if (template.GeneratedUntil is { } generatedUntil && generatedUntil >= cursor)
        {
            cursor = generatedUntil.AddDays(1);
        }

        while (cursor <= limitDate)
        {
            if (template.OccurrencesCount is { } maxCount && OccurrencesBefore(template, cursor) >= maxCount) break;

            if (IsMatchingDay(template, cursor))
            {
                var startUtc = LocalToUtc(cursor, template.StartTimeLocal, tz);
                if (startUtc.AddMinutes(template.DurationMinutes) > fromUtc)
                {
                    results.Add(startUtc);
                    if (results.Count >= MaxGeneratedPerRun) break;
                }
            }

            cursor = cursor.AddDays(1);
        }

        return results;
    }

    /// <summary>Number of occurrences (matching local dates) before the given local date.</summary>
    public static int? OccurrencesBefore(GameTemplate template, DateOnly date)
    {
        if (template.OccurrencesCount is null) return null;
        var count = 0;
        var cursor = template.StartDate;
        while (cursor < date)
        {
            if (IsMatchingDay(template, cursor)) count++;
            cursor = cursor.AddDays(1);
        }

        return count;
    }

    public static bool IsMatchingDay(GameTemplate template, DateOnly date) => template.Recurrence switch
    {
        RecurrenceType.Daily => true,
        // Weekly without an explicit day mask repeats on the weekday of the start date.
        RecurrenceType.Weekly => IsDaySelected(
            template.DaysOfWeek == 0 ? 1 << DayBit(template.StartDate.DayOfWeek) : template.DaysOfWeek,
            date.DayOfWeek),
        RecurrenceType.SelectedDays => IsDaySelected(template.DaysOfWeek, date.DayOfWeek),
        _ => false
    };

    public static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId)) return TimeZoneInfo.Utc;
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (Exception)
        {
            return TimeZoneInfo.Utc;
        }
    }

    /// <summary>DST-safe conversion of a local date/time in a time zone to UTC.</summary>
    public static DateTimeOffset LocalToUtc(DateOnly date, TimeOnly time, TimeZoneInfo timeZone)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(time), DateTimeKind.Unspecified);

        while (timeZone.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }

        var offset = timeZone.IsAmbiguousTime(local)
            ? timeZone.GetAmbiguousTimeOffsets(local).Max()
            : timeZone.GetUtcOffset(local);

        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
