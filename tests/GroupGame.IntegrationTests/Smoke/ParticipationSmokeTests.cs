using System.Net;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Xunit;

namespace GroupGame.IntegrationTests.Smoke;

/// <summary>
/// The critical acceptance scenarios §10/§21/§25: Main/Waitlist FIFO, concurrent joins for the last
/// place (exactly one Main), single promotion after a main participant leaves, duplicate/cancelled/
/// blacklisted joins, and concurrent leaves without duplicate promotions.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ParticipationSmokeTests : ApiTestBase
{
    public ParticipationSmokeTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    private Task<AuthSession> OrganizerAsync() => IssueSessionAsync(TestDataSeeder.PlayerEmail);

    private Task<AuthSession> Player2Async() => IssueSessionAsync(TestDataSeeder.Player2Email);

    private Task<AuthSession> Player3Async() => IssueSessionAsync(TestDataSeeder.Player3Email);

    private Task<AuthSession> Player4Async() => IssueSessionAsync(TestDataSeeder.Player4Email);

    private Task<AuthSession> Player5Async() => IssueSessionAsync(TestDataSeeder.Player5Email);

    private static async Task<string?> ParticipationStatusAsync(HttpResponseMessage response) =>
        (await TestJson.ReadRootAsync(response)).Text("status");

    [Fact]
    public async Task Join_WhenPlacesAvailable_BecomesMain()
    {
        var organizer = await OrganizerAsync();
        var game = await CreateGameAsync(organizer.AccessToken, maxPlayers: 4);
        var player = await Player2Async();

        using var join = await JoinAsync(game.Id, player.AccessToken);
        await AssertSuccessAsync(join, HttpStatusCode.Created);
        Assert.Equal("main", await ParticipationStatusAsync(join), ignoreCase: true);

        var (main, waitlist) = await CountParticipantsDirectAsync(game.Id);
        Assert.Equal(1, main);
        Assert.Equal(0, waitlist);

        var updated = await GetGameAsync(game.Id);
        Assert.Equal(1, updated.OccupiedPlaces);
        Assert.Equal(3, updated.FreePlaces);
    }

    [Fact]
    public async Task Join_WhenFull_GoesToWaitlistWithFifoPositions()
    {
        var organizer = await OrganizerAsync();
        var game = await CreateGameAsync(organizer.AccessToken, maxPlayers: 2);
        var p2 = await Player2Async();
        var p3 = await Player3Async();
        var p4 = await Player4Async();
        var p5 = await Player5Async();

        using (var join = await JoinAsync(game.Id, p2.AccessToken))
        {
            await AssertSuccessAsync(join, HttpStatusCode.Created);
            Assert.Equal("main", await ParticipationStatusAsync(join), ignoreCase: true);
        }

        using (var join = await JoinAsync(game.Id, p3.AccessToken))
        {
            await AssertSuccessAsync(join, HttpStatusCode.Created);
            Assert.Equal("main", await ParticipationStatusAsync(join), ignoreCase: true);
        }

        using (var join = await JoinAsync(game.Id, p4.AccessToken))
        {
            await AssertSuccessAsync(join, HttpStatusCode.Created);
            var participation = await TestJson.ReadRootAsync(join);
            Assert.Equal("waitlist", participation.Text("status"), ignoreCase: true);
            Assert.Equal(1, participation.IntOr("queuePosition", -1));
        }

        using (var join = await JoinAsync(game.Id, p5.AccessToken))
        {
            await AssertSuccessAsync(join, HttpStatusCode.Created);
            var participation = await TestJson.ReadRootAsync(join);
            Assert.Equal("waitlist", participation.Text("status"), ignoreCase: true);
            Assert.Equal(2, participation.IntOr("queuePosition", -1));
        }

        var (mainCount, waitlistCount) = await CountParticipantsDirectAsync(game.Id);
        Assert.Equal(2, mainCount);
        Assert.Equal(2, waitlistCount);

        var participants = await GetParticipantsAsync(game.Id);
        Assert.Equal(2, participants.MainCount);
        Assert.Equal(2, participants.WaitlistCount);
        Assert.Equal(1, participants.Waitlist[0].QueuePosition);
        Assert.Equal(2, participants.Waitlist[1].QueuePosition);

        var updated = await GetGameAsync(game.Id);
        Assert.Equal("full", updated.Status, ignoreCase: true);
        Assert.Equal(0, updated.FreePlaces);
    }

    [Fact]
    public async Task ConcurrentJoin_ForTheLastPlace_ExactlyOneMain()
    {
        var organizer = await OrganizerAsync();
        var game = await CreateGameAsync(organizer.AccessToken, maxPlayers: 2, name: "QA concurrent join");

        var competitors = new List<AuthSession>();
        for (var i = 0; i < 10; i++)
        {
            competitors.Add(await CreateUserDirectAsync());
        }

        // Fill the first slot so that ten requests race for exactly one remaining place.
        using (var warmUp = await JoinAsync(game.Id, competitors[0].AccessToken))
        {
            Assert.True((int)warmUp.StatusCode < 300, "Первое место должно заниматься без конфликта.");
        }

        var responses = await Task.WhenAll(competitors.Skip(1).Select(user => JoinAsync(game.Id, user.AccessToken)));
        try
        {
            Assert.All(responses, response => Assert.True((int)response.StatusCode < 500,
                $"Join вернул {(int)response.StatusCode} (ожидался 2xx/4xx без 500)."));

            var bodies = await Task.WhenAll(responses.Select(TestJson.ReadRootAsync));
            var mainCount = bodies.Count(body =>
                string.Equals(body.Text("status"), "main", StringComparison.OrdinalIgnoreCase));
            var waitlistCount = bodies.Count(body =>
                string.Equals(body.Text("status"), "waitlist", StringComparison.OrdinalIgnoreCase));

            Assert.Equal(1, mainCount);
            Assert.Equal(8, waitlistCount);

            var (dbMain, dbWaitlist) = await CountParticipantsDirectAsync(game.Id);
            Assert.Equal(2, dbMain);
            Assert.Equal(8, dbWaitlist);

            // FIFO positions must stay dense and unique — no two participants share a position.
            var participants = await GetParticipantsDirectAsync(game.Id);
            var queuePositions = participants
                .Where(participant => participant.Status == ParticipantStatus.Waitlist)
                .Select(participant => participant.QueuePosition!.Value)
                .OrderBy(position => position)
                .ToArray();

            Assert.Equal(Enumerable.Range(1, 8), queuePositions);

            var updated = await GetGameAsync(game.Id);
            Assert.Equal(2, updated.OccupiedPlaces);
            Assert.True(updated.OccupiedPlaces <= updated.MaxPlayers,
                "Количество Main не должно превышать MaxPlayers.");
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }
    }

    [Fact]
    public async Task DuplicateJoin_Returns409()
    {
        var organizer = await OrganizerAsync();
        var game = await CreateGameAsync(organizer.AccessToken, maxPlayers: 4);
        var player = await Player2Async();

        using (var join = await JoinAsync(game.Id, player.AccessToken))
        {
            await AssertSuccessAsync(join, HttpStatusCode.Created);
        }

        using var duplicate = await JoinAsync(game.Id, player.AccessToken);

        await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, "ALREADY_JOINED", "CONFLICT",
            "SLOT_UNAVAILABLE");
    }

    [Fact]
    public async Task LeaveMain_PromotesExactlyOneFromWaitlist()
    {
        // A single-slot game is created directly: the public API requires at least two players, while
        // this scenario needs exactly one main place to prove the "one promotion" rule.
        var gameId = await CreateGameDirectAsync(maxPlayers: 1);
        var main = await Player2Async();
        var firstInQueue = await Player3Async();
        var secondInQueue = await Player4Async();

        using (var join = await JoinAsync(gameId, main.AccessToken)) await AssertSuccessAsync(join, HttpStatusCode.Created);
        using (var join = await JoinAsync(gameId, firstInQueue.AccessToken)) await AssertSuccessAsync(join, HttpStatusCode.Created);
        using (var join = await JoinAsync(gameId, secondInQueue.AccessToken)) await AssertSuccessAsync(join, HttpStatusCode.Created);

        using var leave = await LeaveAsync(gameId, main.AccessToken);
        await AssertSuccessAsync(leave, HttpStatusCode.OK, HttpStatusCode.NoContent);

        var participants = await GetParticipantsAsync(gameId);
        Assert.Single(participants.Main);
        Assert.Equal(firstInQueue.UserId, participants.Main[0].UserId);
        Assert.Single(participants.Waitlist);
        Assert.Equal(secondInQueue.UserId, participants.Waitlist[0].UserId);
        Assert.Equal(1, participants.Waitlist[0].QueuePosition);

        var (mainCount, waitlistCount) = await CountParticipantsDirectAsync(gameId);
        Assert.Equal(1, mainCount);
        Assert.Equal(1, waitlistCount);

        // A second leave of the promoted participant promotes the last one exactly once.
        using var promotedLeave = await LeaveAsync(gameId, firstInQueue.AccessToken);
        await AssertSuccessAsync(promotedLeave, HttpStatusCode.OK, HttpStatusCode.NoContent);

        var afterSecondLeave = await GetParticipantsAsync(gameId);
        Assert.Single(afterSecondLeave.Main);
        Assert.Equal(secondInQueue.UserId, afterSecondLeave.Main[0].UserId);
        Assert.Empty(afterSecondLeave.Waitlist);
    }

    [Fact]
    public async Task TwoConcurrentLeaves_DoNotDuplicatePromotions()
    {
        var organizer = await OrganizerAsync();
        var game = await CreateGameAsync(organizer.AccessToken, maxPlayers: 2);
        var firstMain = await Player2Async();
        var secondMain = await Player3Async();
        var firstInQueue = await Player4Async();
        var secondInQueue = await Player5Async();

        foreach (var user in new[] { firstMain, secondMain, firstInQueue, secondInQueue })
        {
            using var join = await JoinAsync(game.Id, user.AccessToken);
            await AssertSuccessAsync(join, HttpStatusCode.Created);
        }

        var responses = await Task.WhenAll(
            LeaveAsync(game.Id, firstMain.AccessToken),
            LeaveAsync(game.Id, secondMain.AccessToken));
        try
        {
            Assert.All(responses, response => Assert.True((int)response.StatusCode < 500,
                $"Leave вернул {(int)response.StatusCode}."));
            Assert.All(responses, response => Assert.True(
                response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent,
                $"Leave должен вернуть 200/204, получен {(int)response.StatusCode}."));
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }

        var participants = await GetParticipantsAsync(game.Id);
        Assert.Equal(2, participants.MainCount);
        Assert.Empty(participants.Waitlist);

        var mainUserIds = participants.Main.Select(item => item.UserId).ToArray();
        Assert.Contains(firstInQueue.UserId, mainUserIds);
        Assert.Contains(secondInQueue.UserId, mainUserIds);
        Assert.Equal(mainUserIds.Length, mainUserIds.Distinct().Count());

        var (mainCount, waitlistCount) = await CountParticipantsDirectAsync(game.Id);
        Assert.Equal(2, mainCount);
        Assert.Equal(0, waitlistCount);
        Assert.True(mainCount <= 2, "Продвижений не должно быть больше освободившихся мест.");
    }

    [Fact]
    public async Task Join_ToCancelledGame_Returns422()
    {
        var cancelledGameId = await GetDemoGameIdAsync(TestDataSeeder.DemoCancelledGameName);
        var player = await Player2Async();

        using var join = await JoinAsync(cancelledGameId, player.AccessToken);

        await AssertProblemAsync(join, HttpStatusCode.UnprocessableEntity, "GAME_NOT_JOINABLE");
    }

    [Fact]
    public async Task Join_ToCompletedGame_Returns422()
    {
        var completedGameId = await GetDemoGameIdAsync(TestDataSeeder.DemoCompletedGameName);
        var player = await Player2Async();

        using var join = await JoinAsync(completedGameId, player.AccessToken);

        await AssertProblemAsync(join, HttpStatusCode.UnprocessableEntity, "GAME_NOT_JOINABLE");
    }

    [Fact]
    public async Task Join_BlacklistedByOrganizer_IsRejected()
    {
        var organizer = await OrganizerAsync();
        var player = await Player2Async();
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        using (var blacklist = await AddBlacklistAsync(organizer.AccessToken, player.UserId))
        {
            await AssertSuccessAsync(blacklist, HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.NoContent);
        }

        using var join = await JoinAsync(gameId, player.AccessToken);

        Assert.True(join.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.UnprocessableEntity,
            $"Запись в чёрный список должна отклоняться 403/422, получен {(int)join.StatusCode}.");
        var problem = await TestJson.ReadRootAsync(join);
        Assert.Equal("BLACKLISTED", problem.Text("title"), ignoreCase: true);
    }

    [Fact]
    public async Task Leave_AfterCancellationDeadline_Returns422()
    {
        var gameId = await CreateGameDirectAsync(startUtc: DateTimeOffset.UtcNow.AddHours(1));
        var player = await Player2Async();

        using (var join = await JoinAsync(gameId, player.AccessToken))
        {
            await AssertSuccessAsync(join, HttpStatusCode.Created);
        }

        using var leave = await LeaveAsync(gameId, player.AccessToken);

        await AssertProblemAsync(leave, HttpStatusCode.UnprocessableEntity, "CANCELLATION_DEADLINE_PASSED");
    }

    [Fact]
    public async Task Join_ToUnknownGame_Returns404()
    {
        var player = await Player2Async();

        using var join = await JoinAsync(Guid.NewGuid(), player.AccessToken);

        await AssertProblemAsync(join, HttpStatusCode.NotFound, "NOT_FOUND");
    }
}
