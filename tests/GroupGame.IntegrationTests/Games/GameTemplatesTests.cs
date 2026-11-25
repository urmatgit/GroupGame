using System.Net;
using System.Text.Json;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Games;

/// <summary>Recurring templates: entitlement, pause, idempotent generation (ТЗ §8, §21).</summary>
[Collection(TestDatabase.Collection)]
public sealed class GameTemplatesTests : GamesTestBase
{
    public GameTemplatesTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    private async Task<JsonElement> CreateTemplateAsync(string accessToken, string? name = null,
        int occurrences = 5, string startTimeLocal = "18:00:00")
    {
        var catalog = await GetCatalogAsync();
        using var response = await PostAsync("/api/game-templates", new
        {
            sportId = catalog.SportId,
            name = name ?? $"QA-шаблон {Guid.NewGuid():N}",
            levelId = catalog.LevelId,
            venueId = catalog.VenueId,
            durationMinutes = 120,
            startTimeLocal,
            recurrence = "Daily",
            daysOfWeek = Array.Empty<int>(),
            startDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1).ToString("yyyy-MM-dd"),
            occurrencesCount = occurrences,
            maxPlayers = 8,
            priceAmount = 500m,
            currency = "RUB",
            timeZoneId = "Europe/Moscow",
            visibility = "Public",
            cancellationDeadlineHours = 3
        }, accessToken);

        await AssertSuccessAsync(response, HttpStatusCode.Created);
        return await TestJson.ReadRootAsync(response);
    }

    [Fact]
    public async Task Template_Create_RequiresCreateRecurringGameEntitlement()
    {
        var organizer = await OrganizerAsync();
        var template = await CreateTemplateAsync(organizer.AccessToken);
        Assert.True(template.IntOr("generatedCount", 0) > 0);

        var user = await CreateUserDirectAsync("no-template-entitlement");
        var catalog = await GetCatalogAsync();
        using var response = await PostAsync("/api/game-templates", new
        {
            sportId = catalog.SportId,
            name = "Шаблон без прав",
            venueId = catalog.VenueId,
            durationMinutes = 120,
            startTimeLocal = "18:00:00",
            recurrence = "Daily",
            startDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1).ToString("yyyy-MM-dd"),
            maxPlayers = 8,
            priceAmount = 0m,
            currency = "RUB",
            timeZoneId = "Europe/Moscow",
            visibility = "Public"
        }, user.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "ENTITLEMENT_REQUIRED");
    }

    [Fact]
    public async Task Template_GenerationIsIdempotent()
    {
        var organizer = await OrganizerAsync();
        var template = await CreateTemplateAsync(organizer.AccessToken, occurrences: 5);
        var templateId = template.GuidId("id");

        var generatedAfterCreate = await CountTemplateGamesAsync(templateId);
        Assert.Equal(5, generatedAfterCreate);

        for (var run = 0; run < 2; run++)
        {
            using var response = await PostAsync($"/api/game-templates/{templateId}/generate", new { },
                organizer.AccessToken);
            await AssertSuccessAsync(response, HttpStatusCode.OK);
            var body = await TestJson.ReadRootAsync(response);
            Assert.Equal(0, body.IntOr("created", -1));
        }

        Assert.Equal(generatedAfterCreate, await CountTemplateGamesAsync(templateId));

        var duplicateSlots = await Fixture.WithDbAsync(async db => await db.Games.AsNoTracking()
            .Where(game => game.TemplateId == templateId)
            .GroupBy(game => game.StartDateTimeUtc)
            .CountAsync(group => group.Count() > 1));
        Assert.Equal(0, duplicateSlots);
    }

    [Fact]
    public async Task Template_PauseStopsGenerationOfFutureInstances()
    {
        var organizer = await OrganizerAsync();
        var template = await CreateTemplateAsync(organizer.AccessToken, occurrences: 5);
        var templateId = template.GuidId("id");
        var before = await CountTemplateGamesAsync(templateId);

        using var pause = await PostAsync($"/api/game-templates/{templateId}/pause", new { paused = true },
            organizer.AccessToken);
        await AssertSuccessAsync(pause, HttpStatusCode.OK);
        var paused = await TestJson.ReadRootAsync(pause);
        Assert.Equal("paused", paused.Text("status"), StringComparer.OrdinalIgnoreCase);

        using var generate = await PostAsync($"/api/game-templates/{templateId}/generate", new { },
            organizer.AccessToken);
        await AssertSuccessAsync(generate, HttpStatusCode.OK);
        var body = await TestJson.ReadRootAsync(generate);
        Assert.Equal(0, body.IntOr("created", -1));
        Assert.Equal(before, await CountTemplateGamesAsync(templateId));
    }

    [Fact]
    public async Task Template_DeleteArchivesInsteadOfLosingHistory()
    {
        var organizer = await OrganizerAsync();
        var template = await CreateTemplateAsync(organizer.AccessToken, occurrences: 3);
        var templateId = template.GuidId("id");

        using var delete = await DeleteAsync($"/api/game-templates/{templateId}", organizer.AccessToken);
        await AssertSuccessAsync(delete, HttpStatusCode.NoContent);

        using var get = await GetAsync($"/api/game-templates/{templateId}", organizer.AccessToken);
        await AssertSuccessAsync(get, HttpStatusCode.OK);
        var archived = await TestJson.ReadRootAsync(get);
        Assert.Equal("archived", archived.Text("status"), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(3, await CountTemplateGamesAsync(templateId));
    }

    [Fact]
    public async Task Template_List_ShowsOwnTemplates_AndAdministratorSeesEverything()
    {
        var organizer = await OrganizerAsync();
        var template = await CreateTemplateAsync(organizer.AccessToken, name: "Свой шаблон");
        var player2 = await PlayerAsync(2);
        var admin = await AdminAsync();

        using var own = await GetAsync("/api/game-templates", organizer.AccessToken);
        await AssertSuccessAsync(own, HttpStatusCode.OK);
        var ownRoot = await TestJson.ReadRootAsync(own);
        Assert.Contains(ownRoot.Element("items").EnumerateArray(),
            item => item.GuidId("id") == template.GuidId("id"));

        using var other = await GetAsync("/api/game-templates", player2.AccessToken);
        await AssertSuccessAsync(other, HttpStatusCode.OK);
        var otherRoot = await TestJson.ReadRootAsync(other);
        Assert.DoesNotContain(otherRoot.Element("items").EnumerateArray(),
            item => item.GuidId("id") == template.GuidId("id"));

        using var adminList = await GetAsync("/api/game-templates", admin.AccessToken);
        await AssertSuccessAsync(adminList, HttpStatusCode.OK);
        var adminRoot = await TestJson.ReadRootAsync(adminList);
        Assert.Contains(adminRoot.Element("items").EnumerateArray(),
            item => item.GuidId("id") == template.GuidId("id"));
    }

    [Fact]
    public async Task TemplateGeneration_JobProcessesActiveTemplatesIdempotently()
    {
        var catalog = await GetCatalogAsync();
        var organizerUserId = await GetUserIdAsync(TestDataSeeder.PlayerEmail);
        var templateId = Guid.NewGuid();
        await Fixture.WithDbAsync(async db =>
        {
            var venue = await db.Venues.AsNoTracking()
                .SingleAsync(item => item.Name == TestDataSeeder.MoscowVenueName);
            db.GameTemplates.Add(new GameTemplate
            {
                Id = templateId,
                OrganizerId = organizerUserId,
                SportId = catalog.SportId,
                VenueId = venue.Id,
                CityId = venue.CityId,
                LevelId = catalog.LevelId,
                Name = "Шаблон для job-теста",
                DurationMinutes = 120,
                StartTimeLocal = new TimeOnly(18, 0),
                Recurrence = RecurrenceType.Daily,
                StartDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1),
                OccurrencesCount = 3,
                MaxPlayers = 8,
                PriceAmount = 500m,
                Currency = "RUB",
                TimeZoneId = "Europe/Moscow",
                Visibility = GameVisibility.Public,
                CancellationDeadlineHours = 3,
                Status = TemplateStatus.Active
            });
            await db.SaveChangesAsync();
        });

        var firstRun = await RunTemplateGenerationAsync();
        Assert.Equal(3, firstRun);
        Assert.Equal(3, await CountTemplateGamesAsync(templateId));

        var secondRun = await RunTemplateGenerationAsync();
        Assert.Equal(0, secondRun);
        Assert.Equal(3, await CountTemplateGamesAsync(templateId));
    }

    private async Task<int> CountTemplateGamesAsync(Guid templateId) => await Fixture.WithDbAsync(async db =>
        await db.Games.AsNoTracking().CountAsync(game => game.TemplateId == templateId));
}
