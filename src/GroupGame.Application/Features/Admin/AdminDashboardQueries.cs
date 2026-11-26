using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>Сводка админ-панели: KPI + тренды за 30 дней (ТЗ §18).</summary>
public sealed record GetAdminDashboardQuery : IQuery<AdminDashboardDto>;

/// <summary>Статистика за период с группировкой по дням или неделям.</summary>
public sealed record GetAdminStatsQuery(DateOnly? From, DateOnly? To, string? GroupBy) : IQuery<AdminStatsDto>;

public sealed class GetAdminDashboardQueryHandler : IQueryHandler<GetAdminDashboardQuery, AdminDashboardDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;

    public GetAdminDashboardQueryHandler(IAppDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<AdminDashboardDto> HandleAsync(GetAdminDashboardQuery query,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var fromDate = today.AddDays(-(AdminAnalytics.DefaultTrendDays - 1));
        var fromUtc = AdminAnalytics.StartOfDay(fromDate);

        var kpis = new DashboardKpiDto(
            TotalUsers: await _db.Users.CountAsync(user => user.Status != AccountStatus.Deleted,
                cancellationToken),
            ActiveUsers: await _db.Users.CountAsync(user => user.Status == AccountStatus.Active,
                cancellationToken),
            NewUsersLast30Days: await _db.Users.CountAsync(user => user.CreatedAt >= fromUtc,
                cancellationToken),
            UpcomingGames: await _db.Games.CountAsync(game => (game.Status == GameStatus.Open
                                                              || game.Status == GameStatus.Full)
                                                             && game.StartDateTimeUtc > now,
                cancellationToken),
            InProgressGames: await _db.Games.CountAsync(game => game.Status == GameStatus.InProgress,
                cancellationToken),
            OpenComplaints: await _db.Complaints.CountAsync(complaint =>
                complaint.Status == ComplaintStatus.New || complaint.Status == ComplaintStatus.InReview,
                cancellationToken),
            ActiveSubscriptions: await _db.Subscriptions.CountAsync(subscription =>
                subscription.Status == SubscriptionStatus.Active && subscription.CurrentPeriodEnd > now,
                cancellationToken),
            CompletedGamesLast30Days: await _db.Games.CountAsync(game => game.Status == GameStatus.Completed
                                                                        && game.EndDateTimeUtc >= fromUtc,
                cancellationToken),
            CancelledGamesLast30Days: await _db.Games.CountAsync(game => game.Status == GameStatus.Cancelled
                                                                         && game.CancelledAt != null
                                                                         && game.CancelledAt >= fromUtc,
                cancellationToken),
            TotalGames: await _db.Games.CountAsync(cancellationToken));

        var userTimes = await _db.Users.Where(user => user.CreatedAt >= fromUtc)
            .Select(user => user.CreatedAt).ToListAsync(cancellationToken);
        var gameTimes = await _db.Games.Where(game => game.CreatedAt >= fromUtc)
            .Select(game => game.CreatedAt).ToListAsync(cancellationToken);
        var complaintTimes = await _db.Complaints.Where(complaint => complaint.CreatedAt >= fromUtc)
            .Select(complaint => complaint.CreatedAt).ToListAsync(cancellationToken);
        var subscriptionTimes = await _db.Subscriptions.Where(subscription => subscription.CreatedAt >= fromUtc)
            .Select(subscription => subscription.CreatedAt).ToListAsync(cancellationToken);

        return new AdminDashboardDto(kpis, AdminAnalytics.BuildTrends(fromDate, today, userTimes, gameTimes,
            complaintTimes, subscriptionTimes));
    }
}

public sealed class GetAdminStatsQueryHandler : IQueryHandler<GetAdminStatsQuery, AdminStatsDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;

    public GetAdminStatsQueryHandler(IAppDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<AdminStatsDto> HandleAsync(GetAdminStatsQuery query, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var toDate = query.To ?? today;
        var fromDate = query.From ?? toDate.AddDays(-(AdminAnalytics.DefaultTrendDays - 1));
        if (fromDate > toDate)
        {
            throw AppExceptions.Validation("Параметр from не может быть позже to.");
        }

        if (toDate.DayNumber - fromDate.DayNumber > AdminAnalytics.MaxStatsRangeDays)
        {
            throw AppExceptions.Validation(
                $"Диапазон статистики не должен превышать {AdminAnalytics.MaxStatsRangeDays} дней.");
        }

        var normalizedGroupBy = string.IsNullOrWhiteSpace(query.GroupBy)
            ? "day"
            : query.GroupBy.Trim().ToLowerInvariant();
        if (normalizedGroupBy is not ("day" or "week"))
        {
            throw AppExceptions.Validation("groupBy должен быть day или week.");
        }

        var fromUtc = AdminAnalytics.StartOfDay(fromDate);
        var toUtc = AdminAnalytics.StartOfDay(toDate.AddDays(1));

        var userTimes = await _db.Users.Where(user => user.CreatedAt >= fromUtc && user.CreatedAt < toUtc)
            .Select(user => user.CreatedAt).ToListAsync(cancellationToken);
        var gameCreated = await _db.Games.Where(game => game.CreatedAt >= fromUtc && game.CreatedAt < toUtc)
            .Select(game => game.CreatedAt).ToListAsync(cancellationToken);
        var gameCompleted = await _db.Games.Where(game => game.Status == GameStatus.Completed
                                                          && game.CompletedAt != null
                                                          && game.CompletedAt >= fromUtc
                                                          && game.CompletedAt < toUtc)
            .Select(game => game.CompletedAt!.Value).ToListAsync(cancellationToken);
        var gameCancelled = await _db.Games.Where(game => game.Status == GameStatus.Cancelled
                                                          && game.CancelledAt != null
                                                          && game.CancelledAt >= fromUtc
                                                          && game.CancelledAt < toUtc)
            .Select(game => game.CancelledAt!.Value).ToListAsync(cancellationToken);
        var complaintsCreated = await _db.Complaints.Where(complaint => complaint.CreatedAt >= fromUtc
                                                                        && complaint.CreatedAt < toUtc)
            .Select(complaint => complaint.CreatedAt).ToListAsync(cancellationToken);
        var complaintsResolved = await _db.Complaints.Where(complaint => complaint.ResolvedAt != null
                                                                         && complaint.ResolvedAt >= fromUtc
                                                                         && complaint.ResolvedAt < toUtc)
            .Select(complaint => complaint.ResolvedAt!.Value).ToListAsync(cancellationToken);
        var subscriptions = await _db.Subscriptions.Where(subscription => subscription.CreatedAt >= fromUtc
                                                                         && subscription.CreatedAt < toUtc)
            .Select(subscription => subscription.CreatedAt).ToListAsync(cancellationToken);

        var buckets = AdminAnalytics.BuildBuckets(fromDate, toDate, normalizedGroupBy);
        var usersByBucket = AdminAnalytics.CountByBucket(userTimes, normalizedGroupBy);
        var gamesByBucket = AdminAnalytics.CountByBucket(gameCreated, normalizedGroupBy);
        var completedByBucket = AdminAnalytics.CountByBucket(gameCompleted, normalizedGroupBy);
        var cancelledByBucket = AdminAnalytics.CountByBucket(gameCancelled, normalizedGroupBy);
        var complaintsByBucket = AdminAnalytics.CountByBucket(complaintsCreated, normalizedGroupBy);
        var resolvedByBucket = AdminAnalytics.CountByBucket(complaintsResolved, normalizedGroupBy);
        var subscriptionsByBucket = AdminAnalytics.CountByBucket(subscriptions, normalizedGroupBy);

        var points = buckets.Select(bucket => new AdminStatsPointDto(
            bucket,
            usersByBucket.GetValueOrDefault(bucket),
            gamesByBucket.GetValueOrDefault(bucket),
            completedByBucket.GetValueOrDefault(bucket),
            cancelledByBucket.GetValueOrDefault(bucket),
            complaintsByBucket.GetValueOrDefault(bucket),
            resolvedByBucket.GetValueOrDefault(bucket),
            subscriptionsByBucket.GetValueOrDefault(bucket))).ToList();

        var totals = new AdminStatsTotalsDto(points.Sum(point => point.NewUsers),
            points.Sum(point => point.GamesCreated), points.Sum(point => point.GamesCompleted),
            points.Sum(point => point.GamesCancelled), points.Sum(point => point.ComplaintsCreated),
            points.Sum(point => point.ComplaintsResolved), points.Sum(point => point.SubscriptionsActivated));

        return new AdminStatsDto(fromDate, toDate, normalizedGroupBy, points, totals);
    }
}
