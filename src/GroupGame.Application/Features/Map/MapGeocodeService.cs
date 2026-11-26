using System.Collections.Concurrent;
using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroupGame.Application.Features.Map;

/// <summary>
/// Геокодирование адресов через Nominatim (OSM) — используется, чтобы показать площадку на карте,
/// когда у неё есть только адрес, и чтобы сразу открыть карту в точке из адреса при выборе координат.
/// Результаты кэшируются в памяти, ошибки внешней сети не ломают форму (пустой список).
/// </summary>
public sealed class MapGeocodeService
{
    private static readonly ConcurrentDictionary<string, (DateTimeOffset At, IReadOnlyList<GeocodeResultDto> Items)> Cache = new();
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptions<MapOptions> _options;
    private readonly IClock _clock;
    private readonly ILogger<MapGeocodeService> _logger;

    public MapGeocodeService(IHttpClientFactory httpClientFactory, IOptions<MapOptions> options,
        IClock clock, ILogger<MapGeocodeService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _clock = clock;
        _logger = logger;
    }

    public async Task<IReadOnlyList<GeocodeResultDto>> SearchAsync(string query,
        CancellationToken cancellationToken = default)
    {
        var options = _options.Value;
        if (!options.Enabled || string.IsNullOrWhiteSpace(query)) return Array.Empty<GeocodeResultDto>();
        var normalized = query.Trim();
        if (normalized.Length < 3) return Array.Empty<GeocodeResultDto>();

        if (Cache.TryGetValue(normalized, out var cached) &&
            _clock.UtcNow - cached.At < TimeSpan.FromMinutes(Math.Max(1, options.GeocodeCacheMinutes)))
        {
            return cached.Items;
        }

        try
        {
            using var client = _httpClientFactory.CreateClient(MapModule.HttpClientName);
            var url = MapGeocode.BuildUrl(options.GeocodeUrlTemplate, normalized);
            using var response = await client.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Geocode '{Query}' returned {Status}", normalized, (int)response.StatusCode);
                return Array.Empty<GeocodeResultDto>();
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var items = MapGeocode.Parse(json);
            Cache[normalized] = (_clock.UtcNow, items);
            return items;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning("Geocode '{Query}' unavailable: {Message}", normalized, exception.Message);
            return Array.Empty<GeocodeResultDto>();
        }
    }
}
