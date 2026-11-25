using System.Globalization;
using System.Net;
using System.Text.Json;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Xunit;

namespace GroupGame.IntegrationTests.Smoke;

/// <summary>Acceptance scenario §25: catalogue with pagination/filters and the game details card.</summary>
[Collection(TestDatabase.Collection)]
public sealed class CatalogSmokeTests : ApiTestBase
{
    public CatalogSmokeTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Catalog_ReturnsPagedEnvelopeWithSeededGames()
    {
        var page = await GetCatalogPageAsync("?page=1&pageSize=2");

        AssertPagedEnvelope(page, expectedPage: 1, expectedPageSize: 2);
        Assert.True(page.IntOr("totalCount", 0) >= 1, "В каталоге должны быть демо-игры.");
        Assert.True(Items(page).Length <= 2);
    }

    [Fact]
    public async Task Catalog_FilterBySport_ReturnsOnlyThatSport()
    {
        var catalog = await GetCatalogAsync();
        var page = await GetCatalogPageAsync($"?sportId={catalog.SportId}&pageSize=50");

        var items = Items(page);
        Assert.NotEmpty(items);
        Assert.All(items, item => Assert.Equal(catalog.SportId, item.GuidId("sportId")));
    }

    [Fact]
    public async Task Catalog_FreeOnly_ReturnsOnlyFreeGames()
    {
        var page = await GetCatalogPageAsync("?freeOnly=true&pageSize=50");

        var items = Items(page);
        Assert.NotEmpty(items);
        Assert.All(items, item => Assert.True(item.BoolOr("isFree", false),
            $"Игра '{item.Text("name")}' не бесплатная, но вернулась при freeOnly=true."));
    }

    [Fact]
    public async Task Catalog_SortByStartAt_IsAscending()
    {
        var page = await GetCatalogPageAsync("?sort=startAt&pageSize=50");
        var starts = Items(page)
            .Select(item => DateTimeOffset.Parse(item.Text("startDateTimeUtc")!, CultureInfo.InvariantCulture))
            .ToArray();

        Assert.NotEmpty(starts);
        Assert.Equal(starts.OrderBy(value => value), starts);
    }

    [Fact]
    public async Task GameDetails_ContainsServerCalculatedCounts()
    {
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        var game = await GetGameAsync(gameId);

        Assert.Equal(12, game.MaxPlayers);
        Assert.Equal(1, game.OccupiedPlaces); // demo game has one pre-registered participant
        Assert.Equal(0, game.WaitlistCount);
        Assert.Equal(game.MaxPlayers - game.OccupiedPlaces, game.FreePlaces);
        Assert.Equal("open", game.Status, ignoreCase: true);
        Assert.Equal(TestDataSeeder.MoscowCityName, game.Raw.Text("cityName"));
        Assert.False(string.IsNullOrWhiteSpace(game.Raw.Element("organizer").Text("displayName")),
            "В карточке игры должен быть организатор.");
        Assert.True(game.Raw.BoolOr("canJoin", false), "В открытую игру со свободными местами можно записаться.");
    }

    [Fact]
    public async Task GameDetails_ForUnknownGame_Returns404()
    {
        using var response = await GetAsync($"/api/games/{Guid.NewGuid()}");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task SportsCitiesVenuesAndLevels_AreSeeded()
    {
        var sports = await SendAndReadAsync(HttpMethod.Get, "/api/sports");
        var volleyball = sports.EnumerateArray()
            .FirstOrDefault(item => string.Equals(item.Text("code"), TestDataSeeder.VolleyballCode, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(JsonValueKind.Object, volleyball.ValueKind);

        var levels = await SendAndReadAsync(HttpMethod.Get, $"/api/sports/{volleyball.GuidId("id")}/levels");
        Assert.NotEmpty(levels.EnumerateArray());

        var cities = await SendAndReadAsync(HttpMethod.Get, "/api/cities");
        Assert.Contains(cities.EnumerateArray(),
            city => string.Equals(city.Text("name"), TestDataSeeder.MoscowCityName, StringComparison.OrdinalIgnoreCase));

        var venues = await SendAndReadAsync(HttpMethod.Get, "/api/venues");
        Assert.NotEmpty(venues.EnumerateArray());
    }

    private static JsonElement[] Items(JsonElement page) =>
        page.Element("items").ValueKind == JsonValueKind.Array
            ? page.Element("items").EnumerateArray().ToArray()
            : Array.Empty<JsonElement>();

    private static void AssertPagedEnvelope(JsonElement page, int expectedPage, int expectedPageSize)
    {
        Assert.Equal(expectedPage, page.IntOr("page", -1));
        Assert.Equal(expectedPageSize, page.IntOr("pageSize", -1));
        Assert.True(page.IntOr("totalCount", -1) >= 0);
        Assert.True(page.IntOr("totalPages", -1) >= 0);
        Assert.Equal(JsonValueKind.Array, page.Element("items").ValueKind);
    }
}
