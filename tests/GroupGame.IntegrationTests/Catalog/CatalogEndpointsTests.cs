using System.Net;
using System.Text.Json;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Catalog;

/// <summary>
/// Public reference data API (ТЗ §6, §20): active sports, levels, cities, venues, entitlements.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class CatalogEndpointsTests : ApiTestBase
{
    public CatalogEndpointsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Sports_ReturnsActiveSeededSports()
    {
        var sports = await SendAndReadAsync(HttpMethod.Get, "/api/sports");

        Assert.Equal(JsonValueKind.Array, sports.ValueKind);
        Assert.Contains(sports.EnumerateArray(),
            sport => sport.Text("code") == TestDataSeeder.VolleyballCode);
        Assert.All(sports.EnumerateArray(), sport => Assert.True(sport.BoolOr("isActive", false)));
    }

    [Fact]
    public async Task Levels_OfSeededSport_AreOrderedAndActive()
    {
        var catalog = await GetCatalogAsync();

        var levels = await SendAndReadAsync(HttpMethod.Get, $"/api/sports/{catalog.SportId}/levels");

        var items = levels.EnumerateArray().ToArray();
        Assert.Equal(3, items.Length);
        Assert.All(items, level => Assert.True(level.BoolOr("isActive", false)));
        Assert.Contains(items, level => level.Text("name") == "Intermediate");
        Assert.Equal(items.Select(level => level.IntOr("sortOrder", 0)).Order(),
            items.Select(level => level.IntOr("sortOrder", 0)));
    }

    [Fact]
    public async Task Levels_ForUnknownSport_Returns404()
    {
        using var response = await GetAsync($"/api/sports/{Guid.NewGuid()}/levels");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task Cities_SearchFilterIsServerSide()
    {
        var search = await SendAndReadAsync(HttpMethod.Get, "/api/cities?search=Моск");

        var items = search.EnumerateArray().ToArray();
        Assert.Single(items);
        Assert.Equal(TestDataSeeder.MoscowCityName, items[0].Text("name"));
    }

    [Fact]
    public async Task Cities_InactiveCity_IsHiddenFromPublicList()
    {
        await Fixture.WithDbAsync(async db =>
        {
            var city = new GroupGame.Domain.Entities.City { Name = "Закрытый город", IsActive = false };
            db.Cities.Add(city);
            await db.SaveChangesAsync();
        });

        var cities = await SendAndReadAsync(HttpMethod.Get, "/api/cities");

        Assert.DoesNotContain(cities.EnumerateArray(), city => city.Text("name") == "Закрытый город");
    }

    [Fact]
    public async Task Venues_FilterByCityAndSearch()
    {
        var catalog = await GetCatalogAsync();

        var byCity = await SendAndReadAsync(HttpMethod.Get, $"/api/venues?cityId={catalog.CityId}");
        var items = byCity.EnumerateArray().ToArray();
        Assert.NotEmpty(items);
        Assert.All(items, venue => Assert.Equal(catalog.CityId, venue.GuidId("cityId")));

        var bySearch = await SendAndReadAsync(HttpMethod.Get, "/api/venues?search=Юность");
        Assert.Contains(bySearch.EnumerateArray(), venue => venue.Text("name") == TestDataSeeder.MoscowVenueName);
    }

    [Fact]
    public async Task VenueById_ReturnsDetails_Or404()
    {
        var catalog = await GetCatalogAsync();

        var venue = await SendAndReadAsync(HttpMethod.Get, $"/api/venues/{catalog.VenueId}");
        Assert.Equal(TestDataSeeder.MoscowVenueName, venue.Text("name"));
        Assert.Equal(TestDataSeeder.MoscowCityName, venue.Text("cityName"));

        using var missing = await GetAsync($"/api/venues/{Guid.NewGuid()}");
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task Entitlements_ReturnsCatalogue()
    {
        var entitlements = await SendAndReadAsync(HttpMethod.Get, "/api/entitlements");

        var codes = entitlements.EnumerateArray().Select(item => item.Text("code")).ToArray();
        Assert.Contains("CREATE_GAME", codes);
        Assert.Contains("CREATE_RECURRING_GAME", codes);
    }

    [Fact]
    public async Task PublicCatalog_DoesNotRequireAuthentication()
    {
        using var response = await GetAsync("/api/sports");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
    }
}

/// <summary>
/// Admin reference-data CRUD (ТЗ §6/§18): isActive instead of deletion, deletion refused for used records,
/// every mutation audited and administrator-only.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AdminCatalogEndpointsTests : ApiTestBase
{
    public AdminCatalogEndpointsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task AdminReferenceData_RequiresAdministrator()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var player = await IssueSessionAsync(TestDataSeeder.PlayerEmail);

        using var moderatorResponse = await GetAsync("/api/admin/sports", moderator.AccessToken);
        await AssertProblemAsync(moderatorResponse, HttpStatusCode.Forbidden);

        using var playerResponse = await PostAsync("/api/admin/cities", new { name = "Тест" }, player.AccessToken);
        await AssertProblemAsync(playerResponse, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateUpdateDeactivateSport_WorksAndIsAudited()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);

        using var created = await PostAsync("/api/admin/sports", new
        {
            code = "handball",
            name = "Гандбол",
            description = "7x7",
            iconName = "handball",
            sortOrder = 10,
            isActive = true
        }, admin.AccessToken);
        await AssertSuccessAsync(created, HttpStatusCode.Created);
        var sport = await TestJson.ReadRootAsync(created);
        var sportId = sport.GuidId("id");
        Assert.NotEqual(Guid.Empty, sportId);

        using var updated = await PutAsync($"/api/admin/sports/{sportId}", new
        {
            name = "Гандбол (обновлён)",
            isActive = true,
            sortOrder = 11
        }, admin.AccessToken);
        await AssertSuccessAsync(updated, HttpStatusCode.OK);
        Assert.Equal("Гандбол (обновлён)", (await TestJson.ReadRootAsync(updated)).Text("name"));

        using var deactivated = await DeleteAsync($"/api/admin/sports/{sportId}", admin.AccessToken);
        await AssertSuccessAsync(deactivated, HttpStatusCode.NoContent);

        var publicSports = await SendAndReadAsync(HttpMethod.Get, "/api/sports");
        Assert.DoesNotContain(publicSports.EnumerateArray(), item => item.GuidId("id") == sportId);

        await Fixture.WithDbAsync(async db =>
        {
            var stored = await db.Sports.SingleAsync(item => item.Id == sportId);
            Assert.False(stored.IsActive);
            Assert.True(await db.AuditLogs.AnyAsync(log =>
                log.EntityType == "Sport" && log.EntityId == sportId && log.Action.StartsWith("catalog.sport")));
        });
    }

    [Fact]
    public async Task CreateSport_WithDuplicateCode_Returns409()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);

        using var response = await PostAsync("/api/admin/sports", new
        {
            code = TestDataSeeder.VolleyballCode,
            name = "Дубликат"
        }, admin.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "CONFLICT");
    }

    [Fact]
    public async Task DeleteSport_UsedByGames_Returns409AndStaysActive()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var catalog = await GetCatalogAsync();

        using var response = await DeleteAsync($"/api/admin/sports/{catalog.SportId}", admin.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "CONFLICT");
        await Fixture.WithDbAsync(async db =>
            Assert.True((await db.Sports.SingleAsync(item => item.Id == catalog.SportId)).IsActive));
    }

    [Fact]
    public async Task SportLevels_CrudUnderSport()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var catalog = await GetCatalogAsync();

        using var created = await PostAsync($"/api/admin/sports/{catalog.SportId}/levels", new
        {
            name = "Professional",
            sortOrder = 9,
            isActive = true
        }, admin.AccessToken);
        await AssertSuccessAsync(created, HttpStatusCode.Created);
        var levelId = (await TestJson.ReadRootAsync(created)).GuidId("id");

        var levels = await SendAndReadAsync(HttpMethod.Get, $"/api/admin/sports/{catalog.SportId}/levels", null,
            admin.AccessToken);
        Assert.Contains(levels.EnumerateArray(), level => level.GuidId("id") == levelId);

        using var updated = await PutAsync($"/api/admin/sports/{catalog.SportId}/levels/{levelId}", new
        {
            name = "Pro",
            isActive = false
        }, admin.AccessToken);
        await AssertSuccessAsync(updated, HttpStatusCode.OK);

        var publicLevels = await SendAndReadAsync(HttpMethod.Get, $"/api/sports/{catalog.SportId}/levels");
        Assert.DoesNotContain(publicLevels.EnumerateArray(), level => level.GuidId("id") == levelId);
    }

    [Fact]
    public async Task CitiesAndVenues_CrudAndUsageGuard()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);

        using var cityCreated = await PostAsync("/api/admin/cities", new
        {
            name = "Казань",
            region = "Татарстан",
            isActive = true
        }, admin.AccessToken);
        await AssertSuccessAsync(cityCreated, HttpStatusCode.Created);
        var cityId = (await TestJson.ReadRootAsync(cityCreated)).GuidId("id");

        using var venueCreated = await PostAsync("/api/admin/venues", new
        {
            cityId,
            name = "Арена «Казань»",
            address = "ул. Спортивная, 1",
            isActive = true
        }, admin.AccessToken);
        await AssertSuccessAsync(venueCreated, HttpStatusCode.Created);
        var venueId = (await TestJson.ReadRootAsync(venueCreated)).GuidId("id");

        // The new city is used by the venue: physical removal is refused.
        using var deleteCity = await DeleteAsync($"/api/admin/cities/{cityId}", admin.AccessToken);
        await AssertProblemAsync(deleteCity, HttpStatusCode.Conflict, "CONFLICT");

        // Deactivation is allowed and hides the city from the public list.
        using var updateCity = await PutAsync($"/api/admin/cities/{cityId}", new { isActive = false },
            admin.AccessToken);
        await AssertSuccessAsync(updateCity, HttpStatusCode.OK);
        var publicCities = await SendAndReadAsync(HttpMethod.Get, "/api/cities?search=Казань");
        Assert.Empty(publicCities.EnumerateArray());

        // Unused venue can be deleted (deactivated).
        using var deleteVenue = await DeleteAsync($"/api/admin/venues/{venueId}", admin.AccessToken);
        await AssertSuccessAsync(deleteVenue, HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task CreateCity_WithoutName_Returns400()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);

        using var response = await PostAsync("/api/admin/cities", new { name = " " }, admin.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }
}
