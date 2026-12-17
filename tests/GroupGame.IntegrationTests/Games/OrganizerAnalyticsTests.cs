using System.Net;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Games;

/// <summary>
/// Аналитика заработка организатора: оплаченные посещения, аренда площадки, гости и неоплаченные участия.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class OrganizerAnalyticsTests : GamesTestBase
{
    public OrganizerAnalyticsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Analytics_CountsPaidAttendeesMinusRentalCost()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var now = DateTimeOffset.UtcNow;

        var venueId = await Fixture.WithDbAsync(async db =>
        {
            var cityId = await db.Cities.Select(city => city.Id).FirstAsync();
            var venue = new Venue
            {
                CityId = cityId,
                OwnerUserId = organizer.UserId,
                Name = $"Зал с арендой {Guid.NewGuid():N}",
                Address = "ул. Арендная, 1",
                RentalCost = 1000m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.Venues.Add(venue);
            await db.SaveChangesAsync();
            return venue.Id;
        });

        var game1 = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: now.AddMinutes(-40), durationMinutes: 60, maxPlayers: 6, price: 500m);
        await MutateGameAsync(game1, game => game.VenueId = venueId);
        await AddParticipantDirectAsync(game1, player2.UserId, ParticipantStatus.Main);
        await AddParticipantDirectAsync(game1, player3.UserId, ParticipantStatus.Main);
        await Fixture.WithDbAsync(async db =>
        {
            var row = await db.GameParticipants.SingleAsync(item =>
                item.GameId == game1 && item.UserId == player2.UserId);
            row.GuestCount = 1;
            await db.SaveChangesAsync();
        });
        await AddAttendanceDirectAsync(game1, player2.UserId, organizer.UserId, AttendanceStatus.Attended, paid: true);
        await AddAttendanceDirectAsync(game1, player3.UserId, organizer.UserId, AttendanceStatus.Attended, paid: false);

        var game2 = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: now.AddMinutes(-2), durationMinutes: 60, maxPlayers: 6, price: 500m);
        await AddParticipantDirectAsync(game2, player2.UserId, ParticipantStatus.Main);
        await AddAttendanceDirectAsync(game2, player2.UserId, organizer.UserId, AttendanceStatus.Attended, paid: true);

        var from = DateOnly.FromDateTime(now.UtcDateTime);
        var to = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        using var response = await GetAsync(
            $"/api/organizer/analytics?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}", organizer.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var body = await TestJson.ReadRootAsync(response);
        var totals = body.Element("totals");

        Assert.Equal(2, totals.IntOr("gamesCompleted", 0));
        Assert.Equal(4, totals.IntOr("attendedPlayers", 0));
        Assert.Equal(3, totals.IntOr("paidPlayers", 0));
        Assert.Equal(1, totals.IntOr("unpaidPlayers", 0));
        Assert.Equal(1500m, totals.DecimalOr("revenue", 0m));
        Assert.Equal(1000m, totals.DecimalOr("rentalExpenses", 0m));
        Assert.Equal(500m, totals.DecimalOr("netProfit", 0m));
        Assert.Equal(0, totals.IntOr("noShow", 0));

        var games = body.Element("games").EnumerateArray().ToList();
        Assert.Equal(2, games.Count);
        var rented = games.Single(item => item.GuidId("gameId") == game1);
        Assert.Equal(1000m, rented.DecimalOr("rentalExpenses", 0m));
        Assert.Equal(1000m, rented.DecimalOr("revenue", 0m));
        Assert.Equal(2, rented.IntOr("paidPlayers", 0));
        Assert.Equal(1, rented.IntOr("unpaidPlayers", 0));
    }

    [Fact]
    public async Task Attendance_PaidFlag_IsStored()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddDays(-1), durationMinutes: 60, maxPlayers: 6);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);

        using var response = await PostAsync($"/api/games/{gameId}/attendance",
            new { marks = new[] { new { userId = player2.UserId, status = "Attended", paid = false } } },
            organizer.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);

        var mark = await Fixture.WithDbAsync(async db =>
            await db.GameAttendances.AsNoTracking().SingleAsync(item => item.GameId == gameId));
        Assert.False(mark.IsPaid);
        Assert.Equal(AttendanceStatus.Attended, mark.Status);
    }

    [Fact]
    public async Task Analytics_OnlyOrganizerOwnGames()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddHours(-1), durationMinutes: 60, maxPlayers: 6);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddAttendanceDirectAsync(gameId, player2.UserId, organizer.UserId);

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        using var response = await GetAsync(
            $"/api/organizer/analytics?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}", player2.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var body = await TestJson.ReadRootAsync(response);
        Assert.Equal(0, body.Element("totals").IntOr("gamesCompleted", -1));
    }
}
