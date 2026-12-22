using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Auth;

/// <summary>
/// Profile endpoints (ТЗ §5): own profile, update, sports profile, photo upload, public profile with
/// rating/attendance, my games, attendance summary and GDPR-style account deletion (anonymisation).
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class UserProfileTests : ApiTestBase
{
    public UserProfileTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    private static readonly byte[] TinyPng =
    {
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D
    };

    [Fact]
    public async Task GetMe_ReturnsProfileWithSportsCityAndAttendance()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        using var client = CreateApiClient(session.AccessToken);

        using var response = await client.GetAsync("/api/users/me");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var me = await TestJson.ReadRootAsync(response);

        Assert.Equal(TestDataSeeder.PlayerEmail, me.Text("email"));
        Assert.Equal("Павел", me.Text("firstName"));
        Assert.Equal("Игроков", me.Text("lastName"));
        Assert.Equal("Москва", me.Text("cityName"));
        Assert.Contains(SystemRoles.User, me.StringArray("roles"));
        Assert.True(me.BoolOr("emailConfirmed", false));
        Assert.True(me.Element("sports").GetArrayLength() >= 1);
        Assert.True(me.Element("attendance").ValueKind == JsonValueKind.Object);
        Assert.Equal(0, me.Element("attendance").IntOr("played", -1));
        Assert.Equal(1.0, me.Element("attendance").GetProperty("attendanceRate").GetDouble(), 3);
    }

    [Fact]
    public async Task UpdateMe_ChangesEditableFields()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        using var client = CreateApiClient(session.AccessToken);

        var catalog = await GetCatalogAsync();
        using var update = await client.PutAsync("/api/users/me", TestJson.Body(new
        {
            firstName = "Павел-Обновлённый",
            lastName = "Игроков",
            phoneNumber = "+7 999 123-45-67",
            cityId = catalog.CityId,
            preferredLanguage = "en"
        }));
        await AssertSuccessAsync(update, HttpStatusCode.OK);

        var updated = await TestJson.ReadRootAsync(update);
        Assert.Equal("Павел-Обновлённый", updated.Text("firstName"));
        Assert.Equal("+7 999 123-45-67", updated.Text("phoneNumber"));
        Assert.Equal("en", updated.Text("preferredLanguage"));
        Assert.Equal("Москва", updated.Text("cityName"));

        using var reread = await client.GetAsync("/api/users/me");
        var me = await TestJson.ReadRootAsync(reread);
        Assert.Equal("Павел-Обновлённый", me.Text("firstName"));
    }

    [Fact]
    public async Task UpdateMe_EmptyFirstName_ReturnsValidationError()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        using var client = CreateApiClient(session.AccessToken);

        using var response = await client.PutAsync("/api/users/me", TestJson.Body(new { firstName = "" }));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task UpdateSports_ReplacesProfileWithValidatedLevels()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        using var client = CreateApiClient(session.AccessToken);

        var catalog = await GetCatalogAsync();
        var footballId = await Fixture.WithDbAsync(async db =>
            await db.Sports.Where(sport => sport.Code == "football").Select(sport => sport.Id).SingleAsync());

        using var update = await client.PutAsync("/api/users/me/sports", TestJson.Body(new
        {
            sports = new object[]
            {
                new { sportId = catalog.SportId, levelId = catalog.LevelId },
                new { sportId = footballId, levelId = (Guid?)null }
            }
        }));
        await AssertSuccessAsync(update, HttpStatusCode.OK);

        var me = await TestJson.ReadRootAsync(update);
        Assert.Equal(2, me.Element("sports").GetArrayLength());
    }

    [Fact]
    public async Task UpdateSports_RejectsLevelOfAnotherSport()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        using var client = CreateApiClient(session.AccessToken);

        var catalog = await GetCatalogAsync();
        var footballId = await Fixture.WithDbAsync(async db =>
            await db.Sports.Where(sport => sport.Code == "football").Select(sport => sport.Id).SingleAsync());

        using var response = await client.PutAsync("/api/users/me/sports", TestJson.Body(new
        {
            sports = new object[] { new { sportId = footballId, levelId = catalog.LevelId } }
        }));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task UploadPhoto_StoresImageAndUpdatesProfile()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);

        using var response = await UploadPhotoAsync(session.AccessToken, TinyPng, "image/png", "avatar.png");
        await AssertSuccessAsync(response, HttpStatusCode.OK);

        var body = await TestJson.ReadRootAsync(response);
        var photoUrl = body.Text("photoUrl");
        Assert.False(string.IsNullOrWhiteSpace(photoUrl));
        Assert.StartsWith("/uploads/", photoUrl);

        using var client = CreateApiClient(session.AccessToken);
        using var meResponse = await client.GetAsync("/api/users/me");
        var me = await TestJson.ReadRootAsync(meResponse);
        Assert.Equal(photoUrl, me.Text("photoUrl"));
    }

    [Fact]
    public async Task UploadPhoto_RejectsNonImageContentType()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);

        using var response = await UploadPhotoAsync(session.AccessToken,
            Encoding.UTF8.GetBytes("not an image"), "text/plain", "notes.txt");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task UploadPhoto_RejectsFilesAboveFiveMegabytes()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var oversized = new byte[6 * 1024 * 1024];

        using var response = await UploadPhotoAsync(session.AccessToken, oversized, "image/png", "big.png");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task UploadPhoto_RejectsHtmlSpoofedAsImage()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var html = Encoding.UTF8.GetBytes("<html><body><script>alert(1)</script></body></html>");

        using var response = await UploadPhotoAsync(session.AccessToken, html, "image/png", "avatar.png");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task UploadPhoto_ReplacesOldFileOnDisk()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);

        using var first = await UploadPhotoAsync(session.AccessToken, TinyPng, "image/png", "first.png");
        await AssertSuccessAsync(first, HttpStatusCode.OK);
        var firstUrl = (await TestJson.ReadRootAsync(first)).Text("photoUrl");
        var firstPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", firstUrl.TrimStart('/'));
        Assert.True(File.Exists(firstPath), $"Uploaded file was not stored at {firstPath}");

        using var second = await UploadPhotoAsync(session.AccessToken, TinyPng, "image/png", "second.png");
        await AssertSuccessAsync(second, HttpStatusCode.OK);
        var secondUrl = (await TestJson.ReadRootAsync(second)).Text("photoUrl");
        Assert.NotEqual(firstUrl, secondUrl);
        Assert.False(File.Exists(firstPath));
    }

    [Fact]
    public async Task PublicProfile_ExposesRatingAndAttendanceButNoPrivateData()
    {
        var playerId = await GetUserIdAsync(TestDataSeeder.PlayerEmail);

        using var response = await GetAsync($"/api/users/{playerId}");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var profile = await TestJson.ReadRootAsync(response);

        Assert.Equal("Павел Игроков", profile.Text("displayName"));
        Assert.Equal("Москва", profile.Text("cityName"));
        Assert.False(profile.TryGetProperty("email", out _));
        Assert.False(profile.TryGetProperty("phoneNumber", out _));
        Assert.True(profile.Element("attendance").ValueKind == JsonValueKind.Object);
        Assert.True(profile.Element("sports").GetArrayLength() >= 1);
    }

    [Fact]
    public async Task PublicProfile_UnknownUser_ReturnsNotFound()
    {
        using var response = await GetAsync($"/api/users/{Guid.NewGuid()}");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task MyGames_OrganizerUpcoming_ContainsFutureGames()
    {
        var session = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        using var client = CreateApiClient(session.AccessToken);

        using var response = await client.GetAsync("/api/users/me/games?role=organizer&scope=upcoming&page=1&pageSize=50");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var page = await TestJson.ReadRootAsync(response);

        var names = page.Element("items").EnumerateArray().Select(item => item.Text("name")).ToList();
        Assert.Contains(TestDataSeeder.DemoOpenGameName, names);
        Assert.Contains(TestDataSeeder.DemoFreeGameName, names);
        Assert.DoesNotContain(TestDataSeeder.DemoCancelledGameName, names);
        Assert.All(page.Element("items").EnumerateArray(),
            item => Assert.Equal("organizer", item.Text("role")));
    }

    [Fact]
    public async Task MyGames_PlayerPast_ContainsCompletedGame()
    {
        var session = await IssueSessionAsync(TestDataSeeder.Player2Email);
        using var client = CreateApiClient(session.AccessToken);

        using var response = await client.GetAsync("/api/users/me/games?role=player&scope=past&page=1&pageSize=50");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var page = await TestJson.ReadRootAsync(response);

        var names = page.Element("items").EnumerateArray().Select(item => item.Text("name")).ToList();
        Assert.Contains(TestDataSeeder.DemoCompletedGameName, names);
    }

    [Fact]
    public async Task AttendanceSummary_CountsSeededAttendance()
    {
        var session = await IssueSessionAsync(TestDataSeeder.Player2Email);
        using var client = CreateApiClient(session.AccessToken);

        using var response = await client.GetAsync("/api/users/me/attendance-summary");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var summary = await TestJson.ReadRootAsync(response);

        Assert.Equal(1, summary.IntOr("played", 0));
        Assert.Equal(1, summary.IntOr("attended", 0));
        Assert.Equal(0, summary.IntOr("noShow", 0));
        Assert.Equal(1.0, summary.GetProperty("attendanceRate").GetDouble(), 3);
    }

    [Fact]
    public async Task DeleteAccount_AnonymisesPersonalDataAndRevokesSessions()
    {
        var email = NewEmail();
        var session = await RegisterAsync(email);
        using var client = CreateApiClient(session.AccessToken);

        using var delete = await client.DeleteAsync("/api/users/me");
        await AssertSuccessAsync(delete, HttpStatusCode.NoContent);

        // Sessions are revoked.
        using var refresh = await PostAsync("/api/auth/refresh", new { refreshToken = session.RefreshToken });
        await AssertProblemAsync(refresh, HttpStatusCode.Unauthorized, "UNAUTHORIZED");

        // Credentials no longer work.
        using var login = await PostAsync("/api/auth/login",
            new { email, password = TestJson.DefaultPassword });
        await AssertProblemAsync(login, HttpStatusCode.Unauthorized, "UNAUTHORIZED");

        // Public profile disappears.
        using var profile = await GetAsync($"/api/users/{session.UserId}");
        await AssertProblemAsync(profile, HttpStatusCode.NotFound, "NOT_FOUND");

        // Personal data is irreversibly overwritten, the row itself stays for referential integrity.
        var anonymised = await Fixture.WithDbAsync(async db => await db.Users
            .AsNoTracking()
            .Where(user => user.Id == session.UserId)
            .Select(user => new { user.Email, user.FirstName, user.PhoneNumber, user.Status, user.DeletedAt })
            .SingleAsync());

        Assert.EndsWith("@deleted.local", anonymised.Email);
        Assert.Equal("Удалённый", anonymised.FirstName);
        Assert.Null(anonymised.PhoneNumber);
        Assert.Equal(AccountStatus.Deleted, anonymised.Status);
        Assert.NotNull(anonymised.DeletedAt);
    }

    private async Task<HttpResponseMessage> UploadPhotoAsync(string accessToken, byte[] content,
        string contentType, string fileName)
    {
        using var client = CreateApiClient(accessToken);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);

        return await client.PostAsync("/api/users/me/photo", form);
    }
}
