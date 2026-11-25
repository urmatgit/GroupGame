using System.Net;
using GroupGame.IntegrationTests.Harness;
using Xunit;

namespace GroupGame.IntegrationTests.Smoke;

/// <summary>
/// Acceptance scenario §25: a user without the CREATE_GAME entitlement cannot create a game through
/// the API, a Premium organizer can, and the organizer id always comes from the JWT.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class GameCreationSmokeTests : ApiTestBase
{
    public GameCreationSmokeTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task CreateGame_WithoutEntitlement_Returns403EntitlementRequired()
    {
        // player2 is a demo user without an active Premium subscription.
        var player2 = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var body = await CreateGameBodyAsync(name: "QA без права");

        using var response = await PostAsync("/api/games", body, player2.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "ENTITLEMENT_REQUIRED");
    }

    [Fact]
    public async Task CreateGame_WithPremium_Returns201AndServerCalculatedFields()
    {
        var player1 = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var body = await CreateGameBodyAsync(name: "QA Premium game", maxPlayers: 8, price: 350m);

        using var response = await PostAsync("/api/games", body, player1.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.Created);

        var created = TestJson.ParseGame(await TestJson.ReadRootAsync(response));
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal(8, created.MaxPlayers);
        Assert.Equal(0, created.OccupiedPlaces);
        Assert.Equal(8, created.FreePlaces);
        Assert.Equal("open", created.Status, ignoreCase: true);

        var details = await GetGameAsync(created.Id, player1.AccessToken);
        Assert.Equal(created.Id, details.Id);
        Assert.Equal(player1.UserId, details.Raw.Element("organizer").GuidId("id"));
    }

    [Fact]
    public async Task CreateGame_IgnoresSpoofedOrganizerIdFromTheBody()
    {
        var player1 = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var player2 = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var body = await CreateGameBodyAsync(name: "QA spoofed organizer");
        var spoofed = TestJson.WithProperty(body, "organizerId", player2.UserId);

        using var response = await PostAsync("/api/games", spoofed, player1.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.Created);

        var created = TestJson.ParseGame(await TestJson.ReadRootAsync(response));
        var organizerId = created.Raw.Element("organizer").GuidId("id");
        Assert.Equal(player1.UserId, organizerId);
        Assert.NotEqual(player2.UserId, organizerId);
    }

    [Fact]
    public async Task CreateGame_WithInvalidPayload_Returns400()
    {
        var player1 = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var body = await CreateGameBodyAsync(name: "QA invalid", maxPlayers: 0);

        using var response = await PostAsync("/api/games", body, player1.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task CreateGame_InThePast_IsRejected()
    {
        var player1 = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var body = await CreateGameBodyAsync(name: "QA past game", startUtc: DateTimeOffset.UtcNow.AddDays(-1));

        using var response = await PostAsync("/api/games", body, player1.AccessToken);

        Assert.True((int)response.StatusCode is >= 400 and < 500,
            $"Создание игры в прошлом должно отклоняться 4xx, получен {(int)response.StatusCode}.");
    }

    [Fact]
    public async Task CreateGame_Anonymous_Returns401()
    {
        var body = await CreateGameBodyAsync(name: "QA anonymous");

        using var response = await PostAsync("/api/games", body);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }
}
