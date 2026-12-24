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
    public async Task PaymentFlow_SimulatedPayment_RequiresAdminConfirmation()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var user = await CreateUserDirectAsync();
        using var userClient = CreateApiClient(user.AccessToken);

        // 1. Пользователь нажимает «Подключить»: создаётся неподтверждённый платёж.
        using var checkout = await userClient.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = TestDataSeeder.PremiumPlanCode, acceptOrganizerAgreement = true }));
        await AssertSuccessAsync(checkout, HttpStatusCode.OK);
        var pending = await TestJson.ReadRootAsync(checkout);
        Assert.Equal("Pending", pending.Text("status"));
        Assert.Equal("Simulated", pending.Text("provider"));
        var subscriptionId = pending.GuidId("id");

        // 2. «Оплата» на странице-симуляторе внешнего сервиса.
        using var simulated = await userClient.PostAsync(
            $"/api/subscriptions/{subscriptionId}/simulate-payment", null);
        await AssertSuccessAsync(simulated, HttpStatusCode.OK);
        Assert.Equal("PendingApproval", (await TestJson.ReadRootAsync(simulated)).Text("status"));

        // 3. Подтверждение администратором активирует подписку и выдаёт права.
        var confirmed = await SendAndReadAsync(HttpMethod.Post,
            $"/api/admin/subscriptions/{subscriptionId}/confirm-payment", null, admin.AccessToken);
        Assert.Equal("Active", confirmed.Text("status"));
        Assert.NotEqual(JsonValueKind.Null, confirmed.Element("confirmedAt").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, confirmed.Element("confirmedByUserId").ValueKind);

        var hasRight = await Fixture.WithScopeAsync(services =>
            services.GetRequiredService<IEntitlementService>()
                .HasEntitlementAsync(user.UserId, EntitlementCodes.CreateGame));
        Assert.True(hasRight);

        await Fixture.WithDbAsync(async db =>
        {
            var stored = await db.Subscriptions.AsNoTracking()
                .SingleAsync(item => item.Id == subscriptionId);
            Assert.Equal(SubscriptionStatus.Active, stored.Status);
            Assert.NotNull(stored.PaidAt);
            Assert.NotNull(stored.ConfirmedAt);
            Assert.True(await db.AuditLogs.AnyAsync(log =>
                log.Action == "subscription.payment_confirm" && log.EntityId == subscriptionId));
        });
    }

    [Fact]
    public async Task PaymentFlow_AdminRejectsSimulatedPayment_CancelsSubscription()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var user = await CreateUserDirectAsync();
        using var userClient = CreateApiClient(user.AccessToken);

        using var checkout = await userClient.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = TestDataSeeder.PremiumPlanCode, acceptOrganizerAgreement = true }));
        var subscriptionId = (await TestJson.ReadRootAsync(checkout)).GuidId("id");
        using var simulated = await userClient.PostAsync(
            $"/api/subscriptions/{subscriptionId}/simulate-payment", null);
        await AssertSuccessAsync(simulated, HttpStatusCode.OK);

        var rejected = await SendAndReadAsync(HttpMethod.Post,
            $"/api/admin/subscriptions/{subscriptionId}/reject-payment",
            new { reason = "Оплата не подтверждена" }, admin.AccessToken);
        Assert.Equal("Cancelled", rejected.Text("status"));

        var hasRight = await Fixture.WithScopeAsync(services =>
            services.GetRequiredService<IEntitlementService>()
                .HasEntitlementAsync(user.UserId, EntitlementCodes.CreateGame));
        Assert.False(hasRight);

        await Fixture.WithDbAsync(async db => Assert.True(await db.AuditLogs.AnyAsync(log =>
            log.Action == "subscription.payment_reject" && log.EntityId == subscriptionId)));
    }

    [Fact]
    public async Task PaymentFlow_ConfirmationRequiresAdministrator()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var user = await CreateUserDirectAsync();
        using var userClient = CreateApiClient(user.AccessToken);

        using var checkout = await userClient.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = TestDataSeeder.PremiumPlanCode, acceptOrganizerAgreement = true }));
        var subscriptionId = (await TestJson.ReadRootAsync(checkout)).GuidId("id");
        using var simulated = await userClient.PostAsync(
            $"/api/subscriptions/{subscriptionId}/simulate-payment", null);
        await AssertSuccessAsync(simulated, HttpStatusCode.OK);

        using var confirm = await PostAsync(
            $"/api/admin/subscriptions/{subscriptionId}/confirm-payment", null, moderator.AccessToken);
        await AssertProblemAsync(confirm, HttpStatusCode.Forbidden);
    }

    private Task<Guid> GetActiveSubscriptionIdAsync(Guid userId) =>
        Fixture.WithDbAsync(async db => (await db.Subscriptions.AsNoTracking().SingleAsync(item =>
            item.UserId == userId && item.Status == SubscriptionStatus.Active)).Id);
}
