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
    public async Task UncheckingPaid_ChangesRevenueAndNetProfit()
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
                Name = $"Зал 2000 {Guid.NewGuid():N}",
                Address = "ул. Арендная, 2",
                RentalCost = 2000m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.Venues.Add(venue);
            await db.SaveChangesAsync();
            return venue.Id;
        });

        var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: now.AddMinutes(-30), durationMinutes: 60, maxPlayers: 6, price: 500m);
        await MutateGameAsync(gameId, game => game.VenueId = venueId);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddParticipantDirectAsync(gameId, player3.UserId, ParticipantStatus.Main);

        using var firstMark = await PostAsync($"/api/games/{gameId}/attendance", new
        {
            marks = new[]
            {
                new { userId = player2.UserId, status = "Attended", paid = true },
                new { userId = player3.UserId, status = "Attended", paid = true }
            }
        }, organizer.AccessToken);
        await AssertSuccessAsync(firstMark, HttpStatusCode.OK);

        var from = DateOnly.FromDateTime(now.UtcDateTime);
        var to = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        var url = $"/api/organizer/analytics?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}";

        using var before = await GetAsync(url, organizer.AccessToken);
        await AssertSuccessAsync(before, HttpStatusCode.OK);
        var beforeTotals = (await TestJson.ReadRootAsync(before)).Element("totals");
        Assert.Equal(1000m, beforeTotals.DecimalOr("revenue", 0m));
        Assert.Equal(2000m, beforeTotals.DecimalOr("rentalExpenses", 0m));
        Assert.Equal(-1000m, beforeTotals.DecimalOr("netProfit", 0m));
        Assert.Equal(2, beforeTotals.IntOr("paidPlayers", 0));

        // Снимаем галочку «Оплатил» у одного из двух участников.
        using var secondMark = await PostAsync($"/api/games/{gameId}/attendance", new
        {
            marks = new[]
            {
                new { userId = player2.UserId, status = "Attended", paid = true },
                new { userId = player3.UserId, status = "Attended", paid = false }
            }
        }, organizer.AccessToken);
        await AssertSuccessAsync(secondMark, HttpStatusCode.OK);

        // GET /attendance обязан вернуть актуальный признак оплаты (иначе UI при повторном открытии сбрасывает его).
        using var attendanceResponse = await GetAsync($"/api/games/{gameId}/attendance", organizer.AccessToken);
        await AssertSuccessAsync(attendanceResponse, HttpStatusCode.OK);
        var attendanceMarks = (await TestJson.ReadRootAsync(attendanceResponse)).Element("marks").EnumerateArray().ToList();
        Assert.False(attendanceMarks.Single(mark => mark.GuidId("userId") == player3.UserId).BoolOr("paid", true));
        Assert.True(attendanceMarks.Single(mark => mark.GuidId("userId") == player2.UserId).BoolOr("paid", false));

        using var after = await GetAsync(url, organizer.AccessToken);
        await AssertSuccessAsync(after, HttpStatusCode.OK);
        var afterTotals = (await TestJson.ReadRootAsync(after)).Element("totals");
        Assert.Equal(500m, afterTotals.DecimalOr("revenue", 0m));
        Assert.Equal(2000m, afterTotals.DecimalOr("rentalExpenses", 0m));
        Assert.Equal(-1500m, afterTotals.DecimalOr("netProfit", 0m));
        Assert.Equal(1, afterTotals.IntOr("paidPlayers", 0));
        Assert.Equal(1, afterTotals.IntOr("unpaidPlayers", 0));
        Assert.Equal(2, afterTotals.IntOr("attendedPlayers", 0));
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
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "ENTITLEMENT_REQUIRED");
    }

    [Fact]
    public async Task Analytics_AdminCanViewAnyOrganizer()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddMinutes(-30), durationMinutes: 60, maxPlayers: 6, price: 700m);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddAttendanceDirectAsync(gameId, player2.UserId, organizer.UserId, AttendanceStatus.Attended, paid: true);

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        using var response = await GetAsync(
            $"/api/organizer/analytics?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&userId={organizer.UserId}",
            admin.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var body = await TestJson.ReadRootAsync(response);
        var totals = body.Element("totals");
        Assert.Equal(1, totals.IntOr("gamesCompleted", 0));
        Assert.Equal(1, totals.IntOr("paidPlayers", 0));
        Assert.Equal(700m, totals.DecimalOr("revenue", 0m));
        Assert.Single(body.Element("games").EnumerateArray());
    }

    [Fact]
    public async Task Analytics_NonAdminCannotViewAnotherUser()
    {
        var organizer = await OrganizerAsync();
        var adminId = await GetUserIdAsync(TestDataSeeder.AdminEmail);
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);

        using var response = await GetAsync(
            $"/api/organizer/analytics?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&userId={adminId}",
            organizer.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Analytics_AdminCanViewNonPremiumOrganizer()
    {
        // A user may have completed games even after their Premium subscription expired;
        // an administrator must still be able to inspect the earnings history.
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var freeOrganizerId = await GetUserIdAsync(TestDataSeeder.Player2Email);
        var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
            organizerEmail: TestDataSeeder.Player2Email,
            startUtc: DateTimeOffset.UtcNow.AddMinutes(-30), durationMinutes: 60, maxPlayers: 6, price: 900m);
        _ = gameId;
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);

        using var response = await GetAsync(
            $"/api/organizer/analytics?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&userId={freeOrganizerId}",
            admin.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var body = await TestJson.ReadRootAsync(response);
        Assert.Equal(1, body.Element("totals").IntOr("gamesCompleted", 0));
    }

    [Fact]
    public async Task Analytics_AdminUnknownUser_ReturnsNotFound()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);

        using var response = await GetAsync(
            $"/api/organizer/analytics?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&userId={Guid.NewGuid()}",
            admin.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }
}
