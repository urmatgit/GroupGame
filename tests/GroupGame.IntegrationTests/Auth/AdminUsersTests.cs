using System.Net;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;
using GroupGame.Infrastructure.Persistence;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Auth;

/// <summary>
/// Admin/moderation user management (docs/API.md «Админ-панель»): filtered list, user card, account
/// status and role changes restricted to Administrator, every mutation audited.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AdminUsersTests : ApiTestBase
{
    public AdminUsersTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    // ------------------------------------------------------------------------ list

    [Fact]
    public async Task List_AsModerator_ReturnsPagedUsersWithRoles()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        using var client = CreateApiClient(moderator.AccessToken);

        using var response = await client.GetAsync("/api/admin/users?page=1&pageSize=5");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var page = await TestJson.ReadRootAsync(response);

        Assert.Equal(1, page.IntOr("page", 0));
        Assert.Equal(5, page.IntOr("pageSize", 0));
        Assert.True(page.IntOr("totalCount", 0) >= 8);
        Assert.Equal(5, page.Element("items").GetArrayLength());
        Assert.All(page.Element("items").EnumerateArray(),
            item => Assert.True(item.Element("roles").GetArrayLength() >= 1));
    }

    [Fact]
    public async Task List_IncludesCityGamesAndAttendanceFromUserCard()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        using var client = CreateApiClient(moderator.AccessToken);

        using var response = await client.GetAsync("/api/admin/users?search=player2&page=1&pageSize=20");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var page = await TestJson.ReadRootAsync(response);
        var player = page.Element("items").EnumerateArray()
            .Single(item => item.Text("email") == TestDataSeeder.Player2Email);
        Assert.Equal(TestDataSeeder.MoscowCityName, player.Text("cityName"));
        Assert.Equal(1, player.IntOr("gamesPlayed", 0));
        Assert.Equal(1.0, player.GetProperty("attendanceRate").GetDouble());
        Assert.Equal(0, player.IntOr("noShowCount", -1));
    }

    [Fact]
    public async Task List_IncludesActiveSubscriptionPlanAndTerm()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        using var client = CreateApiClient(moderator.AccessToken);

        using var response = await client.GetAsync("/api/admin/users?search=player1&page=1&pageSize=20");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var page = await TestJson.ReadRootAsync(response);

        var player = page.Element("items").EnumerateArray()
            .Single(item => item.Text("email") == TestDataSeeder.PlayerEmail);
        Assert.Equal(TestDataSeeder.PremiumPlanCode, player.Text("planCode"));

        var subscription = player.GetProperty("subscription");
        Assert.Equal("Premium", subscription.Text("planName"));
        Assert.Equal("Active", subscription.Text("status"));
        Assert.False(string.IsNullOrWhiteSpace(subscription.Text("currentPeriodEnd")));
        Assert.False(string.IsNullOrWhiteSpace(subscription.Text("currentPeriodStart")));
    }

    [Fact]
    public async Task List_AsRegularUser_ReturnsForbidden()
    {
        var player = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        using var client = CreateApiClient(player.AccessToken);

        using var response = await client.GetAsync("/api/admin/users");

        await AssertProblemAsync(response, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_FiltersByRoleSearchAndStatus()
    {
        var administrator = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        using var client = CreateApiClient(administrator.AccessToken);

        using var byRole = await client.GetAsync("/api/admin/users?role=Administrator&page=1&pageSize=20");
        var rolePage = await TestJson.ReadRootAsync(byRole);
        Assert.Equal(1, rolePage.IntOr("totalCount", 0));

        using var bySearch = await client.GetAsync("/api/admin/users?search=player1&page=1&pageSize=20");
        var searchPage = await TestJson.ReadRootAsync(bySearch);
        Assert.True(searchPage.IntOr("totalCount", 0) >= 1);
        Assert.Contains(searchPage.Element("items").EnumerateArray(),
            item => item.Text("email") == TestDataSeeder.PlayerEmail);

        using var blocked = await client.GetAsync("/api/admin/users?status=Blocked&page=1&pageSize=20");
        var blockedPage = await TestJson.ReadRootAsync(blocked);
        Assert.Equal(0, blockedPage.IntOr("totalCount", 0));
    }

    // --------------------------------------------------------------------- details

    [Fact]
    public async Task Details_ReturnsCardWithSubscriptionAndStats()
    {
        var administrator = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.PlayerEmail);
        using var client = CreateApiClient(administrator.AccessToken);

        using var response = await client.GetAsync($"/api/admin/users/{playerId}");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var card = await TestJson.ReadRootAsync(response);

        Assert.Equal(TestDataSeeder.PlayerEmail, card.Text("email"));
        Assert.Equal("Active", card.Text("accountStatus"));
        Assert.Equal(TestDataSeeder.PremiumPlanCode, card.Element("subscription").Text("planCode"));
        Assert.True(card.Element("stats").ValueKind == System.Text.Json.JsonValueKind.Object);
        Assert.True(card.Element("stats").IntOr("gamesOrganized", 0) >= 3);
        Assert.True(card.Element("sports").GetArrayLength() >= 1);
    }

    [Fact]
    public async Task Details_UnknownUser_ReturnsNotFound()
    {
        var administrator = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        using var client = CreateApiClient(administrator.AccessToken);

        using var response = await client.GetAsync($"/api/admin/users/{Guid.NewGuid()}");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    // ---------------------------------------------------------------- status change

    [Fact]
    public async Task ChangeStatus_BlocksUserRevokesSessionsAndWritesAudit()
    {
        var administrator = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.Player2Email);
        using var client = CreateApiClient(administrator.AccessToken);

        using var response = await client.PutAsync($"/api/admin/users/{playerId}/status",
            TestJson.Body(new { status = "Blocked", reason = "Нарушение правил" }));
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var updated = await TestJson.ReadRootAsync(response);
        Assert.Equal("Blocked", updated.Text("accountStatus"));

        // A blocked account cannot log in.
        using var login = await PostAsync("/api/auth/login",
            new { email = TestDataSeeder.Player2Email, password = TestDataSeeder.PlayerPassword });
        await AssertProblemAsync(login, HttpStatusCode.Forbidden, "ACCOUNT_NOT_ACTIVE");

        var audited = await Fixture.WithDbAsync(async db => await db.AuditLogs
            .AnyAsync(log => log.Action == "admin.user.status_changed" && log.EntityId == playerId));
        Assert.True(audited);
    }

    [Fact]
    public async Task ChangeStatus_RestoresUser()
    {
        var administrator = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.Player3Email);
        using var client = CreateApiClient(administrator.AccessToken);

        using var block = await client.PutAsync($"/api/admin/users/{playerId}/status",
            TestJson.Body(new { status = "Blocked", reason = "Нарушение" }));
        await AssertSuccessAsync(block);

        using var restore = await client.PutAsync($"/api/admin/users/{playerId}/status",
            TestJson.Body(new { status = "Active", reason = (string?)null }));
        await AssertSuccessAsync(restore, HttpStatusCode.OK);
        var restored = await TestJson.ReadRootAsync(restore);
        Assert.Equal("Active", restored.Text("accountStatus"));
    }

    [Fact]
    public async Task ChangeStatus_WithoutReason_ReturnsValidationError()
    {
        var administrator = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.Player2Email);
        using var client = CreateApiClient(administrator.AccessToken);

        using var response = await client.PutAsync($"/api/admin/users/{playerId}/status",
            TestJson.Body(new { status = "Blocked", reason = (string?)null }));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task ChangeStatus_SelfChange_ReturnsConflict()
    {
        var administrator = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        using var client = CreateApiClient(administrator.AccessToken);

        using var response = await client.PutAsync($"/api/admin/users/{administrator.UserId}/status",
            TestJson.Body(new { status = "Suspended", reason = "сам себя" }));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "CONFLICT");
    }

    [Fact]
    public async Task ChangeStatus_ModeratorCannotManageAdministrator()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var administratorId = await GetUserIdAsync(TestDataSeeder.AdminEmail);
        using var client = CreateApiClient(moderator.AccessToken);

        using var response = await client.PutAsync($"/api/admin/users/{administratorId}/status",
            TestJson.Body(new { status = "Suspended", reason = "превышение" }));

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task ConfirmEmail_ModeratorConfirmsAndAudits()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.Player2Email);
        await Fixture.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == playerId);
            user.EmailConfirmedAt = null;
            await db.SaveChangesAsync();
        });

        using var client = CreateApiClient(moderator.AccessToken);
        using var response = await client.PostAsync($"/api/admin/users/{playerId}/confirm-email", null);
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var card = await TestJson.ReadRootAsync(response);
        Assert.True(card.BoolOr("emailConfirmed", false));

        var audited = await Fixture.WithDbAsync(async db => await db.AuditLogs
            .AnyAsync(log => log.Action == "admin.user.email_confirmed" && log.EntityId == playerId));
        Assert.True(audited);
    }

    [Fact]
    public async Task ConfirmPhone_ModeratorConfirmsAndAudits()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.Player2Email);
        await Fixture.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == playerId);
            user.PhoneNumber = "+996700000002";
            user.PhoneConfirmedAt = null;
            await db.SaveChangesAsync();
        });

        using var client = CreateApiClient(moderator.AccessToken);
        using var response = await client.PostAsync($"/api/admin/users/{playerId}/confirm-phone", null);
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var card = await TestJson.ReadRootAsync(response);
        Assert.True(card.BoolOr("phoneConfirmed", false));

        var audited = await Fixture.WithDbAsync(async db => await db.AuditLogs
            .AnyAsync(log => log.Action == "admin.user.phone_confirmed" && log.EntityId == playerId));
        Assert.True(audited);
    }

    // ------------------------------------------------------------------ role change

    [Fact]
    public async Task ChangeRoles_AdministratorGrantsModeratorAndAudits()
    {
        var administrator = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.Player3Email);
        var playerSession = await IssueSessionAsync(TestDataSeeder.Player3Email);
        using var client = CreateApiClient(administrator.AccessToken);

        using var response = await client.PutAsync($"/api/admin/users/{playerId}/roles",
            TestJson.Body(new { roles = new[] { "User", "Moderator" } }));
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var roles = await TestJson.ReadRootAsync(response);
        Assert.Contains("Moderator", roles.StringArray("roles"));

        // Role changes must immediately invalidate the target user's access token.
        using (var oldAccess = await GetAsync("/api/users/me", playerSession.AccessToken))
        {
            await AssertProblemAsync(oldAccess, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        }

        var stored = await Fixture.WithDbAsync(async db => await db.UserRoles
            .Where(link => link.UserId == playerId)
            .Select(link => link.Role.Name)
            .ToListAsync());
        Assert.Contains("Moderator", stored);

        var audited = await Fixture.WithDbAsync(async db => await db.AuditLogs
            .AnyAsync(log => log.Action == "admin.user.roles_changed" && log.EntityId == playerId));
        Assert.True(audited);
    }

    [Fact]
    public async Task ChangeRoles_Moderator_ReturnsForbidden()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.Player2Email);
        using var client = CreateApiClient(moderator.AccessToken);

        using var response = await client.PutAsync($"/api/admin/users/{playerId}/roles",
            TestJson.Body(new { roles = new[] { "User", "Moderator" } }));

        await AssertProblemAsync(response, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ChangeRoles_SelfChange_ReturnsConflict()
    {
        var administrator = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        using var client = CreateApiClient(administrator.AccessToken);

        using var response = await client.PutAsync($"/api/admin/users/{administrator.UserId}/roles",
            TestJson.Body(new { roles = new[] { "User" } }));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "CONFLICT");
    }

    [Fact]
    public async Task ChangeRoles_UnknownRole_ReturnsValidationError()
    {
        var administrator = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.Player2Email);
        using var client = CreateApiClient(administrator.AccessToken);

        using var response = await client.PutAsync($"/api/admin/users/{playerId}/roles",
            TestJson.Body(new { roles = new[] { "User", "SuperHero" } }));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }
}
