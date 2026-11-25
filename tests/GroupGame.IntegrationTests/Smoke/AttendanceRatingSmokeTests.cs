using System.Net;
using System.Text.Json;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Xunit;

namespace GroupGame.IntegrationTests.Smoke;

/// <summary>
/// Acceptance scenarios §12/§13: attendance is marked only by the organizer after completion, and
/// ratings can be submitted only by confirmed participants while the ratings window is open.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AttendanceRatingSmokeTests : ApiTestBase
{
    public AttendanceRatingSmokeTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Attendance_ByOrganizerAfterCompletion_IsStoredAndReturned()
    {
        var gameId = await CreateGameDirectAsync(GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddDays(-2));
        var organizer = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);
        await AddParticipantDirectAsync(gameId, player.UserId);

        using var response = await MarkAttendanceAsync(gameId, organizer.AccessToken,
            (player.UserId, AttendanceStatus.Attended));
        await AssertSuccessAsync(response, HttpStatusCode.OK);

        var summary = await SendAndReadAsync(HttpMethod.Get, $"/api/games/{gameId}/attendance", null,
            organizer.AccessToken);
        var mark = summary.Element("marks").ValueKind == JsonValueKind.Array
            ? summary.Element("marks").EnumerateArray()
                .FirstOrDefault(item => item.GuidId("userId") == player.UserId)
            : default;

        Assert.Equal(JsonValueKind.Object, mark.ValueKind);
        Assert.Equal("attended", mark.Text("status"), ignoreCase: true);
    }

    [Fact]
    public async Task Attendance_ByNonOrganizer_IsForbidden()
    {
        var gameId = await CreateGameDirectAsync(GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddDays(-2));
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);
        await AddParticipantDirectAsync(gameId, player.UserId);

        using var response = await MarkAttendanceAsync(gameId, player.AccessToken,
            (player.UserId, AttendanceStatus.NoShow));

        Assert.True(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized,
            $"Отметка посещаемости не организатором должна давать 403, получен {(int)response.StatusCode}.");
    }

    [Fact]
    public async Task Attendance_ForActiveGame_IsRejected()
    {
        var organizer = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var game = await CreateGameAsync(organizer.AccessToken, maxPlayers: 4);

        using (var join = await JoinAsync(game.Id, player.AccessToken))
        {
            await AssertSuccessAsync(join, HttpStatusCode.Created);
        }

        using var response = await MarkAttendanceAsync(game.Id, organizer.AccessToken,
            (player.UserId, AttendanceStatus.Attended));

        Assert.True((int)response.StatusCode is >= 400 and < 500,
            $"Отметка посещаемости до завершения игры должна отклоняться 4xx, получен {(int)response.StatusCode}.");
    }

    [Fact]
    public async Task Rating_ByParticipant_CanBeSubmittedOnce()
    {
        // Seeded completed game: player2/player3 attended, the ratings window is already open.
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoCompletedGameName);
        var organizer = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);

        using var response = await SubmitRatingsAsync(gameId, player.AccessToken,
            (organizer.UserId, 5, "Отличная организация"));

        await AssertSuccessAsync(response, HttpStatusCode.OK, HttpStatusCode.Created);
        var result = await TestJson.ReadRootAsync(response);
        Assert.True(result.IntOr("created", 0) >= 1,
            $"Ожидалась хотя бы одна созданная оценка, ответ: {result.GetRawText()}");

        // Ratings become visible once the window is open.
        var ratings = await GetGameRatingsAsync(gameId, organizer.AccessToken);
        var visible = ratings.Element("items").ValueKind == JsonValueKind.Array
            ? ratings.Element("items").GetArrayLength()
            : ratings.ValueKind == JsonValueKind.Array
                ? ratings.GetArrayLength()
                : 0;
        Assert.True(visible >= 1, "После раскрытия окна оценка должна быть видна.");
    }

    [Fact]
    public async Task Rating_DuplicateAndSelfRatings_AreRejected()
    {
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoCompletedGameName);
        var organizer = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);

        using (var first = await SubmitRatingsAsync(gameId, player.AccessToken, (organizer.UserId, 4, null)))
        {
            await AssertSuccessAsync(first, HttpStatusCode.OK, HttpStatusCode.Created);
        }

        using var duplicate = await SubmitRatingsAsync(gameId, player.AccessToken, (organizer.UserId, 5, null));
        Assert.True((int)duplicate.StatusCode is >= 400 and < 500,
            $"Повторная оценка должна отклоняться 4xx, получен {(int)duplicate.StatusCode}.");

        using var selfRating = await SubmitRatingsAsync(gameId, player.AccessToken, (player.UserId, 5, null));
        Assert.True((int)selfRating.StatusCode is >= 400 and < 500,
            $"Самооценка должна отклоняться 4xx, получен {(int)selfRating.StatusCode}.");
    }

    [Fact]
    public async Task Rating_ForActiveGame_IsRejected()
    {
        var organizer = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var game = await CreateGameAsync(organizer.AccessToken, maxPlayers: 4);

        using (var join = await JoinAsync(game.Id, player.AccessToken))
        {
            await AssertSuccessAsync(join, HttpStatusCode.Created);
        }

        using var response = await SubmitRatingsAsync(game.Id, player.AccessToken, (organizer.UserId, 5, null));

        Assert.True((int)response.StatusCode is >= 400 and < 500,
            $"Оценка до завершения игры должна отклоняться 4xx, получен {(int)response.StatusCode}.");
    }
}
