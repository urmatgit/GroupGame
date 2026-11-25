using System.Net;
using System.Text.Json;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Complaints;

/// <summary>
/// Complaints and moderation (ТЗ §14, BUSINESS_RULES R32–R35): reporter flow, moderation queue,
/// sanctions (ModerationAction + account status), game cancellation, AuditLog and side notifications.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ComplaintsEndpointsTests : ApiTestBase
{
    public ComplaintsEndpointsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task CreateComplaint_OnUser_AppearsInMyReports()
    {
        var reporter = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var targetId = await GetUserIdAsync(TestDataSeeder.Player3Email);

        using var created = await PostAsync("/api/complaints", new
        {
            targetType = "User",
            targetUserId = targetId,
            category = "Insult",
            description = "Оскорблял других участников игры в чате."
        }, reporter.AccessToken);
        await AssertSuccessAsync(created, HttpStatusCode.Created);
        var complaint = await TestJson.ReadRootAsync(created);
        Assert.Equal("New", complaint.Text("status"));
        Assert.Equal("None", complaint.Text("resolution"));
        Assert.Equal(reporter.UserId, complaint.GuidId("reporterUserId"));

        var reports = await SendAndReadAsync(HttpMethod.Get, "/api/my-reports", null, reporter.AccessToken);
        Assert.Contains(reports.Element("items").EnumerateArray(),
            item => item.GuidId("id") == complaint.GuidId("id"));
    }

    [Fact]
    public async Task CreateComplaint_OnGame_Works_ButNotOnOwnGame()
    {
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        using var created = await PostAsync("/api/complaints", new
        {
            targetType = "Game",
            targetGameId = gameId,
            category = "Other",
            description = "Игра не соответствует заявленному описанию."
        }, player.AccessToken);
        await AssertSuccessAsync(created, HttpStatusCode.Created);

        var organizer = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        using var own = await PostAsync("/api/complaints", new
        {
            targetType = "Game",
            targetGameId = gameId,
            category = "Other",
            description = "Пожаловаться на свою же игру нельзя."
        }, organizer.AccessToken);
        await AssertProblemAsync(own, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task CreateComplaint_Validation_AndDuplicates()
    {
        var reporter = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var targetId = await GetUserIdAsync(TestDataSeeder.Player3Email);

        using var self = await PostAsync("/api/complaints", new
        {
            targetType = "User",
            targetUserId = reporter.UserId,
            category = "Other",
            description = "Нельзя пожаловаться на самого себя."
        }, reporter.AccessToken);
        await AssertProblemAsync(self, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        using var emptyDescription = await PostAsync("/api/complaints", new
        {
            targetType = "User",
            targetUserId = targetId,
            category = "Other",
            description = "коротк"
        }, reporter.AccessToken);
        await AssertProblemAsync(emptyDescription, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        var body = new
        {
            targetType = "User",
            targetUserId = targetId,
            category = "AggressiveBehavior",
            description = "Агрессивное поведение на площадке, оскорбления."
        };
        using var first = await PostAsync("/api/complaints", body, reporter.AccessToken);
        await AssertSuccessAsync(first, HttpStatusCode.Created);

        using var duplicate = await PostAsync("/api/complaints", body, reporter.AccessToken);
        await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, "CONFLICT");
    }

    [Fact]
    public async Task AdminQueue_And_Detail_ProvideContext()
    {
        var reporter = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var targetId = await GetUserIdAsync(TestDataSeeder.Player3Email);
        await CreateUserComplaintAsync(reporter.AccessToken, targetId, "Fraud", "Мошенничество при оплате игры.");

        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var queue = await SendAndReadAsync(HttpMethod.Get, "/api/admin/complaints?status=New&page=1&pageSize=10",
            null, moderator.AccessToken);
        var item = queue.Element("items").EnumerateArray().Single();
        Assert.Equal("Fraud", item.Text("category"));

        var detail = await SendAndReadAsync(HttpMethod.Get, $"/api/admin/complaints/{item.GuidId("id")}", null,
            moderator.AccessToken);
        Assert.Equal(targetId, detail.Element("complaint").GuidId("targetUserId"));
        Assert.StartsWith("Иван", detail.Element("targetUser").Text("displayName"));
        Assert.Equal(0, detail.Element("targetStats").IntOr("resolved", -1));
        Assert.Equal(JsonValueKind.Array, detail.Element("targetModerationActions").ValueKind);
    }

    [Fact]
    public async Task ResolveWithWarning_CreatesModerationAction_NotifiesAndAudits()
    {
        var reporter = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var targetId = await GetUserIdAsync(TestDataSeeder.Player3Email);
        var complaintId = await CreateUserComplaintAsync(reporter.AccessToken, targetId, "Insult",
            "Оскорбления в адрес участников.");
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);

        using var resolved = await PutAsync($"/api/admin/complaints/{complaintId}", new
        {
            status = "Resolved",
            resolution = "Warning",
            resolutionNote = "Первое предупреждение"
        }, moderator.AccessToken);
        await AssertSuccessAsync(resolved, HttpStatusCode.OK);
        var dto = await TestJson.ReadRootAsync(resolved);
        Assert.Equal("Resolved", dto.Element("complaint").Text("status"));
        Assert.Equal("Warning", dto.Element("complaint").Text("resolution"));

        await Fixture.WithDbAsync(async db =>
        {
            var action = await db.ModerationActions.SingleAsync(item => item.UserId == targetId);
            Assert.Equal(ModerationActionType.Warning, action.Type);
            Assert.Equal(complaintId, action.ComplaintId);
            Assert.True(action.IsActive);

            // Warning must not lock the account.
            var target = await db.Users.SingleAsync(item => item.Id == targetId);
            Assert.Equal(AccountStatus.Active, target.Status);

            Assert.True(await db.AuditLogs.AnyAsync(log =>
                log.Action == "complaint.resolve" && log.EntityId == complaintId));

            var notifications = await db.Notifications
                .Where(item => item.UserId == targetId || item.UserId == reporter.UserId)
                .ToListAsync();
            Assert.Contains(notifications, item => item.Type == NotificationType.ModerationAction
                                                  && item.UserId == targetId);
            Assert.Contains(notifications, item => item.Type == NotificationType.ComplaintResolved
                                                  && item.UserId == reporter.UserId);
        });

        // Closed complaints are immutable.
        using var second = await PutAsync($"/api/admin/complaints/{complaintId}", new
        {
            status = "Rejected",
            resolution = "None"
        }, moderator.AccessToken);
        await AssertProblemAsync(second, HttpStatusCode.Conflict, "CONFLICT");
    }

    [Fact]
    public async Task TemporaryBlock_SuspendsAccountWithEndDate()
    {
        var reporter = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var targetId = await GetUserIdAsync(TestDataSeeder.Player4Email);
        var complaintId = await CreateUserComplaintAsync(reporter.AccessToken, targetId, "NoShow",
            "Повторная неявка на игру без предупреждения.");
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);

        using var resolved = await PutAsync($"/api/admin/complaints/{complaintId}", new
        {
            status = "Resolved",
            resolution = "TemporaryBlock",
            resolutionNote = "Блокировка на 10 дней",
            blockDurationDays = 10
        }, moderator.AccessToken);
        await AssertSuccessAsync(resolved, HttpStatusCode.OK);

        await Fixture.WithDbAsync(async db =>
        {
            var action = await db.ModerationActions.SingleAsync(item => item.UserId == targetId);
            Assert.Equal(ModerationActionType.TemporaryBlock, action.Type);
            Assert.NotNull(action.EndsAt);
            Assert.InRange(action.EndsAt!.Value, DateTimeOffset.UtcNow.AddDays(9), DateTimeOffset.UtcNow.AddDays(11));

            var target = await db.Users.SingleAsync(item => item.Id == targetId);
            Assert.Equal(AccountStatus.Suspended, target.Status);
        });
    }

    [Fact]
    public async Task PermanentBlock_RequiresAdministrator()
    {
        var reporter = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var targetId = await GetUserIdAsync(TestDataSeeder.Player5Email);
        var complaintId = await CreateUserComplaintAsync(reporter.AccessToken, targetId, "Fraud",
            "Мошенничество с оплатой участия.");
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);

        using var forbidden = await PutAsync($"/api/admin/complaints/{complaintId}", new
        {
            status = "Resolved",
            resolution = "PermanentBlock",
            resolutionNote = "Постоянная блокировка"
        }, moderator.AccessToken);
        await AssertProblemAsync(forbidden, HttpStatusCode.Forbidden, "FORBIDDEN");

        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        using var resolved = await PutAsync($"/api/admin/complaints/{complaintId}", new
        {
            status = "Resolved",
            resolution = "PermanentBlock",
            resolutionNote = "Постоянная блокировка"
        }, admin.AccessToken);
        await AssertSuccessAsync(resolved, HttpStatusCode.OK);

        await Fixture.WithDbAsync(async db =>
        {
            Assert.Equal(AccountStatus.Blocked, (await db.Users.SingleAsync(item => item.Id == targetId)).Status);
            Assert.Equal(ModerationActionType.PermanentBlock,
                (await db.ModerationActions.SingleAsync(item => item.UserId == targetId)).Type);
        });
    }

    [Fact]
    public async Task GameCancelledResolution_CancelsGameAndNotifiesParticipants()
    {
        var reporter = await IssueSessionAsync(TestDataSeeder.Player3Email);
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);
        var complaintId = await CreateGameComplaintAsync(reporter.AccessToken, gameId,
            "Игра не соответствует заявленным условиям.");
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);

        using var resolved = await PutAsync($"/api/admin/complaints/{complaintId}", new
        {
            status = "Resolved",
            resolution = "GameCancelled",
            resolutionNote = "Нарушение правил проведения игры"
        }, moderator.AccessToken);
        await AssertSuccessAsync(resolved, HttpStatusCode.OK);

        await Fixture.WithDbAsync(async db =>
        {
            var game = await db.Games.SingleAsync(item => item.Id == gameId);
            Assert.Equal(GameStatus.Cancelled, game.Status);
            Assert.Equal("Нарушение правил проведения игры", game.CancelReason);
            Assert.Contains(await db.GameHistory.Where(item => item.GameId == gameId).ToListAsync(),
                history => history.ChangeType == GameChangeType.Cancelled);

            var participantIds = await db.GameParticipants
                .Where(item => item.GameId == gameId).Select(item => item.UserId).ToListAsync();
            Assert.NotEmpty(participantIds);
            Assert.True(await db.Notifications.AnyAsync(notification =>
                notification.Type == NotificationType.GameCancelled
                && participantIds.Contains(notification.UserId)));
        });
    }

    [Fact]
    public async Task RejectedComplaint_HasNoSanction()
    {
        var reporter = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var targetId = await GetUserIdAsync(TestDataSeeder.Player3Email);
        var complaintId = await CreateUserComplaintAsync(reporter.AccessToken, targetId, "Other",
            "Жалоба без подтверждения.");
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);

        using var rejected = await PutAsync($"/api/admin/complaints/{complaintId}", new
        {
            status = "Rejected",
            resolution = "None",
            resolutionNote = "Нарушений не найдено"
        }, moderator.AccessToken);
        await AssertSuccessAsync(rejected, HttpStatusCode.OK);

        await Fixture.WithDbAsync(async db =>
        {
            Assert.False(await db.ModerationActions.AnyAsync(action => action.UserId == targetId));
            var complaint = await db.Complaints.SingleAsync(item => item.Id == complaintId);
            Assert.Equal(ComplaintStatus.Rejected, complaint.Status);
            Assert.NotNull(complaint.ResolvedAt);
        });
    }

    [Fact]
    public async Task ModerationEndpoints_RequireModerator()
    {
        var player = await IssueSessionAsync(TestDataSeeder.PlayerEmail);

        using var queue = await GetAsync("/api/admin/complaints", player.AccessToken);
        await AssertProblemAsync(queue, HttpStatusCode.Forbidden);

        using var detail = await GetAsync($"/api/admin/complaints/{Guid.NewGuid()}", player.AccessToken);
        await AssertProblemAsync(detail, HttpStatusCode.Forbidden);
    }

    private async Task<Guid> CreateUserComplaintAsync(string accessToken, Guid targetUserId, string category,
        string description)
    {
        using var response = await PostAsync("/api/complaints", new
        {
            targetType = "User",
            targetUserId,
            category,
            description
        }, accessToken);
        await AssertSuccessAsync(response, HttpStatusCode.Created);
        return (await TestJson.ReadRootAsync(response)).GuidId("id");
    }

    private async Task<Guid> CreateGameComplaintAsync(string accessToken, Guid gameId, string description)
    {
        using var response = await PostAsync("/api/complaints", new
        {
            targetType = "Game",
            targetGameId = gameId,
            category = "Fraud",
            description
        }, accessToken);
        await AssertSuccessAsync(response, HttpStatusCode.Created);
        return (await TestJson.ReadRootAsync(response)).GuidId("id");
    }
}

/// <summary>Personal blacklist CRUD (ТЗ §14): self-block forbidden, duplicates rejected, owner-scoped.</summary>
[Collection(TestDatabase.Collection)]
public sealed class BlacklistEndpointsTests : ApiTestBase
{
    public BlacklistEndpointsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task AddListAndRemoveBlacklistEntry()
    {
        var owner = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var blockedId = await GetUserIdAsync(TestDataSeeder.Player3Email);

        using var created = await PostAsync("/api/blacklist", new
        {
            blockedUserId = blockedId,
            reason = "Не пришёл на игру дважды"
        }, owner.AccessToken);
        await AssertSuccessAsync(created, HttpStatusCode.Created);
        var entry = await TestJson.ReadRootAsync(created);
        Assert.Equal(blockedId, entry.GuidId("blockedUserId"));
        Assert.False(string.IsNullOrWhiteSpace(entry.Text("blockedUserDisplayName")));

        var list = await SendAndReadAsync(HttpMethod.Get, "/api/blacklist", null, owner.AccessToken);
        Assert.Single(list.EnumerateArray());

        using var removed = await DeleteAsync($"/api/blacklist/{entry.GuidId("id")}", owner.AccessToken);
        await AssertSuccessAsync(removed, HttpStatusCode.NoContent);

        var after = await SendAndReadAsync(HttpMethod.Get, "/api/blacklist", null, owner.AccessToken);
        Assert.Empty(after.EnumerateArray());
    }

    [Fact]
    public async Task Blacklist_RejectsSelfAndDuplicates()
    {
        var owner = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var blockedId = await GetUserIdAsync(TestDataSeeder.Player4Email);

        using var self = await PostAsync("/api/blacklist", new { blockedUserId = owner.UserId },
            owner.AccessToken);
        await AssertProblemAsync(self, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        using var first = await PostAsync("/api/blacklist", new { blockedUserId = blockedId },
            owner.AccessToken);
        await AssertSuccessAsync(first, HttpStatusCode.Created);

        using var duplicate = await PostAsync("/api/blacklist", new { blockedUserId = blockedId },
            owner.AccessToken);
        await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, "CONFLICT");

        using var unknownUser = await PostAsync("/api/blacklist", new { blockedUserId = Guid.NewGuid() },
            owner.AccessToken);
        await AssertProblemAsync(unknownUser, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task Blacklist_IsOwnerScoped_AndRequiresAuthentication()
    {
        var owner = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var other = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var blockedId = await GetUserIdAsync(TestDataSeeder.Player5Email);

        using var created = await PostAsync("/api/blacklist", new { blockedUserId = blockedId },
            owner.AccessToken);
        await AssertSuccessAsync(created, HttpStatusCode.Created);
        var entryId = (await TestJson.ReadRootAsync(created)).GuidId("id");

        var otherList = await SendAndReadAsync(HttpMethod.Get, "/api/blacklist", null, other.AccessToken);
        Assert.Empty(otherList.EnumerateArray());

        using var foreignDelete = await DeleteAsync($"/api/blacklist/{entryId}", other.AccessToken);
        await AssertProblemAsync(foreignDelete, HttpStatusCode.NotFound, "NOT_FOUND");

        using var anonymous = await GetAsync("/api/blacklist");
        await AssertProblemAsync(anonymous, HttpStatusCode.Unauthorized);
    }
}
