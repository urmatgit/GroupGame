using System.Net;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Games;

/// <summary>
/// Attendance (ТЗ §12) and ratings/reviews (ТЗ §13): only after completion, only real participants,
/// score hidden until the configurable window opens, no self-rating or duplicates.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AttendanceRatingsTests : GamesTestBase
{
    public AttendanceRatingsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    private async Task<(Guid GameId, Guid OrganizerUserId, AuthSession Player2, AuthSession Player3, AuthSession Player4)>
        CreateCompletedGameWithAttendanceAsync()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var player4 = await PlayerAsync(4);

        var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddDays(-3), durationMinutes: 60, maxPlayers: 6);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddParticipantDirectAsync(gameId, player3.UserId, ParticipantStatus.Main);
        await AddAttendanceDirectAsync(gameId, player2.UserId, organizer.UserId);
        await AddAttendanceDirectAsync(gameId, player3.UserId, organizer.UserId);

        return (gameId, organizer.UserId, player2, player3, player4);
    }

    [Fact]
    public async Task Attendance_RequiresCompletedGame()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var openGameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        using var response = await PostAsync($"/api/games/{openGameId}/attendance",
            new { marks = new[] { new { userId = player2.UserId, status = "Attended" } } },
            organizer.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task Attendance_OnlyOrganizerOrStaffCanMark()
    {
        var (gameId, _, player2, _, _) = await CreateCompletedGameWithAttendanceAsync();

        using var response = await PostAsync($"/api/games/{gameId}/attendance",
            new { marks = new[] { new { userId = player2.UserId, status = "Attended" } } },
            player2.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Attendance_MarksMainParticipants_Idempotently()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var player4 = await PlayerAsync(4);
        var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddDays(-2), durationMinutes: 60, maxPlayers: 6);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);

        var body = new
        {
            marks = new[]
            {
                new { userId = player2.UserId, status = "NoShow", comment = "Не пришёл" }
            }
        };

        using (var first = await PostAsync($"/api/games/{gameId}/attendance", body, organizer.AccessToken))
        {
            await AssertSuccessAsync(first, HttpStatusCode.OK);
        }

        using (var second = await PostAsync($"/api/games/{gameId}/attendance", body, organizer.AccessToken))
        {
            await AssertSuccessAsync(second, HttpStatusCode.OK);
            var root = await TestJson.ReadRootAsync(second);
            Assert.Single(root.Element("marks").EnumerateArray());
        }

        var attendance = await Fixture.WithDbAsync(async db => await db.GameAttendances.AsNoTracking()
            .Where(item => item.GameId == gameId)
            .ToListAsync());
        var row = Assert.Single(attendance);
        Assert.Equal(AttendanceStatus.NoShow, row.Status);
        Assert.Equal("Не пришёл", row.Comment);
        Assert.Equal(organizer.UserId, row.MarkedByUserId);

        Assert.Single(await NotificationsAsync(player2.UserId, NotificationType.AttendanceMarked));

        using var notParticipant = await PostAsync($"/api/games/{gameId}/attendance",
            new { marks = new[] { new { userId = player4.UserId, status = "Attended" } } },
            organizer.AccessToken);
        await AssertProblemAsync(notParticipant, HttpStatusCode.UnprocessableEntity, "INVALID_ATTENDANCE_MARK");
    }

    [Fact]
    public async Task Attendance_Read_OnlyOrganizerOrStaffCanViewPaidAndComments()
    {
        var (gameId, _, player2, _, player4) = await CreateCompletedGameWithAttendanceAsync();

        using (var participant = await GetAsync($"/api/games/{gameId}/attendance", player2.AccessToken))
        {
            await AssertProblemAsync(participant, HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        using (var stranger = await GetAsync($"/api/games/{gameId}/attendance", player4.AccessToken))
        {
            await AssertProblemAsync(stranger, HttpStatusCode.Forbidden, "FORBIDDEN");
        }
    }

    [Fact]
    public async Task Ratings_AreHiddenUntilWindow_ThenVisibleWithNotification()
    {
        var (gameId, organizerUserId, player2, player3, _) = await CreateCompletedGameWithAttendanceAsync();
        await MutateGameAsync(gameId, game =>
        {
            game.CompletedAt = DateTimeOffset.UtcNow.AddHours(-1);
            game.RatingsOpenAt = null;
        });

        using (var hidden = await GetAsync($"/api/games/{gameId}/ratings", player2.AccessToken))
        {
            await AssertProblemAsync(hidden, HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        using (var submit = await PostAsync($"/api/games/{gameId}/ratings", new
               {
                   ratings = new[]
                   {
                       new { toUserId = organizerUserId, score = 5, comment = "Отличная организация" }
                   }
               }, player2.AccessToken))
        {
            await AssertSuccessAsync(submit, HttpStatusCode.OK);
            var body = await TestJson.ReadRootAsync(submit);
            Assert.Equal(1, body.IntOr("created", -1));
        }

        Assert.Equal(0, await RunRatingsWindowAsync());

        await MutateGameAsync(gameId, game => game.CompletedAt = DateTimeOffset.UtcNow.AddHours(-49));
        Assert.Equal(1, await RunRatingsWindowAsync());

        using (var visible = await GetAsync($"/api/games/{gameId}/ratings", player3.AccessToken))
        {
            await AssertSuccessAsync(visible, HttpStatusCode.OK);
            var root = await TestJson.ReadRootAsync(visible);
            var ratings = root.EnumerateArray().ToList();
            var rating = Assert.Single(ratings);
            Assert.Equal(5, rating.IntOr("score", -1));
            Assert.Equal("Отличная организация", rating.Text("comment"));
            Assert.Equal(organizerUserId, rating.GuidId("toUserId"));
        }

        Assert.Single(await NotificationsAsync(player2.UserId, NotificationType.RatingsOpen));
    }

    [Fact]
    public async Task Ratings_RequireConfirmedEmail()
    {
        var (gameId, organizerUserId, player2, _, _) = await CreateCompletedGameWithAttendanceAsync();
        await Fixture.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == player2.UserId);
            user.EmailConfirmedAt = null;
            await db.SaveChangesAsync();
        });

        using var response = await PostAsync($"/api/games/{gameId}/ratings",
            new { ratings = new[] { new { toUserId = organizerUserId, score = 5 } } },
            player2.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "EMAIL_NOT_CONFIRMED");
    }

    [Fact]
    public async Task Ratings_RejectSelfRatingDuplicatesAndNonParticipants()
    {
        var (gameId, organizerUserId, player2, _, player4) = await CreateCompletedGameWithAttendanceAsync();
        await MutateGameAsync(gameId, game => game.RatingsOpenAt = DateTimeOffset.UtcNow.AddHours(-1));

        using (var self = await PostAsync($"/api/games/{gameId}/ratings",
                   new { ratings = new[] { new { toUserId = player2.UserId, score = 5 } } },
                   player2.AccessToken))
        {
            await AssertProblemAsync(self, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        }

        using (var badScore = await PostAsync($"/api/games/{gameId}/ratings",
                   new { ratings = new[] { new { toUserId = organizerUserId, score = 6 } } },
                   player2.AccessToken))
        {
            await AssertProblemAsync(badScore, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        }

        using (var nonParticipant = await PostAsync($"/api/games/{gameId}/ratings",
                   new { ratings = new[] { new { toUserId = player4.UserId, score = 4 } } },
                   player2.AccessToken))
        {
            await AssertProblemAsync(nonParticipant, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        }

        using (var outsider = await PostAsync($"/api/games/{gameId}/ratings",
                   new { ratings = new[] { new { toUserId = organizerUserId, score = 4 } } },
                   player4.AccessToken))
        {
            await AssertProblemAsync(outsider, HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        using (var valid = await PostAsync($"/api/games/{gameId}/ratings",
                   new { ratings = new[] { new { toUserId = organizerUserId, score = 5 } } },
                   player2.AccessToken))
        {
            await AssertSuccessAsync(valid, HttpStatusCode.OK);
        }

        using (var duplicate = await PostAsync($"/api/games/{gameId}/ratings",
                   new { ratings = new[] { new { toUserId = organizerUserId, score = 4 } } },
                   player2.AccessToken))
        {
            await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, "CONFLICT");
        }
    }

    [Fact]
    public async Task Ratings_RequireCompletedGame()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var openGameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        using var response = await PostAsync($"/api/games/{openGameId}/ratings",
            new { ratings = new[] { new { toUserId = organizer.UserId, score = 5 } } },
            player2.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task ReportGame_CreatesComplaint()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        using var response = await PostAsync($"/api/games/{gameId}/reports", new
        {
            category = "Other",
            description = "Некорректно указан адрес площадки"
        }, player2.AccessToken);

        await AssertSuccessAsync(response, HttpStatusCode.Created);
        var body = await TestJson.ReadRootAsync(response);
        Assert.Equal("New", body.Text("status"), StringComparer.OrdinalIgnoreCase);

        var complaint = await Fixture.WithDbAsync(async db => await db.Complaints.AsNoTracking()
            .SingleAsync(item => item.TargetGameId == gameId));
        Assert.Equal(ComplaintTargetType.Game, complaint.TargetType);
        Assert.Equal(player2.UserId, complaint.ReporterUserId);
        Assert.Equal(ComplaintStatus.New, complaint.Status);
    }

    [Fact]
    public async Task AttendanceSummary_ReturnsMarkedParticipants()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddDays(-2), durationMinutes: 60);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddAttendanceDirectAsync(gameId, player2.UserId, organizer.UserId);

        using var response = await GetAsync($"/api/games/{gameId}/attendance", organizer.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var root = await TestJson.ReadRootAsync(response);
        var marks = root.Element("marks").EnumerateArray().ToList();
        var mark = Assert.Single(marks);
        Assert.Equal(player2.UserId, mark.GuidId("userId"));
        Assert.Equal("attended", mark.Text("status"), StringComparer.OrdinalIgnoreCase);
    }
}
