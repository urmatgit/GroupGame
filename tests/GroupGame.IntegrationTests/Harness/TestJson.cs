using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace GroupGame.IntegrationTests.Harness;

/// <summary>JSON/DTO helpers shared by integration tests (tolerant to extra contract fields).</summary>
public static class TestJson
{
    public const string DefaultPassword = "QaPassw0rd!23";

    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static StringContent Body(object value) =>
        new(JsonSerializer.Serialize(value, Options), Encoding.UTF8, "application/json");

    /// <summary>Clones a serialized request body and adds/overrides one property (e.g. a spoofed id).</summary>
    public static Dictionary<string, object?> WithProperty(object body, string property, object? value)
    {
        var dictionary = JsonSerializer.SerializeToElement(body, Options).EnumerateObject()
            .ToDictionary(item => item.Name, item => (object?)item.Value.Clone());
        dictionary[property] = value;
        return dictionary;
    }

    public static async Task<JsonElement> ReadRootAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text)) return default;

        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    public static AuthSession ParseAuth(JsonElement root)
    {
        var accessToken = root.Text("accessToken");
        Assert.False(string.IsNullOrWhiteSpace(accessToken), "AuthResponse.accessToken is missing.");

        var refreshToken = root.Text("refreshToken");
        var user = root.Element("user");
        var userId = user.GuidId("id");
        var email = user.Text("email") ?? string.Empty;
        var roles = user.StringArray("roles");

        return new AuthSession(accessToken!, refreshToken, userId, email, roles);
    }

    public static GameSummary ParseGame(JsonElement root) => new(
        root.GuidId("id"),
        root.Text("name") ?? string.Empty,
        root.Text("status") ?? string.Empty,
        root.IntOr("maxPlayers", 0),
        root.IntOr("occupiedPlaces", 0),
        root.IntOr("waitlistCount", 0),
        root.IntOr("freePlaces", 0),
        root);

    public static ParticipantsSnapshot ParseParticipants(JsonElement root) => new(
        ParseParticipantArray(root, "main"),
        ParseParticipantArray(root, "waitlist"));

    private static IReadOnlyList<ParticipantInfo> ParseParticipantArray(JsonElement root, string property)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(property, out var array) ||
            array.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<ParticipantInfo>();
        }

        return array.EnumerateArray()
            .Select(item => new ParticipantInfo(
                item.GuidId("userId") == Guid.Empty ? item.GuidId("id") : item.GuidId("userId"),
                item.Text("status") ?? item.Text("participationStatus"),
                item.IntOrNull("queuePosition")))
            .ToArray();
    }

    // ---------- JsonElement extensions ----------

    public static JsonElement Element(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
            ? value
            : default;

    public static string? Text(this JsonElement element, string property)
    {
        var value = element.Element(property);
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    public static Guid GuidId(this JsonElement element, string property)
    {
        var text = element.Text(property);
        return Guid.TryParse(text, out var id) ? id : Guid.Empty;
    }

    public static int IntOr(this JsonElement element, string property, int fallback) =>
        int.TryParse(element.Text(property), out var value) ? value : fallback;

    public static int? IntOrNull(this JsonElement element, string property) =>
        int.TryParse(element.Text(property), out var value) ? value : null;

    public static decimal DecimalOr(this JsonElement element, string property, decimal fallback) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDecimal()
            : fallback;

    public static bool BoolOr(this JsonElement element, string property, bool fallback)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(property, out var value))
        {
            return fallback;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => bool.TryParse(value.GetString(), out var parsed) ? parsed : fallback,
            _ => fallback
        };
    }

    public static string[] StringArray(this JsonElement element, string property)
    {
        var value = element.Element(property);
        return value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToArray()
            : Array.Empty<string>();
    }
}

/// <summary>Session returned by <c>/api/auth/*</c> or issued directly through the JWT service.</summary>
public sealed record AuthSession(string AccessToken, string? RefreshToken, Guid UserId, string Email, string[] Roles);

/// <summary>Minimal game projection needed by the acceptance scenarios.</summary>
public sealed record GameSummary(Guid Id, string Name, string Status, int MaxPlayers, int OccupiedPlaces,
    int WaitlistCount, int FreePlaces, JsonElement Raw);

public sealed record ParticipantInfo(Guid UserId, string? Status, int? QueuePosition);

public sealed record ParticipantsSnapshot(IReadOnlyList<ParticipantInfo> Main, IReadOnlyList<ParticipantInfo> Waitlist)
{
    public int MainCount => Main.Count;
    public int WaitlistCount => Waitlist.Count;
}

/// <summary>Ids of the seeded catalogue entries, so tests can create games without hard-coded Guids.</summary>
public sealed record DemoCatalog(Guid SportId, Guid CityId, Guid VenueId, Guid LevelId);
