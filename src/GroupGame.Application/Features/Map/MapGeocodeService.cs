using System.Collections.Concurrent;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Cqrs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroupGame.Application.Features.Map;

/// <summary>Геокодирование адреса (чтение): показывает точку площадки на карте по адресу.</summary>
public sealed record GeocodeQuery(string Query) : IQuery<IReadOnlyList<GeocodeResultDto>>;

/// <summary>
/// Обработчик геокодирования через Nominatim (OSM). Результаты кэшируются в памяти,
/// ошибки внешней сети не ломают форму (возвращается пустой список).
/// </summary>
public sealed class GeocodeQueryHandler : IQueryHandler<GeocodeQuery, IReadOnlyList<GeocodeResultDto>>
{
    private static readonly ConcurrentDictionary<string, (DateTimeOffset At, IReadOnlyList<GeocodeResultDto> Items)> Cache = new();
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptions<MapOptions> _options;
    private readonly IClock _clock;
    private readonly ILogger<GeocodeQueryHandler> _logger;

    public GeocodeQueryHandler(IHttpClientFactory httpClientFactory, IOptions<MapOptions> options,
        IClock clock, ILogger<GeocodeQueryHandler> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _clock = clock;
        _logger = logger;
    }

    public async Task<IReadOnlyList<GeocodeResultDto>> HandleAsync(GeocodeQuery query,
        CancellationToken cancellationToken)
    {
        var options = _options.Value;
        if (!options.Enabled || string.IsNullOrWhiteSpace(query.Query)) return Array.Empty<GeocodeResultDto>();
        var normalized = query.Query.Trim();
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
