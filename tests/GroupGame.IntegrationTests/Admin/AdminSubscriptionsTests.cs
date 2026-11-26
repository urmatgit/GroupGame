using System.Net;
using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GroupGame.IntegrationTests.Admin;

/// <summary>
/// Ручное управление подписками администратором (ТЗ §14.3, §15): активация без оплаты,
/// приостановка/возобновление, удаление, права доступа и аудит действий.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AdminSubscriptionsTests : ApiTestBase
{
    public AdminSubscriptionsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Admin_ActivatesSubscriptionManually_WithoutPayment()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var userId = await GetUserIdAsync(TestDataSeeder.Player2Email);

        using var response = await PostAsync("/api/admin/subscriptions/activate", new
        {
            userId,
            planCode = TestDataSeeder.PremiumPlanCode,
            durationMonths = 3,
            reason = "Ручная активация администратором"
        }, admin.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);

        var dto = await TestJson.ReadRootAsync(response);
        Assert.Equal("Active", dto.Text("status"));
        Assert.Equal("Manual", dto.Text("provider"));
        var subscriptionId = dto.GuidId("id");
        Assert.NotEqual(Guid.Empty, subscriptionId);

        var periodEnd = dto.GetProperty("currentPeriodEnd").GetDateTimeOffset();
        Assert.InRange(periodEnd, DateTimeOffset.UtcNow.AddMonths(3).AddDays(-1),
            DateTimeOffset.UtcNow.AddMonths(3).AddDays(1));

        // Права тарифа действуют сразу.
        var hasRight = await Fixture.WithScopeAsync(services =>
            services.GetRequiredService<IEntitlementService>()
                .HasEntitlementAsync(userId, EntitlementCodes.CreateGame));
        Assert.True(hasRight);

        await Fixture.WithDbAsync(async db =>
            Assert.True(await db.AuditLogs.AnyAsync(log =>
                log.Action == "subscription.admin_activate" && log.EntityId == subscriptionId)));
    }

    [Fact]
    public async Task Admin_PausesAndResumesSubscription()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var player = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var subscriptionId = await GetActiveSubscriptionIdAsync(player.UserId);

        var paused = await SendAndReadAsync(HttpMethod.Post,
            $"/api/admin/subscriptions/{subscriptionId}/pause", new { reason = "Проверка приостановки" },
            admin.AccessToken);
        Assert.Equal("Suspended", paused.Text("status"));

        // Приостановленная подписка не даёт прав, но период сохраняется.
        var rightsWhilePaused = await Fixture.WithScopeAsync(services =>
            services.GetRequiredService<IEntitlementService>()
                .HasEntitlementAsync(player.UserId, EntitlementCodes.CreateGame));
        Assert.False(rightsWhilePaused);

        var resumed = await SendAndReadAsync(HttpMethod.Post,
            $"/api/admin/subscriptions/{subscriptionId}/resume", null, admin.AccessToken);
        Assert.Equal("Active", resumed.Text("status"));
        var rightsAfterResume = await Fixture.WithScopeAsync(services =>
            services.GetRequiredService<IEntitlementService>()
                .HasEntitlementAsync(player.UserId, EntitlementCodes.CreateGame));
        Assert.True(rightsAfterResume);

        await Fixture.WithDbAsync(async db =>
            Assert.True(await db.AuditLogs.AnyAsync(log => log.Action == "subscription.admin_pause")));
    }

    [Fact]
    public async Task Admin_DeletesSubscription()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var player = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var subscriptionId = await GetActiveSubscriptionIdAsync(player.UserId);

        using var response = await DeleteAsync($"/api/admin/subscriptions/{subscriptionId}",
            admin.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        await Fixture.WithDbAsync(async db =>
        {
            Assert.False(await db.Subscriptions.AnyAsync(item => item.Id == subscriptionId));
            Assert.True(await db.AuditLogs.AnyAsync(log =>
                log.Action == "subscription.admin_delete" && log.EntityId == subscriptionId));
        });
    }

    [Fact]
    public async Task Admin_SubscriptionManagement_RequiresAdministratorRole()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var userId = await GetUserIdAsync(TestDataSeeder.Player2Email);

        using var activate = await PostAsync("/api/admin/subscriptions/activate", new
        {
            userId,
            planCode = TestDataSeeder.PremiumPlanCode
        }, moderator.AccessToken);
        await AssertProblemAsync(activate, HttpStatusCode.Forbidden);

        var player = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var subscriptionId = await GetActiveSubscriptionIdAsync(player.UserId);

        using var pause = await PostAsync($"/api/admin/subscriptions/{subscriptionId}/pause",
            new { reason = "Недостаточно прав" }, moderator.AccessToken);
        await AssertProblemAsync(pause, HttpStatusCode.Forbidden);

        using var delete = await DeleteAsync($"/api/admin/subscriptions/{subscriptionId}",
            moderator.AccessToken);
        await AssertProblemAsync(delete, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_ListsSubscriptionsOfUser()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.PlayerEmail);

        var list = await SendAndReadAsync(HttpMethod.Get,
            $"/api/admin/subscriptions/users/{playerId}", null, moderator.AccessToken);

        Assert.Equal(JsonValueKind.Array, list.ValueKind);
        Assert.Contains(list.EnumerateArray(), item => item.Text("status") == "Active");
    }

    [Fact]
    public async Task Checkout_GoesThroughSimulatedPaymentGateway()
    {
        var session = await CreateUserDirectAsync();
        using var client = CreateApiClient(session.AccessToken);

        using var response = await client.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = TestDataSeeder.PremiumPlanCode }));
        await AssertSuccessAsync(response, HttpStatusCode.OK);

        var dto = await TestJson.ReadRootAsync(response);
        Assert.Equal("Active", dto.Text("status"));
        Assert.Equal("Simulated", dto.Text("provider"));

        await Fixture.WithDbAsync(async db =>
        {
            var subscription = await db.Subscriptions.AsNoTracking()
                .SingleAsync(item => item.UserId == session.UserId);
            Assert.Equal(PaymentProvider.Simulated, subscription.Provider);
            Assert.StartsWith("sim_", subscription.ExternalId);
        });
    }

    private Task<Guid> GetActiveSubscriptionIdAsync(Guid userId) =>
        Fixture.WithDbAsync(async db => (await db.Subscriptions.AsNoTracking().SingleAsync(item =>
            item.UserId == userId && item.Status == SubscriptionStatus.Active)).Id);
}
