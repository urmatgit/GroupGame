using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Admin;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Analytics;

public sealed record OrganizerAnalyticsQuery(DateOnly? From, DateOnly? To, Guid? UserId = null)
    : IQuery<OrganizerAnalyticsDto>;

public sealed record OrganizerAnalyticsTotalsDto(
    int GamesCompleted,
    int AttendedPlayers,
    int PaidPlayers,
    int UnpaidPlayers,
    int NoShow,
    int Excused,
    decimal Revenue,
    decimal RentalExpenses,
    decimal NetProfit,
    decimal AverageRevenuePerGame);

public sealed record OrganizerAnalyticsPointDto(
    DateOnly Date,
    int Games,
    int AttendedPlayers,
    int PaidPlayers,
    int UnpaidPlayers,
    int NoShow,
    decimal Revenue,
    decimal RentalExpenses,
    decimal NetProfit);

public sealed record OrganizerAnalyticsGameDto(
    Guid GameId,
    string Name,
    DateTimeOffset StartDateTimeUtc,
    string? VenueName,
    decimal RentalCost,
    decimal PriceAmount,
    int AttendedPlayers,
    int PaidPlayers,
    int UnpaidPlayers,
    int NoShow,
    int Excused,
    decimal Revenue,
    decimal RentalExpenses,
    decimal NetProfit);

public sealed record OrganizerAnalyticsDto(
    DateOnly From,
    DateOnly To,
    string Currency,
    OrganizerAnalyticsTotalsDto Totals,
    IReadOnlyList<OrganizerAnalyticsPointDto> Series,
    IReadOnlyList<OrganizerAnalyticsGameDto> Games);

/// <summary>
/// Аналитика заработка организатора за период. Доход — оплаченные участия (Attended + IsPaid)
/// с учётом гостей; расход — стоимость аренды площадки за каждую завершённую игру (если задана).
/// </summary>
public sealed class OrganizerAnalyticsQueryHandler
    : IQueryHandler<OrganizerAnalyticsQuery, OrganizerAnalyticsDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IEntitlementService _entitlements;

    public OrganizerAnalyticsQueryHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IEntitlementService entitlements)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _entitlements = entitlements;
    }

    public async Task<OrganizerAnalyticsDto> HandleAsync(OrganizerAnalyticsQuery query,
        CancellationToken cancellationToken)
    {
        var requesterId = _currentUser.RequireUserId();
        var organizerId = query.UserId ?? requesterId;

        if (organizerId != requesterId)
        {
            // Viewing someone else's earnings is an administrator-only support/moderator tool.
            // The target does not have to be Premium: the administrator may inspect any user's games.
            if (!_currentUser.IsInRole(SystemRoles.Administrator))
                throw AppExceptions.Forbidden("Аналитика другого пользователя доступна только администратору.");

            var targetExists = await _db.Users.AsNoTracking()
                .AnyAsync(user => user.Id == organizerId && user.Status != AccountStatus.Deleted,
                    cancellationToken);
            if (!targetExists)
                throw AppExceptions.NotFound("Пользователь не найден.");
        }
        else
        {
            // Own analytics still follows the Premium rule (administrators bypass plan limits).
            await _entitlements.EnsureEntitlementAsync(requesterId, EntitlementCodes.CreateGame,
                cancellationToken);
        }

        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var toDate = query.To ?? today;
        var fromDate = query.From ?? toDate.AddDays(-29);
        if (fromDate > toDate)
            throw AppExceptions.Validation("Начало периода не может быть позже окончания.");
        if (toDate.DayNumber - fromDate.DayNumber > AdminAnalytics.MaxStatsRangeDays)
            throw AppExceptions.Validation(
                $"Диапазон аналитики не должен превышать {AdminAnalytics.MaxStatsRangeDays} дней.");

        var fromUtc = AdminAnalytics.StartOfDay(fromDate);
        var toUtc = AdminAnalytics.StartOfDay(toDate.AddDays(1));

        var games = await _db.Games.AsNoTracking()
            .Where(game => game.OrganizerId == organizerId &&
                           game.Status == GameStatus.Completed &&
                           game.StartDateTimeUtc >= fromUtc &&
                           game.StartDateTimeUtc < toUtc)
            .OrderByDescending(game => game.StartDateTimeUtc)
            .Select(game => new
            {
                game.Id,
                game.Name,
                game.StartDateTimeUtc,
                game.PriceAmount,
                game.Currency,
                VenueName = game.Venue != null ? game.Venue.Name : null,
                RentalCost = game.Venue != null ? game.Venue.RentalCost : 0m
            })
            .ToListAsync(cancellationToken);

        var gameIds = games.Select(game => game.Id).ToList();
        var attendance = gameIds.Count == 0
            ? new List<AttendanceRow>()
            : await _db.GameAttendances.AsNoTracking()
                .Where(mark => gameIds.Contains(mark.GameId))
                .Select(mark => new AttendanceRow(mark.GameId, mark.UserId, mark.Status, mark.IsPaid))
                .ToListAsync(cancellationToken);
        var guestCounts = gameIds.Count == 0
            ? new Dictionary<(Guid GameId, Guid UserId), int>()
            : await _db.GameParticipants.AsNoTracking()
                .Where(participant => gameIds.Contains(participant.GameId) &&
                                      participant.Status == ParticipantStatus.Main)
                .Select(participant => new { participant.GameId, participant.UserId, participant.GuestCount })
                .ToDictionaryAsync(item => (item.GameId, item.UserId), item => item.GuestCount, cancellationToken);

        var attendanceByGame = attendance.GroupBy(mark => mark.GameId)
            .ToDictionary(group => group.Key, group => group.ToList());

        var rows = new List<OrganizerAnalyticsGameDto>(games.Count);
        foreach (var game in games)
        {
            var marks = attendanceByGame.GetValueOrDefault(game.Id) ?? new List<AttendanceRow>();
            var attended = 0;
            var paid = 0;
            var unpaid = 0;
            var noShow = 0;
            var excused = 0;
            foreach (var mark in marks)
            {
                if (mark.Status == AttendanceStatus.Attended)
                {
                    var seats = 1 + guestCounts.GetValueOrDefault((game.Id, mark.UserId));
                    attended += seats;
                    if (mark.IsPaid) paid += seats;
                    else unpaid += seats;
                }
                else if (mark.Status == AttendanceStatus.NoShow)
                {
                    noShow++;
                }
                else
                {
                    excused++;
                }
            }

            var revenue = paid * game.PriceAmount;
            var rental = game.RentalCost;
            rows.Add(new OrganizerAnalyticsGameDto(game.Id, game.Name, game.StartDateTimeUtc, game.VenueName,
                rental, game.PriceAmount, attended, paid, unpaid, noShow, excused, revenue, rental,
                revenue - rental));
        }

        var series = new List<OrganizerAnalyticsPointDto>();
        for (var date = fromDate; date <= toDate; date = date.AddDays(1))
        {
            var dayRows = rows.Where(row => DateOnly.FromDateTime(row.StartDateTimeUtc.UtcDateTime) == date)
                .ToList();
            series.Add(new OrganizerAnalyticsPointDto(date,
                dayRows.Count,
                dayRows.Sum(row => row.AttendedPlayers),
                dayRows.Sum(row => row.PaidPlayers),
                dayRows.Sum(row => row.UnpaidPlayers),
                dayRows.Sum(row => row.NoShow),
                dayRows.Sum(row => row.Revenue),
                dayRows.Sum(row => row.RentalExpenses),
                dayRows.Sum(row => row.NetProfit)));
        }

        var revenueTotal = rows.Sum(row => row.Revenue);
        var expenseTotal = rows.Sum(row => row.RentalExpenses);
        var totals = new OrganizerAnalyticsTotalsDto(
            rows.Count,
            rows.Sum(row => row.AttendedPlayers),
            rows.Sum(row => row.PaidPlayers),
            rows.Sum(row => row.UnpaidPlayers),
            rows.Sum(row => row.NoShow),
            rows.Sum(row => row.Excused),
            revenueTotal,
            expenseTotal,
            revenueTotal - expenseTotal,
            rows.Count == 0 ? 0m : Math.Round(revenueTotal / rows.Count, 2, MidpointRounding.AwayFromZero));

        return new OrganizerAnalyticsDto(fromDate, toDate, games.FirstOrDefault()?.Currency ?? "RUB", totals,
            series, rows);
    }

    private sealed record AttendanceRow(Guid GameId, Guid UserId, AttendanceStatus Status, bool IsPaid);
}
