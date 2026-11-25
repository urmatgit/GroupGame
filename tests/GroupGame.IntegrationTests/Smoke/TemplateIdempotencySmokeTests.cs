using System.Net;
using System.Text.Json;
using GroupGame.IntegrationTests.Harness;
using Xunit;

namespace GroupGame.IntegrationTests.Smoke;

/// <summary>
/// Acceptance scenario §8/§21/§25: recurring-template generation is idempotent — a second run (and
/// concurrent runs) must not create duplicate game instances for the same (TemplateId, StartDateTime).
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class TemplateIdempotencySmokeTests : ApiTestBase
{
    public TemplateIdempotencySmokeTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    private static JsonElement[] Items(JsonElement page) =>
        page.Element("items").ValueKind == JsonValueKind.Array
            ? page.Element("items").EnumerateArray().ToArray()
            : Array.Empty<JsonElement>();

    [Fact]
    public async Task GenerateTemplate_Twice_CreatesInstancesOnlyOnce()
    {
        // player1 has the demo Premium subscription (CREATE_RECURRING_GAME).
        var organizer = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var templateId = await CreateTemplateAsync(organizer.AccessToken, occurrencesCount: 3,
            name: "QA идемпотентный шаблон");

        // Instances are produced immediately when the template is created, so the organizer sees
        // the concrete games right away; later generation runs must only fill the missing ones.
        var afterCreate = await GetTemplateGamesAsync(templateId, organizer.AccessToken);
        var totalAfterCreate = afterCreate.IntOr("totalCount", -1);
        Assert.Equal(3, totalAfterCreate);
        Assert.Equal(3, Items(afterCreate).Length);

        // Manual generation over an already expanded window is a no-op (idempotency).
        var first = await GenerateTemplateAsync(templateId, organizer.AccessToken);
        Assert.Equal(0, first.IntOr("created", -1));
        var second = await GenerateTemplateAsync(templateId, organizer.AccessToken);
        Assert.Equal(0, second.IntOr("created", -1));

        var gamesAfterSecondRun = await GetTemplateGamesAsync(templateId, organizer.AccessToken);
        Assert.Equal(totalAfterCreate, gamesAfterSecondRun.IntOr("totalCount", -1));
        Assert.Equal(3, Items(gamesAfterSecondRun).Length);

        var startTimes = Items(gamesAfterSecondRun)
            .Select(game => game.Text("startDateTimeUtc"))
            .Where(value => value is not null)
            .ToArray();
        Assert.Equal(startTimes.Length, startTimes.Distinct(StringComparer.Ordinal).Count());
        Assert.All(Items(gamesAfterSecondRun), game => Assert.NotEqual(Guid.Empty, game.GuidId("id")));
    }

    [Fact]
    public async Task GenerateTemplate_Concurrently_DoesNotCreateDuplicates()
    {
        var organizer = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var templateId = await CreateTemplateAsync(organizer.AccessToken, occurrencesCount: 5,
            name: "QA параллельный шаблон");

        // Prime the template so concurrent runs really race over the same dates.
        await GenerateTemplateAsync(templateId, organizer.AccessToken);

        var collisions = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
            PostAsync($"/api/game-templates/{templateId}/generate", new { }, organizer.AccessToken)));
        try
        {
            Assert.All(collisions, response => Assert.True((int)response.StatusCode < 500,
                $"Параллельная генерация вернула {(int)response.StatusCode} (ожидался 2xx/4xx без 500)."));
        }
        finally
        {
            foreach (var response in collisions) response.Dispose();
        }

        var games = await GetTemplateGamesAsync(templateId, organizer.AccessToken);
        var items = Items(games);
        var startTimes = items.Select(game => game.Text("startDateTimeUtc")).Where(value => value is not null)
            .ToArray();

        Assert.Equal(startTimes.Length, startTimes.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(items.Length, games.IntOr("totalCount", -1));
        Assert.True(items.Length <= 5, $"Шаблон на 5 повторов создал {items.Length} игр.");
    }
}
