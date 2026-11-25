using System.Net;
using System.Text.Json;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Admin;

/// <summary>
/// Admin operations section (ТЗ §18, docs/API.md §Админ-панель): dashboard, games, templates,
/// subscriptions, plans, settings, statistics, audit. Role policy and AuditLog are asserted explicitly.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AdminOpsEndpointsTests : ApiTestBase
{
    public AdminOpsEndpointsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    // ---------------------------------------------------------------- dashboard & stats

    [Fact]
    public async Task Dashboard_ReturnsKpisAndThirtyDayTrends()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);

        var dashboard = await SendAndReadAsync(HttpMethod.Get, "/api/admin/dashboard", null,
            moderator.AccessToken);

        var kpis = dashboard.Element("kpis");
        Assert.True(kpis.IntOr("totalUsers", 0) >= 8);
        Assert.True(kpis.IntOr("activeUsers", 0) >= 8);
        Assert.True(kpis.IntOr("upcomingGames", 0) >= 2);
        Assert.True(kpis.IntOr("activeSubscriptions", 0) >= 1);

        var trends = dashboard.Element("trends").EnumerateArray().ToArray();
        Assert.Equal(30, trends.Length);
        Assert.All(trends, point => Assert.False(string.IsNullOrWhiteSpace(point.Text("date"))));
    }

    [Fact]
    public async Task Dashboard_RequiresModerator()
    {
        var player = await IssueSessionAsync(TestDataSeeder.PlayerEmail);

        using var response = await GetAsync("/api/admin/dashboard", player.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Stats_SupportsDayAndWeekGrouping_AndValidatesRange()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var from = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-13));
        var to = DateOnly.FromDateTime(DateTime.UtcNow);

        var daily = await SendAndReadAsync(HttpMethod.Get,
            $"/api/admin/stats?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&groupBy=day", null,
            moderator.AccessToken);
        Assert.Equal("day", daily.Text("groupBy"));
        Assert.Equal(14, daily.Element("points").EnumerateArray().Count());
        Assert.True(daily.Element("totals").IntOr("newUsers", -1) >= 0);

        var weekly = await SendAndReadAsync(HttpMethod.Get,
            $"/api/admin/stats?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&groupBy=week", null,
            moderator.AccessToken);
        Assert.True(weekly.Element("points").EnumerateArray().Count() <= 4);

        using var invalidGroupBy = await GetAsync(
            $"/api/admin/stats?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&groupBy=month", moderator.AccessToken);
        await AssertProblemAsync(invalidGroupBy, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        using var invertedRange = await GetAsync(
            $"/api/admin/stats?from={to:yyyy-MM-dd}&to={from:yyyy-MM-dd}", moderator.AccessToken);
        await AssertProblemAsync(invertedRange, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    // ---------------------------------------------------------------- games & templates

    [Fact]
    public async Task AdminGames_ListDetailAndModeratorCancellation()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        var list = await SendAndReadAsync(HttpMethod.Get,
            "/api/admin/games?status=Open&search=Демо&page=1&pageSize=10", null, moderator.AccessToken);
        Assert.Contains(list.Element("items").EnumerateArray(), item => item.GuidId("id") == gameId);

        var detail = await SendAndReadAsync(HttpMethod.Get, $"/api/admin/games/{gameId}", null,
            moderator.AccessToken);
        Assert.Equal(TestDataSeeder.DemoOpenGameName, detail.Text("name"));
        Assert.True(detail.IntOr("occupiedPlaces", -1) >= 1);
        Assert.Equal(JsonValueKind.Array, detail.Element("participants").ValueKind);

        using var cancelled = await PostAsync($"/api/admin/games/{gameId}/cancel", new
        {
            reason = "Нарушение правил проведения игры"
        }, moderator.AccessToken);
        await AssertSuccessAsync(cancelled, HttpStatusCode.OK);
        Assert.Equal("Cancelled", (await TestJson.ReadRootAsync(cancelled)).Text("status"));

        await Fixture.WithDbAsync(async db =>
        {
            var game = await db.Games.SingleAsync(item => item.Id == gameId);
            Assert.Equal(GameStatus.Cancelled, game.Status);
            Assert.Equal(moderator.UserId, game.CancelledByUserId);
            Assert.True(await db.AuditLogs.AnyAsync(log =>
                log.Action == "game.cancel" && log.EntityId == gameId));
        });

        using var twice = await PostAsync($"/api/admin/games/{gameId}/cancel", new { reason = "Повторно" },
            moderator.AccessToken);
        await AssertProblemAsync(twice, HttpStatusCode.Conflict, "CONFLICT");
    }

    [Fact]
    public async Task AdminGames_RequiresModerator()
    {
        var player = await IssueSessionAsync(TestDataSeeder.PlayerEmail);

        using var response = await GetAsync("/api/admin/games", player.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminTemplates_ListIsPaged()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);

        var templates = await SendAndReadAsync(HttpMethod.Get, "/api/admin/game-templates?page=1&pageSize=10",
            null, moderator.AccessToken);
        Assert.Equal(0, templates.IntOr("totalCount", -1));
        Assert.Equal(JsonValueKind.Array, templates.Element("items").ValueKind);
    }

    [Fact]
    public async Task AdminSubscriptions_ListContainsDemoPremium()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.PlayerEmail);

        var subscriptions = await SendAndReadAsync(HttpMethod.Get,
            $"/api/admin/subscriptions?userId={playerId}&page=1&pageSize=10", null, moderator.AccessToken);

        var item = subscriptions.Element("items").EnumerateArray().Single();
        Assert.Equal("Active", item.Text("status"));
        Assert.Equal(TestDataSeeder.PremiumPlanCode, item.Text("planName")?.ToLowerInvariant());
    }

    // ---------------------------------------------------------------- plans

    [Fact]
    public async Task Plans_Crud_AndEntitlements()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);

        var plans = await SendAndReadAsync(HttpMethod.Get, "/api/admin/plans", null, admin.AccessToken);
        var planList = plans.EnumerateArray().ToArray();
        Assert.Contains(planList, plan => plan.Text("code") == TestDataSeeder.PremiumPlanCode);
        Assert.Contains(planList, plan => plan.Text("code") == "free");

        using var created = await PostAsync("/api/admin/plans", new
        {
            code = "vip",
            name = "VIP",
            description = "Максимальный набор возможностей",
            priceAmount = 999.50m,
            currency = "RUB",
            billingPeriod = "Month",
            isActive = true,
            sortOrder = 5
        }, admin.AccessToken);
        await AssertSuccessAsync(created, HttpStatusCode.Created);
        var planId = (await TestJson.ReadRootAsync(created)).GuidId("id");

        using var entitlements = await PutAsync($"/api/admin/plans/{planId}/entitlements", new
        {
            entitlements = new object[]
            {
                new { code = "CREATE_GAME", limitValue = 10, periodDays = 30 },
                new { code = "ADVANCED_STATISTICS" }
            }
        }, admin.AccessToken);
        await AssertSuccessAsync(entitlements, HttpStatusCode.OK);
        var planWithEntitlements = await TestJson.ReadRootAsync(entitlements);
        Assert.Equal(2, planWithEntitlements.Element("entitlements").EnumerateArray().Count());

        using var updated = await PutAsync($"/api/admin/plans/{planId}", new
        {
            name = "VIP Plus",
            priceAmount = 1299m,
            isActive = false
        }, admin.AccessToken);
        await AssertSuccessAsync(updated, HttpStatusCode.OK);
        var updatedPlan = await TestJson.ReadRootAsync(updated);
        Assert.Equal("VIP Plus", updatedPlan.Text("name"));
        Assert.False(updatedPlan.BoolOr("isActive", true));

        await Fixture.WithDbAsync(async db => Assert.True(await db.AuditLogs.AnyAsync(log =>
            log.EntityType == "SubscriptionPlan" && log.EntityId == planId)));
    }

    [Fact]
    public async Task PlanDeletion_IsRefusedWhileActiveSubscriptionsExist()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var premiumPlanId = await Fixture.WithDbAsync(async db => await db.SubscriptionPlans
            .Where(plan => plan.Code == TestDataSeeder.PremiumPlanCode)
            .Select(plan => plan.Id)
            .SingleAsync());

        using var refused = await DeleteAsync($"/api/admin/plans/{premiumPlanId}", admin.AccessToken);
        await AssertProblemAsync(refused, HttpStatusCode.Conflict, "CONFLICT");

        var freePlanId = await Fixture.WithDbAsync(async db => await db.SubscriptionPlans
            .Where(plan => plan.Code == "free").Select(plan => plan.Id).SingleAsync());
        using var deactivated = await DeleteAsync($"/api/admin/plans/{freePlanId}", admin.AccessToken);
        await AssertSuccessAsync(deactivated, HttpStatusCode.NoContent);

        var plans = await SendAndReadAsync(HttpMethod.Get, "/api/admin/plans", null, admin.AccessToken);
        var freePlan = plans.EnumerateArray().Single(plan => plan.GuidId("id") == freePlanId);
        Assert.False(freePlan.BoolOr("isActive", true));
    }

    [Fact]
    public async Task Plans_WriteRequiresAdministrator()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);

        using var create = await PostAsync("/api/admin/plans", new { code = "hacker", name = "Hack" },
            moderator.AccessToken);
        await AssertProblemAsync(create, HttpStatusCode.Forbidden);

        var plans = await SendAndReadAsync(HttpMethod.Get, "/api/admin/plans", null, moderator.AccessToken);
        Assert.NotEmpty(plans.EnumerateArray());
    }

    [Fact]
    public async Task CreatePlan_WithDuplicateCode_Returns409()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);

        using var response = await PostAsync("/api/admin/plans", new
        {
            code = TestDataSeeder.PremiumPlanCode,
            name = "Дубликат"
        }, admin.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "CONFLICT");
    }

    // ---------------------------------------------------------------- settings

    [Fact]
    public async Task Settings_GetAndValidatedPut()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);

        var settings = await SendAndReadAsync(HttpMethod.Get, "/api/admin/settings", null, admin.AccessToken);
        var keys = settings.Element("settings").EnumerateArray().Select(item => item.Text("key")).ToArray();
        Assert.Contains("games.default_max_players", keys);
        Assert.Contains("notifications.push_enabled", keys);

        using var updated = await PutAsync("/api/admin/settings", new
        {
            settings = new object[]
            {
                new { key = "games.default_max_players", value = "16" },
                new { key = "notifications.push_enabled", value = "false" }
            }
        }, admin.AccessToken);
        await AssertSuccessAsync(updated, HttpStatusCode.OK);
        var updatedSettings = await TestJson.ReadRootAsync(updated);
        var maxPlayers = updatedSettings.Element("settings").EnumerateArray()
            .Single(item => item.Text("key") == "games.default_max_players");
        Assert.Equal("16", maxPlayers.Text("value"));
        Assert.Equal("Integer", maxPlayers.Text("valueType"));

        using var invalidInteger = await PutAsync("/api/admin/settings", new
        {
            settings = new object[] { new { key = "games.default_max_players", value = "999" } }
        }, admin.AccessToken);
        await AssertProblemAsync(invalidInteger, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        using var unknownKey = await PutAsync("/api/admin/settings", new
        {
            settings = new object[] { new { key = "hacker.enabled", value = "true" } }
        }, admin.AccessToken);
        await AssertProblemAsync(unknownKey, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        await Fixture.WithDbAsync(async db => Assert.True(await db.AuditLogs.AnyAsync(log =>
            log.Action == "settings.update")));
    }

    [Fact]
    public async Task Settings_RequireAdministrator()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);

        using var response = await GetAsync("/api/admin/settings", moderator.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden);
    }

    // ---------------------------------------------------------------- audit & moderation actions

    [Fact]
    public async Task AuditLog_ListsFilteredEntries()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        using var cancel = await PostAsync($"/api/admin/games/{gameId}/cancel", new { reason = "Аудит-тест" },
            admin.AccessToken);
        await AssertSuccessAsync(cancel, HttpStatusCode.OK);

        var audit = await SendAndReadAsync(HttpMethod.Get,
            "/api/admin/audit?entityType=Game&action=game.cancel&page=1&pageSize=10", null,
            admin.AccessToken);
        var entries = audit.Element("items").EnumerateArray().ToArray();
        Assert.NotEmpty(entries);
        Assert.All(entries, entry => Assert.Equal("Game", entry.Text("entityType")));
        Assert.Contains(entries, entry => entry.GuidId("actorUserId") == admin.UserId);
    }

    [Fact]
    public async Task ModerationActions_ListAppliedSanctions()
    {
        var reporter = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var targetId = await GetUserIdAsync(TestDataSeeder.Player3Email);

        using (var complaint = await PostAsync("/api/complaints", new
               {
                   targetType = "User",
                   targetUserId = targetId,
                   category = "AggressiveBehavior",
                   description = "Агрессивное поведение на игре."
               }, reporter.AccessToken))
        {
            await AssertSuccessAsync(complaint, HttpStatusCode.Created);
            var complaintId = (await TestJson.ReadRootAsync(complaint)).GuidId("id");

            var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
            using var resolved = await PutAsync($"/api/admin/complaints/{complaintId}", new
            {
                status = "Resolved",
                resolution = "Warning",
                resolutionNote = "Предупреждение"
            }, moderator.AccessToken);
            await AssertSuccessAsync(resolved, HttpStatusCode.OK);
        }

        var actions = await SendAndReadAsync(HttpMethod.Get,
            $"/api/admin/moderation-actions?userId={targetId}&page=1&pageSize=10", null,
            accessToken: (await IssueSessionAsync(TestDataSeeder.ModeratorEmail)).AccessToken);
        var item = actions.Element("items").EnumerateArray().Single();
        Assert.Equal("Warning", item.Text("type"));
        Assert.Equal(targetId, item.GuidId("userId"));
    }
}
