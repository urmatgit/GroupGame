using System.Net;
using System.Security.Cryptography;
using System.Text;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Subscriptions;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace GroupGame.IntegrationTests.Auth;

/// <summary>
/// Subscriptions and entitlements (ТЗ §15): plan catalogue, own subscription, MVP checkout, cancel and
/// the idempotent signed billing webhook stub.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class SubscriptionsTests : ApiTestBase
{
    public SubscriptionsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task GetPlans_ReturnsActivePlansWithEntitlements()
    {
        using var response = await GetAsync("/api/subscriptions/plans");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var plans = await TestJson.ReadRootAsync(response);

        Assert.True(plans.GetArrayLength() >= 2);
        var premium = plans.EnumerateArray()
            .Single(plan => plan.Text("code") == TestDataSeeder.PremiumPlanCode);

        Assert.Equal("Premium", premium.Text("name"));
        Assert.Equal("Month", premium.Text("billingPeriod"));

        var codes = premium.Element("entitlements").EnumerateArray()
            .Select(entitlement => entitlement.Text("code"))
            .ToList();
        Assert.Contains(EntitlementCodes.CreateGame, codes);
        Assert.Contains(EntitlementCodes.CreateRecurringGame, codes);

        var free = plans.EnumerateArray().Single(plan => plan.Text("code") == "free");
        Assert.Equal(0, free.Element("entitlements").GetArrayLength());
    }

    [Fact]
    public async Task GetMySubscription_PremiumPlayer_ReportsPlanAndEntitlementStates()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        using var client = CreateApiClient(session.AccessToken);

        using var response = await client.GetAsync("/api/subscriptions/me");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var me = await TestJson.ReadRootAsync(response);

        var subscription = me.Element("subscription");
        Assert.Equal(TestDataSeeder.PremiumPlanCode, subscription.Text("planCode"));
        Assert.Equal("Active", subscription.Text("status"));

        var entitlements = me.Element("entitlements").EnumerateArray().ToList();
        Assert.Contains(entitlements, item => item.Text("code") == EntitlementCodes.CreateGame);
        Assert.Contains(entitlements, item => item.Text("code") == EntitlementCodes.AdvancedSearch);
    }

    [Fact]
    public async Task GetMySubscription_UserWithoutSubscription_ReturnsEmptyRights()
    {
        var session = await CreateUserDirectAsync();
        using var client = CreateApiClient(session.AccessToken);

        using var response = await client.GetAsync("/api/subscriptions/me");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var me = await TestJson.ReadRootAsync(response);

        Assert.Equal(System.Text.Json.JsonValueKind.Undefined, me.Element("subscription").ValueKind);
        Assert.Equal(0, me.Element("entitlements").GetArrayLength());
    }

    [Fact]
    public async Task Checkout_CreatesPendingPayment_SimulatedPaymentAwaitsAdminApproval()
    {
        var session = await CreateUserDirectAsync();
        using var client = CreateApiClient(session.AccessToken);

        using var checkout = await client.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = TestDataSeeder.PremiumPlanCode, acceptOrganizerAgreement = true }));
        await AssertSuccessAsync(checkout, HttpStatusCode.OK);

        var subscription = await TestJson.ReadRootAsync(checkout);
        Assert.Equal("Pending", subscription.Text("status"));
        Assert.Equal("Simulated", subscription.Text("provider"));
        var subscriptionId = subscription.GuidId("id");

        // До оплаты и подтверждения права не выдаются.
        var hasRightBeforePayment = await Fixture.WithScopeAsync(services =>
            services.GetRequiredService<IEntitlementService>()
                .HasEntitlementAsync(session.UserId, EntitlementCodes.CreateGame));
        Assert.False(hasRightBeforePayment);

        // «Оплата» на странице-симуляторе внешнего сервиса: подписка ждёт администратора.
        using var simulated = await client.PostAsync(
            $"/api/subscriptions/{subscriptionId}/simulate-payment", null);
        await AssertSuccessAsync(simulated, HttpStatusCode.OK);
        var afterPayment = await TestJson.ReadRootAsync(simulated);
        Assert.Equal("PendingApproval", afterPayment.Text("status"));

        var hasRightWhilePendingApproval = await Fixture.WithScopeAsync(services =>
            services.GetRequiredService<IEntitlementService>()
                .HasEntitlementAsync(session.UserId, EntitlementCodes.CreateGame));
        Assert.False(hasRightWhilePendingApproval);

        // Повторная симуляция идемпотентна.
        using var repeat = await client.PostAsync(
            $"/api/subscriptions/{subscriptionId}/simulate-payment", null);
        await AssertSuccessAsync(repeat, HttpStatusCode.OK);
        Assert.Equal("PendingApproval", (await TestJson.ReadRootAsync(repeat)).Text("status"));

        // Симулятор привязан к провайдеру и оставил идентификатор платежа.
        await Fixture.WithDbAsync(async db =>
        {
            var stored = await db.Subscriptions.AsNoTracking()
                .SingleAsync(item => item.Id == subscriptionId);
            Assert.Equal(PaymentProvider.Simulated, stored.Provider);
            Assert.StartsWith("sim_", stored.ExternalId);
            Assert.NotNull(stored.PaidAt);
        });
    }

    [Fact]
    public async Task Checkout_SamePendingPlan_ReturnsSameSubscription()
    {
        var session = await CreateUserDirectAsync();
        using var client = CreateApiClient(session.AccessToken);

        using var first = await client.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = TestDataSeeder.PremiumPlanCode, acceptOrganizerAgreement = true }));
        var firstDto = await TestJson.ReadRootAsync(first);

        using var second = await client.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = TestDataSeeder.PremiumPlanCode, acceptOrganizerAgreement = true }));
        var secondDto = await TestJson.ReadRootAsync(second);

        Assert.Equal(firstDto.GuidId("id"), secondDto.GuidId("id"));
        Assert.Equal("Pending", secondDto.Text("status"));
    }

    [Fact]
    public async Task Checkout_WithoutOrganizerAgreement_ReturnsValidationError()
    {
        var session = await CreateUserDirectAsync();
        using var client = CreateApiClient(session.AccessToken);

        using var response = await client.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = TestDataSeeder.PremiumPlanCode }));

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.True(problem.TryGetProperty("errors", out _));
    }

    [Fact]
    public async Task Checkout_WithAcceptedOrganizerAgreement_WritesAuditRecord()
    {
        var session = await CreateUserDirectAsync();
        using var client = CreateApiClient(session.AccessToken);

        using var checkout = await client.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = TestDataSeeder.PremiumPlanCode, acceptOrganizerAgreement = true }));
        await AssertSuccessAsync(checkout, HttpStatusCode.OK);

        var audited = await Fixture.WithDbAsync(async db => await db.AuditLogs
            .AnyAsync(log => log.Action == "legal.organizer_agreement.accepted"
                             && log.EntityId == session.UserId));
        Assert.True(audited);
    }

    [Fact]
    public async Task SimulatePayment_DoesNotAllowOtherUsersSubscription()
    {
        var owner = await CreateUserDirectAsync();
        using var ownerClient = CreateApiClient(owner.AccessToken);
        using var checkout = await ownerClient.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = TestDataSeeder.PremiumPlanCode, acceptOrganizerAgreement = true }));
        var subscriptionId = (await TestJson.ReadRootAsync(checkout)).GuidId("id");

        var stranger = await CreateUserDirectAsync();
        using var strangerClient = CreateApiClient(stranger.AccessToken);
        using var response = await strangerClient.PostAsync(
            $"/api/subscriptions/{subscriptionId}/simulate-payment", null);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task Checkout_SameActivePlan_IsIdempotent()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        using var client = CreateApiClient(session.AccessToken);

        using var beforeResponse = await client.GetAsync("/api/subscriptions/me");
        var before = await TestJson.ReadRootAsync(beforeResponse);
        var subscriptionId = before.Element("subscription").GuidId("id");

        using var checkout = await client.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = TestDataSeeder.PremiumPlanCode, provider = "manual", acceptOrganizerAgreement = true }));
        await AssertSuccessAsync(checkout, HttpStatusCode.OK);
        var after = await TestJson.ReadRootAsync(checkout);

        Assert.Equal(subscriptionId, after.GuidId("id"));
    }

    [Fact]
    public async Task Checkout_UnknownPlan_ReturnsNotFound()
    {
        var session = await CreateUserDirectAsync();
        using var client = CreateApiClient(session.AccessToken);

        using var response = await client.PostAsync("/api/subscriptions/checkout",
            TestJson.Body(new { planCode = "does-not-exist", provider = "manual", acceptOrganizerAgreement = true }));

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task Cancel_DisablesAutoRenewButKeepsAccessUntilPeriodEnd()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        using var client = CreateApiClient(session.AccessToken);

        using var cancel = await client.PostAsync("/api/subscriptions/cancel",
            TestJson.Body(new { reason = "Тестовая отмена" }));
        await AssertSuccessAsync(cancel, HttpStatusCode.OK);
        var subscription = await TestJson.ReadRootAsync(cancel);

        Assert.False(subscription.BoolOr("autoRenew", true));
        Assert.NotEqual(System.Text.Json.JsonValueKind.Undefined, subscription.Element("cancelledAt").ValueKind);

        using var meResponse = await client.GetAsync("/api/subscriptions/me");
        var me = await TestJson.ReadRootAsync(meResponse);
        Assert.Equal(TestDataSeeder.PremiumPlanCode, me.Element("subscription").Text("planCode"));
        Assert.True(me.Element("entitlements").GetArrayLength() > 0);
    }

    [Fact]
    public async Task Cancel_WithoutSubscription_ReturnsNotFound()
    {
        var session = await CreateUserDirectAsync();
        using var client = CreateApiClient(session.AccessToken);

        using var response = await client.PostAsync("/api/subscriptions/cancel", TestJson.Body(new { reason = "нет" }));

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    // --------------------------------------------------------------------- webhook

    [Fact]
    public async Task Webhook_ActivatesSubscription_Idempotently()
    {
        var user = await CreateUserDirectAsync();
        var secret = await GetWebhookSecretAsync();
        var payload = new
        {
            eventId = $"evt-{Guid.NewGuid():N}",
            type = "subscription.activated",
            userId = user.UserId,
            planCode = TestDataSeeder.PremiumPlanCode,
            provider = "manual",
            externalId = "test-payment-1",
            occurredAt = DateTimeOffset.UtcNow
        };
        var rawBody = System.Text.Json.JsonSerializer.Serialize(payload, TestJson.Options);

        using var first = await PostWebhookAsync(rawBody, Sign(secret, rawBody));
        await AssertSuccessAsync(first, HttpStatusCode.OK);
        var firstResult = await TestJson.ReadRootAsync(first);
        Assert.Equal("Activated", firstResult.Text("status"));
        Assert.False(firstResult.BoolOr("duplicate", true));

        // The very same event delivered twice must not create a second subscription.
        using var replay = await PostWebhookAsync(rawBody, Sign(secret, rawBody));
        await AssertSuccessAsync(replay, HttpStatusCode.OK);
        var replayResult = await TestJson.ReadRootAsync(replay);
        Assert.True(replayResult.BoolOr("duplicate", false));

        var subscriptionCount = await Fixture.WithDbAsync(async db => await db.Subscriptions
            .CountAsync(subscription => subscription.UserId == user.UserId));
        Assert.Equal(1, subscriptionCount);

        var hasRight = await Fixture.WithScopeAsync(services =>
            services.GetRequiredService<IEntitlementService>()
                .HasEntitlementAsync(user.UserId, EntitlementCodes.CreateGame));
        Assert.True(hasRight);
    }

    [Fact]
    public async Task Webhook_CancellationEvent_DisablesAutoRenew()
    {
        var user = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var secret = await GetWebhookSecretAsync();
        var payload = new
        {
            eventId = $"evt-{Guid.NewGuid():N}",
            type = "subscription.cancelled",
            userId = user.UserId,
            planCode = TestDataSeeder.PremiumPlanCode,
            provider = "manual",
            externalId = (string?)null,
            occurredAt = DateTimeOffset.UtcNow
        };
        var rawBody = System.Text.Json.JsonSerializer.Serialize(payload, TestJson.Options);

        using var response = await PostWebhookAsync(rawBody, Sign(secret, rawBody));
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var result = await TestJson.ReadRootAsync(response);
        Assert.Equal("Cancelled", result.Text("status"));

        var autoRenew = await Fixture.WithDbAsync(async db => await db.Subscriptions
            .Where(subscription => subscription.UserId == user.UserId)
            .Select(subscription => subscription.AutoRenew)
            .SingleAsync());
        Assert.False(autoRenew);
    }

    [Fact]
    public async Task Webhook_WithLegacyDefaultSecret_ReturnsUnauthorized()
    {
        // The former hardcoded default must never be accepted as a signing secret.
        var rawBody = "{\"eventId\":\"evt-legacy\",\"type\":\"payment.succeeded\"}";
        var signature = Sign("development-billing-webhook-secret-change-me", rawBody);

        using var response = await PostWebhookAsync(rawBody, signature);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "INVALID_SIGNATURE");
    }

    [Fact]
    public async Task Webhook_WithoutValidSignature_ReturnsUnauthorized()
    {
        var rawBody = "{\"eventId\":\"evt-x\",\"type\":\"payment.succeeded\"}";

        using var response = await PostWebhookAsync(rawBody, "deadbeef");

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "INVALID_SIGNATURE");
    }

    [Fact]
    public async Task EntitlementService_RespectsPlanForFreeUserAndAdminBypass()
    {
        var freeUserId = await GetUserIdAsync(TestDataSeeder.Player2Email);
        var adminId = await GetUserIdAsync(TestDataSeeder.AdminEmail);
        var premiumUserId = await GetUserIdAsync(TestDataSeeder.PlayerEmail);

        var (free, admin, premium) = await Fixture.WithScopeAsync(async services =>
        {
            var entitlements = services.GetRequiredService<IEntitlementService>();
            return (await entitlements.HasEntitlementAsync(freeUserId, EntitlementCodes.CreateGame),
                await entitlements.HasEntitlementAsync(adminId, EntitlementCodes.CreateGame),
                await entitlements.HasEntitlementAsync(premiumUserId, EntitlementCodes.CreateGame));
        });

        Assert.False(free);
        Assert.True(premium);
        Assert.True(admin); // platform administrators manage content and bypass plan limits

        var missingRight = await Fixture.WithScopeAsync(async services =>
        {
            var entitlements = services.GetRequiredService<IEntitlementService>();
            try
            {
                await entitlements.EnsureEntitlementAsync(freeUserId, EntitlementCodes.CreateGame);
                return null;
            }
            catch (Application.Common.AppException exception)
            {
                return exception.Code;
            }
        });

        Assert.Equal("ENTITLEMENT_REQUIRED", missingRight);
    }

    // --------------------------------------------------------------------- helpers

    private async Task<string> GetWebhookSecretAsync() =>
        await Fixture.WithScopeAsync(services =>
            Task.FromResult(services.GetRequiredService<IOptions<BillingOptions>>().Value.WebhookSecret));

    private static string Sign(string secret, string rawBody)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(rawBody)));
    }

    private async Task<HttpResponseMessage> PostWebhookAsync(string rawBody, string? signature)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/billing/webhook")
        {
            Content = new StringContent(rawBody, Encoding.UTF8, "application/json")
        };
        if (signature is not null) request.Headers.Add("X-Billing-Signature", signature);

        return await Client.SendAsync(request);
    }
}
