using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Users;

/// <summary>Attendance KPI shown on the own/public profile and inside auth responses.</summary>
public sealed record AttendanceSummary(int Played, int Attended, int NoShow, int Excused, double AttendanceRate);

/// <summary>Aggregated visible rating of a user.</summary>
public sealed record UserRatingSummary(double? Rating, int RatingCount);

/// <summary>Shared read helpers for user statistics (used by auth, profile and admin features).</summary>
public static class UserStatsQueries
{
    /// <summary>Computes attendance KPIs from the attendance journal.</summary>
    public static async Task<AttendanceSummary> GetAttendanceSummaryAsync(this IAppDbContext db, Guid userId,
        CancellationToken cancellationToken = default)
    {
        var grouped = await db.GameAttendances.AsNoTracking()
            .Where(a => a.UserId == userId)
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var attended = grouped.FirstOrDefault(x => x.Status == AttendanceStatus.Attended)?.Count ?? 0;
        var noShow = grouped.FirstOrDefault(x => x.Status == AttendanceStatus.NoShow)?.Count ?? 0;
        var excused = grouped.FirstOrDefault(x => x.Status == AttendanceStatus.Excused)?.Count ?? 0;
        var played = attended + noShow + excused;

        // A user without a single marked game is reported as fully reliable (no penalty for a fresh account).
        var rate = played == 0 ? 1.0 : Math.Round(attended / (double)played, 3);
        return new AttendanceSummary(played, attended, noShow, excused, rate);
    }

    /// <summary>Average score over ratings that have already been revealed (anti-retaliation window).</summary>
    public static async Task<UserRatingSummary> GetRatingSummaryAsync(this IAppDbContext db, Guid userId,
        CancellationToken cancellationToken = default)
    {
        var visible = db.Ratings.AsNoTracking()
            .Where(r => r.ToUserId == userId && r.IsVisible);

        var count = await visible.CountAsync(cancellationToken);
        if (count == 0) return new UserRatingSummary(null, 0);

        var average = await visible.AverageAsync(r => (double)r.Score, cancellationToken);
        return new UserRatingSummary(Math.Round(average, 2), count);
    }
}
