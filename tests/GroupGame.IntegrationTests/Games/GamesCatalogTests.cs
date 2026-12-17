using System.Net;
using System.Text.Json;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Games;

/// <summary>
/// Catalog acceptance scenarios (ТЗ §9): every filter/sort is executed by PostgreSQL, calculated fields
/// (occupied/waitlist/free/startLocal) are produced by the server and visibility is enforced.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class GamesCatalogTests : GamesTestBase
{
    public GamesCatalogTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    private static JsonElement Items(JsonElement root) => root.Element("items");

    private static List<JsonElement> ItemList(JsonElement root) =>
        Items(root).ValueKind == JsonValueKind.Array
            ? Items(root).EnumerateArray().ToList()
            : new List<JsonElement>();

    private static JsonElement? FindByName(JsonElement root, string name)
    {
        foreach (var item in ItemList(root))
        {
            if (item.Text("name") == name) return item;
        }

        return null;
    }

    [Fact]
    public async Task Catalog_ReturnsUpcomingPublicGames_WithConsistentCalculatedFields()
    {
        var root = await GetCatalogPageAsync();
        var items = ItemList(root);

        Assert.NotEmpty(items);
        var openGame = FindByName(root, TestDataSeeder.DemoOpenGameName);
        Assert.NotNull(openGame);
        Assert.Equal("open", openGame!.Value.Text("status"), StringComparer.OrdinalIgnoreCase);

        var free = openGame.Value.IntOr("freePlaces", -1);
        var occupied = openGame.Value.IntOr("occupiedPlaces", -1);
        var max = openGame.Value.IntOr("maxPlayers", -1);
        Assert.Equal(max - occupied, free);
        Assert.True(occupied >= 1, "The seeded open game has one main-list participant.");
        Assert.False(string.IsNullOrWhiteSpace(openGame.Value.Text("startLocal")));

        Assert.Null(FindByName(root, TestDataSeeder.DemoCompletedGameName));
        Assert.Null(FindByName(root, TestDataSeeder.DemoCancelledGameName));
    }

    [Fact]
    public async Task Catalog_FiltersByCitySportFreeOnlyMaxPriceAndSearch()
    {
        var catalog = await GetCatalogAsync();
        var root = await GetCatalogPageAsync();
        var items = ItemList(root);
        Assert.NotEmpty(items);

        var moscow = await GetCatalogPageAsync($"?cityId={catalog.CityId}");
        Assert.Contains(ItemList(moscow), item => item.Text("name") == TestDataSeeder.DemoOpenGameName);
        Assert.DoesNotContain(ItemList(moscow), item => item.Text("name") == TestDataSeeder.DemoFreeGameName);

        var volleyball = await GetCatalogPageAsync($"?sportId={catalog.SportId}");
        Assert.All(ItemList(volleyball), item => Assert.Equal(catalog.SportId, item.GuidId("sportId")));

        var freeOnly = await GetCatalogPageAsync("?freeOnly=true");
        Assert.All(ItemList(freeOnly), item => Assert.Equal(0m, item.RawDecimal("priceAmount")));
        Assert.Contains(ItemList(freeOnly), item => item.Text("name") == TestDataSeeder.DemoFreeGameName);

        var cheap = await GetCatalogPageAsync("?maxPrice=100");
        Assert.All(ItemList(cheap), item => Assert.True(item.RawDecimal("priceAmount") <= 100m));

        var search = await GetCatalogPageAsync("?search=" + Uri.EscapeDataString("Приморск"));
        Assert.Contains(ItemList(search), item => item.Text("name") == TestDataSeeder.DemoFreeGameName);

        var level = await GetCatalogPageAsync($"?levelId={catalog.LevelId}");
        Assert.Contains(ItemList(level), item => item.Text("name") == TestDataSeeder.DemoOpenGameName);
    }

    [Fact]
    public async Task Catalog_MinFreePlacesAndPaginationWork()
    {
        var root = await GetCatalogPageAsync("?minFreePlaces=5");
        Assert.Contains(ItemList(root), item => item.Text("name") == TestDataSeeder.DemoOpenGameName);

        var page = await GetCatalogPageAsync("?page=2&pageSize=1");
        Assert.Equal(2, page.IntOr("page", -1));
        Assert.Equal(1, page.IntOr("pageSize", -1));
        Assert.Equal(1, ItemList(page).Count);
        Assert.True(page.IntOr("totalCount", 0) >= 2);
        Assert.True(page.IntOr("totalPages", 0) >= 2);
    }

    [Fact]
    public async Task Catalog_FiltersByDateAndLocalTimeWindow()
    {
        // Explicit UTC offset: an offset-less DateTime would be converted with the machine zone.
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(3).AddHours(12), TimeSpan.Zero); // 12:00 UTC
        var name = $"QA-время {Guid.NewGuid():N}";
        await CreateGameDirectAsync(name: name, startUtc: start);

        var dateFrom = Uri.EscapeDataString(start.AddHours(-1).ToString("O"));
        var dateTo = Uri.EscapeDataString(start.AddHours(1).ToString("O"));
        var byDate = await GetCatalogPageAsync($"?dateFrom={dateFrom}&dateTo={dateTo}");
        Assert.Contains(ItemList(byDate), item => item.Text("name") == name);

        var byTime = await GetCatalogPageAsync("?timeFrom=11:00:00&timeTo=13:00:00");
        Assert.Contains(ItemList(byTime), item => item.Text("name") == name);
    }

    [Fact]
    public async Task Catalog_StatusFilterCanIncludeCancelledGames()
    {
        var root = await GetCatalogPageAsync("?status=Cancelled");
        Assert.Contains(ItemList(root), item => item.Text("name") == TestDataSeeder.DemoCancelledGameName);
    }

    [Fact]
    public async Task Catalog_SortsByStartTime_AndSupportsGeoRadius()
    {
        var root = await GetCatalogPageAsync("?sort=startAt");
        var starts = ItemList(root)
            .Select(item => DateTimeOffset.TryParse(item.Text("startDateTimeUtc"), out var value) ? value : default)
            .Where(value => value != default)
            .ToList();
        Assert.Equal(starts.OrderBy(value => value).ToArray(), starts.ToArray());

        var geo = await GetCatalogPageAsync("?lat=55.79&lng=37.55&radiusKm=50&sort=distance");
        Assert.Contains(ItemList(geo), item => item.Text("name") == TestDataSeeder.DemoOpenGameName);
        Assert.DoesNotContain(ItemList(geo), item => item.Text("name") == TestDataSeeder.DemoFreeGameName);
    }

    [Fact]
    public async Task Catalog_StartLocalIsRenderedInTheGameTimeZone()
    {
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(10).AddHours(15), TimeSpan.Zero);
        var name = $"QA-таймзона {Guid.NewGuid():N}";
        await CreateGameDirectAsync(name: name, startUtc: start,
            organizerEmail: TestDataSeeder.PlayerEmail);

        var root = await GetCatalogPageAsync("?dateFrom=" +
            Uri.EscapeDataString(start.AddHours(-1).ToString("O")) + "&dateTo=" +
            Uri.EscapeDataString(start.AddHours(1).ToString("O")));

        var game = FindByName(root, name);
        Assert.NotNull(game);
        Assert.Equal(start.AddHours(3).ToString("yyyy-MM-ddTHH:mm:ss"), game!.Value.Text("startLocal"));
    }

    [Fact]
    public async Task GameDetails_PrivateGameIsHiddenFromAnonymousAndOutsiders()
    {
        var openGameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        await MutateGameAsync(openGameId,
            game => game.Visibility = GameVisibility.Private);

        using (var anonymous = await GetAsync($"/api/games/{openGameId}"))
        {
            await AssertProblemAsync(anonymous, HttpStatusCode.NotFound, "NOT_FOUND");
        }

        await AssertSuccessAsync(await GetAsync($"/api/games/{openGameId}", organizer.AccessToken),
            HttpStatusCode.OK);
        // player2 is a seeded participant of the open game, so private details stay visible to them.
        await AssertSuccessAsync(await GetAsync($"/api/games/{openGameId}", player2.AccessToken),
            HttpStatusCode.OK);
        using (var outsider = await GetAsync($"/api/games/{openGameId}", player3.AccessToken))
        {
            await AssertProblemAsync(outsider, HttpStatusCode.NotFound, "NOT_FOUND");
        }
    }
}

internal static class CatalogJsonExtensions
{
    /// <summary>Reads a decimal JSON property from a catalog item.</summary>
    public static decimal RawDecimal(this JsonElement element, string property)
    {
        var text = element.Text(property);
        return decimal.TryParse(text, System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : 0m;
    }
}
