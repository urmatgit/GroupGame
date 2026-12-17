using System.Net;
using System.Text.Json;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Games;

/// <summary>
/// The most critical acceptance scenarios (ТЗ §10, §11, §21): transaction-safe join/leave, FIFO waitlist
/// and exactly-one promotion under concurrent requests.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ParticipationTests : GamesTestBase
{
    public ParticipationTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Join_WithFreePlace_BecomesMain_AndNotifies()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(maxPlayers: 2);

        using var response = await JoinAsync(gameId, player2.AccessToken);

        await AssertSuccessAsync(response, HttpStatusCode.Created);
        var body = await TestJson.ReadRootAsync(response);
        Assert.Equal("main", body.Text("status"), StringComparer.OrdinalIgnoreCase);

        var participants = await GetParticipantsAsync(gameId);
        Assert.Equal(1, participants.MainCount);
        Assert.Equal(0, participants.WaitlistCount);
        Assert.Equal(player2.UserId, Assert.Single(participants.Main).UserId);

        var notifications = await NotificationsAsync(player2.UserId, NotificationType.JoinConfirmed);
        Assert.Single(notifications);

        var game = await GameRowAsync(gameId);
        Assert.Equal(GameStatus.Open, game.Status);
    }

    [Fact]
    public async Task Join_WhenFull_UsesFifoWaitlistPositions()
    {
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var player4 = await PlayerAsync(4);
        var gameId = await CreateGameDirectAsync(maxPlayers: 1);

        using var mainResponse = await JoinAsync(gameId, player2.AccessToken);
        await AssertSuccessAsync(mainResponse, HttpStatusCode.Created);

        using var waitlist3 = await JoinAsync(gameId, player3.AccessToken);
        await AssertSuccessAsync(waitlist3, HttpStatusCode.Created);
        var body3 = await TestJson.ReadRootAsync(waitlist3);
        Assert.Equal("waitlist", body3.Text("status"), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(1, body3.IntOr("queuePosition", -1));

        using var waitlist4 = await JoinAsync(gameId, player4.AccessToken);
        await AssertSuccessAsync(waitlist4, HttpStatusCode.Created);
        var body4 = await TestJson.ReadRootAsync(waitlist4);
        Assert.Equal(2, body4.IntOr("queuePosition", -1));

        var participants = await GetParticipantsAsync(gameId);
        Assert.Equal(1, participants.MainCount);
        Assert.Equal(2, participants.WaitlistCount);
        Assert.Equal(new[] { 1, 2 }, participants.Waitlist
            .Select(item => item.QueuePosition ?? -1)
            .ToArray());

        var game = await GameRowAsync(gameId);
        Assert.Equal(GameStatus.Full, game.Status);
        Assert.Single(await NotificationsAsync(player3.UserId, NotificationType.WaitlistJoined));
    }

    [Fact]
    public async Task Join_Twice_Returns409AlreadyJoined()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(maxPlayers: 4);

        using var first = await JoinAsync(gameId, player2.AccessToken);
        await AssertSuccessAsync(first, HttpStatusCode.Created);

        using var second = await JoinAsync(gameId, player2.AccessToken);
        await AssertProblemAsync(second, HttpStatusCode.Conflict, "ALREADY_JOINED");
    }

    [Fact]
    public async Task Join_CancelledGame_Returns422GameNotJoinable()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(status: GameStatus.Cancelled);

        using var response = await JoinAsync(gameId, player2.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "GAME_NOT_JOINABLE");
    }

    [Fact]
    public async Task Join_CompletedGame_Returns422GameNotJoinable()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddDays(-3));

        using var response = await JoinAsync(gameId, player2.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "GAME_NOT_JOINABLE");
    }

    [Fact]
    public async Task Join_UserBlockedByOrganizer_Returns422Blacklisted()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync();
        await AddBlacklistDirectAsync(organizer.UserId, player2.UserId);

        using var response = await JoinAsync(gameId, player2.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "BLACKLISTED");
    }

    [Fact]
    public async Task Join_SuspendedAccount_Returns403AccountNotActive()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync();
        await Fixture.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == player2.UserId);
            user.Status = AccountStatus.Suspended;
            await db.SaveChangesAsync();
        });

        using var response = await JoinAsync(gameId, player2.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "ACCOUNT_NOT_ACTIVE");
    }

    [Fact]
    public async Task Join_UnconfirmedContact_Returns403ContactNotConfirmed()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync();
        await Fixture.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == player2.UserId);
            user.EmailConfirmedAt = null;
            user.PhoneConfirmedAt = null;
            await db.SaveChangesAsync();
        });

        using var response = await JoinAsync(gameId, player2.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "CONTACT_NOT_CONFIRMED");
    }

    [Fact]
    public async Task Join_PhoneConfirmed_BecomesMainEvenWithoutEmailConfirmation()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync();
        await Fixture.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == player2.UserId);
            user.EmailConfirmedAt = null;
            user.PhoneNumber = "+996700000001";
            user.PhoneConfirmedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        });

        using var response = await JoinAsync(gameId, player2.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.Created);
    }

    [Fact]
    public async Task Join_FullGame_NewPlayerWithReliability100_DisplacesLowestReliabilityToWaitlist()
    {
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var player4 = await PlayerAsync(4);
        var gameId = await CreateGameDirectAsync(maxPlayers: 2);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddParticipantDirectAsync(gameId, player3.UserId, ParticipantStatus.Main);
        await Fixture.WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(user => user.Id == player2.UserId)).Reliability = 90;
            (await db.Users.SingleAsync(user => user.Id == player3.UserId)).Reliability = 70;
            await db.SaveChangesAsync();
        });

        using var response = await JoinAsync(gameId, player4.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.Created);
        var body = await TestJson.ReadRootAsync(response);
        Assert.Equal("main", body.Text("status"), StringComparer.OrdinalIgnoreCase);

        var participants = await GetParticipantsAsync(gameId);
        Assert.Equal(2, participants.MainCount);
        Assert.Contains(participants.Main, item => item.UserId == player2.UserId);
        Assert.Contains(participants.Main, item => item.UserId == player4.UserId);
        Assert.DoesNotContain(participants.Main, item => item.UserId == player3.UserId);
        var waitlisted = Assert.Single(participants.Waitlist);
        Assert.Equal(player3.UserId, waitlisted.UserId);
        Assert.Equal(1, waitlisted.QueuePosition);

        Assert.Single(await NotificationsAsync(player4.UserId, NotificationType.JoinConfirmed));
        Assert.Contains(await NotificationsAsync(player3.UserId, NotificationType.WaitlistJoined),
            item => item.Message.Contains("более высокой надёжностью"));
        Assert.Equal(GameStatus.Full, (await GameRowAsync(gameId)).Status);
    }

    [Fact]
    public async Task Join_FullGame_NewPlayerBelowReliability100_GoesToWaitlist()
    {
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var player4 = await PlayerAsync(4);
        var gameId = await CreateGameDirectAsync(maxPlayers: 2);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddParticipantDirectAsync(gameId, player3.UserId, ParticipantStatus.Main);
        await Fixture.WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(user => user.Id == player2.UserId)).Reliability = 90;
            (await db.Users.SingleAsync(user => user.Id == player3.UserId)).Reliability = 70;
            (await db.Users.SingleAsync(user => user.Id == player4.UserId)).Reliability = 95;
            await db.SaveChangesAsync();
        });

        using var response = await JoinAsync(gameId, player4.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.Created);
        var body = await TestJson.ReadRootAsync(response);
        Assert.Equal("waitlist", body.Text("status"), StringComparer.OrdinalIgnoreCase);

        var participants = await GetParticipantsAsync(gameId);
        Assert.Contains(participants.Main, item => item.UserId == player3.UserId);
        Assert.DoesNotContain(participants.Main, item => item.UserId == player4.UserId);
        Assert.Equal(player4.UserId, Assert.Single(participants.Waitlist).UserId);
    }

    [Fact]
    public async Task Waitlist_IsOrderedByReliabilityDescendingThenJoinTimeAscending()
    {
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var player4 = await PlayerAsync(4);
        var player5 = await PlayerAsync(5);
        var gameId = await CreateGameDirectAsync(maxPlayers: 1);
        await Fixture.WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(user => user.Id == player3.UserId)).Reliability = 80;
            (await db.Users.SingleAsync(user => user.Id == player4.UserId)).Reliability = 100;
            (await db.Users.SingleAsync(user => user.Id == player5.UserId)).Reliability = 100;
            await db.SaveChangesAsync();
        });

        using var main = await JoinAsync(gameId, player2.AccessToken);
        await AssertSuccessAsync(main, HttpStatusCode.Created);
        using var low = await JoinAsync(gameId, player3.AccessToken);
        await AssertSuccessAsync(low, HttpStatusCode.Created);
        await Task.Delay(40);
        using var highEarlier = await JoinAsync(gameId, player4.AccessToken);
        await AssertSuccessAsync(highEarlier, HttpStatusCode.Created);
        await Task.Delay(40);
        using var highLater = await JoinAsync(gameId, player5.AccessToken);
        await AssertSuccessAsync(highLater, HttpStatusCode.Created);

        var participants = await GetParticipantsAsync(gameId);
        Assert.Equal(new[] { player4.UserId, player5.UserId, player3.UserId },
            participants.Waitlist.OrderBy(item => item.QueuePosition ?? int.MaxValue)
                .Select(item => item.UserId).ToArray());
        Assert.Equal(new[] { 1, 2, 3 }, participants.Waitlist
            .OrderBy(item => item.QueuePosition ?? int.MaxValue)
            .Select(item => item.QueuePosition ?? -1).ToArray());
    }

    [Fact]
    public async Task Leave_NotParticipant_Returns404()
    {
        var player3 = await PlayerAsync(3);
        var gameId = await CreateGameDirectAsync();

        using var response = await LeaveAsync(gameId, player3.AccessToken, "не участвую");
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task Leave_Main_PromotesExactlyOneWaitlistUser_WithHistoryAndNotifications()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var player4 = await PlayerAsync(4);
        var player5 = await PlayerAsync(5);

        var gameId = await CreateGameDirectAsync(maxPlayers: 2, startUtc: DateTimeOffset.UtcNow.AddDays(2));
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main, joinedAt: DateTimeOffset.UtcNow.AddDays(-2));
        await AddParticipantDirectAsync(gameId, player5.UserId, ParticipantStatus.Main, joinedAt: DateTimeOffset.UtcNow.AddDays(-2));
        await AddParticipantDirectAsync(gameId, player3.UserId, ParticipantStatus.Waitlist, 1, DateTimeOffset.UtcNow.AddDays(-1));
        await AddParticipantDirectAsync(gameId, player4.UserId, ParticipantStatus.Waitlist, 2, DateTimeOffset.UtcNow.AddDays(-1));

        using var response = await LeaveAsync(gameId, player2.AccessToken, "Планы изменились");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var body = await TestJson.ReadRootAsync(response);
        Assert.Equal("Cancelled", body.Text("status"), StringComparer.OrdinalIgnoreCase);

        var participants = await GetParticipantsAsync(gameId);
        Assert.Equal(2, participants.MainCount);
        Assert.Equal(1, participants.WaitlistCount);
        Assert.Contains(participants.Main, item => item.UserId == player3.UserId);
        Assert.Contains(participants.Main, item => item.UserId == player5.UserId);
        Assert.DoesNotContain(participants.Main, item => item.UserId == player2.UserId);
        Assert.Equal(1, Assert.Single(participants.Waitlist).QueuePosition);

        var promotedNotifications = await NotificationsAsync(player3.UserId, NotificationType.PromotedFromWaitlist);
        Assert.Single(promotedNotifications);

        var rows = await ParticipantRowsAsync(gameId);
        Assert.Equal(ParticipantStatus.Cancelled, rows.Single(row => row.UserId == player2.UserId).Status);
        Assert.Equal(ParticipantStatus.Main, rows.Single(row => row.UserId == player3.UserId).Status);
        Assert.Null(rows.Single(row => row.UserId == player3.UserId).QueuePosition);

        var history = await Fixture.WithDbAsync(async db => await db.GameParticipantHistory.AsNoTracking()
            .Where(item => item.GameId == gameId)
            .ToListAsync());
        Assert.Contains(history, item => item.UserId == player2.UserId && item.ToStatus == ParticipantStatus.Cancelled);
        Assert.Contains(history, item => item.UserId == player3.UserId && item.ToStatus == ParticipantStatus.Main);

        var game = await GameRowAsync(gameId);
        Assert.Equal(GameStatus.Full, game.Status);
    }

    [Fact]
    public async Task Leave_AfterDeadline_Returns422_AndForceIsOrganizerOnly()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);

        // Start in one hour with a 3h cancellation deadline => the self-cancellation deadline already passed.
        var gameId = await CreateGameDirectAsync(maxPlayers: 3, startUtc: DateTimeOffset.UtcNow.AddHours(1));
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddParticipantDirectAsync(gameId, player3.UserId, ParticipantStatus.Waitlist, 1);
        await AddParticipantDirectAsync(gameId, organizer.UserId, ParticipantStatus.Main);

        using var blocked = await LeaveAsync(gameId, player2.AccessToken, "поздно");
        await AssertProblemAsync(blocked, HttpStatusCode.UnprocessableEntity, "CANCELLATION_DEADLINE_PASSED");

        using var forbiddenForce = await PostAsync($"/api/games/{gameId}/leave",
            new { reason = "хочу", force = true }, player2.AccessToken);
        await AssertProblemAsync(forbiddenForce, HttpStatusCode.Forbidden, "FORBIDDEN");

        using var forcedOrganizer = await PostAsync($"/api/games/{gameId}/leave",
            new { reason = "Организатор отменяет своё участие", force = true }, organizer.AccessToken);
        await AssertSuccessAsync(forcedOrganizer, HttpStatusCode.OK);

        // The organizer can still remove a participant after the deadline (with a reason).
        using var removed = await PostAsync($"/api/games/{gameId}/participants/{player2.UserId}/remove",
            new { reason = "Не пришёл, место нужно освободить" }, organizer.AccessToken);
        await AssertSuccessAsync(removed, HttpStatusCode.OK);
        var removedBody = await TestJson.ReadRootAsync(removed);
        Assert.Equal("removed", removedBody.Text("status"), StringComparer.OrdinalIgnoreCase);

        var participants = await GetParticipantsAsync(gameId);
        Assert.Contains(participants.Main, item => item.UserId == player3.UserId);
        Assert.DoesNotContain(participants.Main, item => item.UserId == player2.UserId);
    }

    [Fact]
    public async Task Join_AfterLeave_ReactivatesSingleParticipationRow()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(maxPlayers: 4, startUtc: DateTimeOffset.UtcNow.AddDays(2));

        using (var join = await JoinAsync(gameId, player2.AccessToken))
        {
            await AssertSuccessAsync(join, HttpStatusCode.Created);
        }

        using (var leave = await LeaveAsync(gameId, player2.AccessToken, "передумал"))
        {
            await AssertSuccessAsync(leave, HttpStatusCode.OK);
        }

        using var rejoin = await JoinAsync(gameId, player2.AccessToken);
        await AssertSuccessAsync(rejoin, HttpStatusCode.Created);

        var rows = await ParticipantRowsAsync(gameId);
        var row = Assert.Single(rows.Where(item => item.UserId == player2.UserId));
        Assert.Equal(ParticipantStatus.Main, row.Status);
        Assert.Null(row.LeftAt);
    }

    /// <summary>Acceptance criterion: 10 simultaneous joins for the last place => exactly one Main.</summary>
    [Fact]
    public async Task ConcurrentJoins_ForLastPlace_LeaveExactlyOneMainAndNineWaitlist()
    {
        var users = await CreateUsersDirectAsync(10);
        var gameId = await CreateGameDirectAsync(maxPlayers: 1, startUtc: DateTimeOffset.UtcNow.AddDays(2));

        var responses = await Task.WhenAll(users.Select(user => JoinAsync(gameId, user.AccessToken)));
        try
        {
            var bodies = new List<JsonElement>();
            foreach (var response in responses)
            {
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
                bodies.Add(await TestJson.ReadRootAsync(response));
            }

            var main = bodies.Count(body => string.Equals(body.Text("status"), "main",
                StringComparison.OrdinalIgnoreCase));
            var waitlist = bodies.Count(body => string.Equals(body.Text("status"), "waitlist",
                StringComparison.OrdinalIgnoreCase));

            Assert.Equal(1, main);
            Assert.Equal(9, waitlist);
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }

        var rows = await ParticipantRowsAsync(gameId);
        Assert.Equal(10, rows.Count);
        Assert.Single(rows.Where(row => row.Status == ParticipantStatus.Main));
        var waitlistRows = rows.Where(row => row.Status == ParticipantStatus.Waitlist)
            .OrderBy(row => row.QueuePosition)
            .ToList();
        Assert.Equal(9, waitlistRows.Count);
        Assert.Equal(Enumerable.Range(1, 9).ToArray(), waitlistRows.Select(row => row.QueuePosition!.Value).ToArray());
    }

    /// <summary>Two simultaneous main-list cancellations must both promote and never duplicate a Main place.</summary>
    [Fact]
    public async Task ConcurrentLeaves_KeepMainListWithinCapacity()
    {
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var player4 = await PlayerAsync(4);
        var player5 = await PlayerAsync(5);

        var gameId = await CreateGameDirectAsync(maxPlayers: 2, startUtc: DateTimeOffset.UtcNow.AddDays(2));
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main, joinedAt: DateTimeOffset.UtcNow.AddDays(-3));
        await AddParticipantDirectAsync(gameId, player3.UserId, ParticipantStatus.Main, joinedAt: DateTimeOffset.UtcNow.AddDays(-3));
        await AddParticipantDirectAsync(gameId, player4.UserId, ParticipantStatus.Waitlist, 1, DateTimeOffset.UtcNow.AddDays(-2));
        await AddParticipantDirectAsync(gameId, player5.UserId, ParticipantStatus.Waitlist, 2, DateTimeOffset.UtcNow.AddDays(-2));

        var responses = await Task.WhenAll(
            LeaveAsync(gameId, player2.AccessToken, "одновременная отмена"),
            LeaveAsync(gameId, player3.AccessToken, "одновременная отмена"));

        try
        {
            foreach (var response in responses)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }

        var rows = await ParticipantRowsAsync(gameId);
        var mainRows = rows.Where(row => row.Status == ParticipantStatus.Main).ToList();
        Assert.Equal(2, mainRows.Count);
        Assert.Equal(2, mainRows.Select(row => row.UserId).Distinct().Count());
        Assert.All(mainRows, row => Assert.Null(row.QueuePosition));
        Assert.DoesNotContain(rows, row => row.Status == ParticipantStatus.Waitlist);
        Assert.Equal(2, rows.Count(row => row.Status == ParticipantStatus.Cancelled));
        Assert.Contains(mainRows, row => row.UserId == player4.UserId);
        Assert.Contains(mainRows, row => row.UserId == player5.UserId);

        var promotedCount = await Fixture.WithDbAsync(async db => await db.GameParticipantHistory.AsNoTracking()
            .CountAsync(item => item.GameId == gameId && item.ToStatus == ParticipantStatus.Main));
        Assert.Equal(2, promotedCount);

        var game = await GameRowAsync(gameId);
        Assert.Equal(GameStatus.Full, game.Status);
    }

    // ---------- Уведомления организатору (ТЗ §16): запись и отмена участия ----------

    [Fact]
    public async Task Join_NotifiesOrganizer_WithGameLink()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(maxPlayers: 4, name: "Уведомление о записи");

        using var response = await JoinAsync(gameId, player2.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.Created);

        var notifications = await NotificationsAsync(organizer.UserId, NotificationType.ParticipantJoined);
        var notification = Assert.Single(notifications);
        Assert.Contains("Уведомление о записи", notification.Message);
        // Данные для перехода в карточку игры из колокольчика.
        Assert.NotNull(notification.DataJson);
        Assert.Contains(gameId.ToString(), notification.DataJson!);
        Assert.Contains(player2.UserId.ToString(), notification.DataJson!);
    }

    [Fact]
    public async Task WaitlistJoin_NotifiesOrganizer_AboutReserve()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var gameId = await CreateGameDirectAsync(maxPlayers: 1, name: "Уведомление о резерве");

        using var main = await JoinAsync(gameId, player2.AccessToken);
        await AssertSuccessAsync(main, HttpStatusCode.Created);

        using var waitlist = await JoinAsync(gameId, player3.AccessToken);
        await AssertSuccessAsync(waitlist, HttpStatusCode.Created);

        var notifications = await NotificationsAsync(organizer.UserId, NotificationType.ParticipantJoined);
        Assert.Equal(2, notifications.Count);
        Assert.Contains(notifications, item => item.Message.Contains("резерв"));
    }

    [Fact]
    public async Task Leave_NotifiesOrganizer_WithPromotedParticipant()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var gameId = await CreateGameDirectAsync(maxPlayers: 1, name: "Уведомление об отмене");

        using var main = await JoinAsync(gameId, player2.AccessToken);
        await AssertSuccessAsync(main, HttpStatusCode.Created);
        using var waitlist = await JoinAsync(gameId, player3.AccessToken);
        await AssertSuccessAsync(waitlist, HttpStatusCode.Created);

        using var leave = await LeaveAsync(gameId, player2.AccessToken);
        await AssertSuccessAsync(leave, HttpStatusCode.OK);

        var notifications = await NotificationsAsync(organizer.UserId, NotificationType.ParticipantLeft);
        var notification = Assert.Single(notifications);
        Assert.Contains("Уведомление об отмене", notification.Message);
        Assert.Contains("из резерва", notification.Message);
        Assert.NotNull(notification.DataJson);
        Assert.Contains(gameId.ToString(), notification.DataJson!);

        // Участнику, отменившему запись, уведомление об отмене не дублируется.
        Assert.Empty(await NotificationsAsync(player2.UserId, NotificationType.ParticipantLeft));
    }
}
