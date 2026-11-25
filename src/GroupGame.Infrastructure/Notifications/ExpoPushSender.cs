using System.Net.Http.Json;
using System.Text.Json;
using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroupGame.Infrastructure.Notifications;

/// <summary>
/// Sends messages through the Expo Push API (https://exp.host/--/api/v2/push/send).
/// When <see cref="PushOptions.ExpoAccessToken"/> is not configured the sender is a no-op with an
/// informational log: local development keeps in-app notifications and the dispatcher state machine
/// fully functional without external network calls (docs/ARCHITECTURE.md §10).
/// </summary>
public sealed class ExpoPushSender : IPushSender
{
    /// <summary>Expo accepts at most 100 messages per request.</summary>
    private const int MaxBatchSize = 100;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient;
    private readonly PushOptions _options;
    private readonly ILogger<ExpoPushSender> _logger;

    public ExpoPushSender(HttpClient httpClient, IOptions<PushOptions> options, ILogger<ExpoPushSender> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(IReadOnlyCollection<string> pushTokens, string title, string body,
        IReadOnlyDictionary<string, string>? data = null, CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
        {
            _logger.LogInformation(
                "Push не отправлен: Push:ExpoAccessToken не задан (no-op). Получателей: {Count}, «{Title}»",
                pushTokens.Count, title);
            return;
        }

        var tokens = pushTokens
            .Where(t => !string.IsNullOrWhiteSpace(t) && LooksLikeExpoToken(t))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (tokens.Length == 0)
        {
            _logger.LogDebug("Push не отправлен: нет валидных Expo-токенов устройства");
            return;
        }

        var endpoint = string.IsNullOrWhiteSpace(_options.ExpoEndpoint)
            ? "https://exp.host/--/api/v2/push/send"
            : _options.ExpoEndpoint;

        var totalErrors = 0;
        foreach (var chunk in tokens.Chunk(MaxBatchSize))
        {
            var payload = chunk.Select(token => new ExpoMessage(
                token, title, body, data, "default", "high")).ToArray();

            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(payload, options: JsonOptions)
            };
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            request.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip, deflate");
            request.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _options.ExpoAccessToken);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await SafeReadAsync(response, cancellationToken);
                _logger.LogWarning("Expo Push API вернул {Status}: {Body}", (int)response.StatusCode, errorBody);
                throw new HttpRequestException(
                    $"Expo Push API вернул {(int)response.StatusCode} {response.ReasonPhrase}.");
            }

            var tickets = await ReadTicketsAsync(response, cancellationToken);
            var failed = tickets.Count(t => t.IsError);
            totalErrors += failed;
            if (failed > 0)
            {
                _logger.LogWarning("Expo Push API: {Failed} из {Total} сообщений отклонены (tickets)", failed,
                    tickets.Count);
            }
        }

        if (totalErrors > 0 && totalErrors >= tokens.Length)
        {
            // Every ticket failed: retry with backoff (the dispatcher caps attempts and parks the row).
            throw new InvalidOperationException("Expo Push API отклонил все сообщения пачки.");
        }
    }

    private static bool LooksLikeExpoToken(string token) =>
        token.StartsWith("ExponentPushToken[", StringComparison.Ordinal)
        || token.StartsWith("ExpoPushToken[", StringComparison.Ordinal);

    private static async Task<string> SafeReadAsync(HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            return text.Length > 500 ? text[..500] : text;
        }
        catch (Exception)
        {
            return "<не удалось прочитать тело ответа>";
        }
    }

    private static async Task<IReadOnlyList<ExpoTicket>> ReadTicketsAsync(HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<ExpoTicket>();
            }

            var result = new List<ExpoTicket>();
            foreach (var ticket in data.EnumerateArray())
            {
                var status = ticket.TryGetProperty("status", out var statusElement)
                    ? statusElement.GetString()
                    : null;
                result.Add(new ExpoTicket(!string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase)));
            }

            return result;
        }
        catch (JsonException)
        {
            // A successful HTTP call with an unexpected body is treated as best-effort delivery.
            return Array.Empty<ExpoTicket>();
        }
    }

    private sealed record ExpoMessage(
        string To,
        string Title,
        string Body,
        IReadOnlyDictionary<string, string>? Data,
        string Sound,
        string Priority);

    private sealed record ExpoTicket(bool IsError);
}
