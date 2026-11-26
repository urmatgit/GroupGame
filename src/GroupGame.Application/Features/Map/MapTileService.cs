using System.Collections.Concurrent;
using System.Net;
using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroupGame.Application.Features.Map;

/// <summary>
/// Серверный прокси тайлов OpenStreetMap: клиенты (веб/мобильный) загружают карту с нашего API,
/// поэтому браузеру не нужен прямой доступ в интернет и не нарушается CSP/mixed-content.
/// Есть память + диск .local/map-cache (рядом с приложением), ошибки внешней сети не ломают UI.
/// </summary>
public sealed class MapTileService
{
    private static readonly ConcurrentDictionary<string, byte[]> MemoryCache = new();
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptions<MapOptions> _options;
    private readonly ILogger<MapTileService> _logger;

    public MapTileService(IHttpClientFactory httpClientFactory, IOptions<MapOptions> options,
        ILogger<MapTileService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _logger = logger;
    }

    public MapOptions Options => _options.Value;

    public async Task<byte[]?> GetTileAsync(int zoom, int x, int y, CancellationToken cancellationToken)
    {
        var options = _options.Value;
        if (!MapTileMath.IsValid(zoom, x, y, options)) return null;

        var key = $"{zoom}/{x}/{y}";
        if (MemoryCache.TryGetValue(key, out var memoryTile)) return memoryTile;

        var cachePath = GetCachePath(options, zoom, x, y);
        if (cachePath is not null && File.Exists(cachePath))
        {
            try
            {
                var cached = await File.ReadAllBytesAsync(cachePath, cancellationToken);
                if (cached.Length > 0)
                {
                    Remember(key, cached, options);
                    return cached;
                }
            }
            catch (IOException)
            {
                // кэш не критичен — идём в сеть
            }
        }

        var url = MapTileMath.TileUrl(options.TileUrlTemplate, zoom, x, y);
        try
        {
            using var client = _httpClientFactory.CreateClient(MapModule.HttpClientName);
            using var response = await client.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Map tile {Z}/{X}/{Y} returned {Status}", zoom, x, y, (int)response.StatusCode);
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (bytes.Length == 0) return null;

            Remember(key, bytes, options);
            if (cachePath is not null)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
                    await File.WriteAllBytesAsync(cachePath, bytes, cancellationToken);
                }
                catch (IOException)
                {
                    // диск недоступен — обойдёмся памятью
                }
            }

            return bytes;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning("Map tile {Z}/{X}/{Y} unavailable: {Message}", zoom, x, y, exception.Message);
            return null;
        }
    }

    private static void Remember(string key, byte[] bytes, MapOptions options)
    {
        MemoryCache[key] = bytes;
        if (MemoryCache.Count > options.CacheSizeLimit)
        {
            MemoryCache.Clear();
            MemoryCache[key] = bytes;
        }
    }

    private static string? GetCachePath(MapOptions options, int zoom, int x, int y)
    {
        if (string.IsNullOrWhiteSpace(options.CacheDirectory)) return null;
        return Path.Combine(options.CacheDirectory!, zoom.ToString(), x.ToString(), $"{y}.png");
    }
}

/// <summary>Регистрация карты: настройки, прокси-клиент тайлов и сервис.</summary>
public sealed class MapModule : IDependencyModule
{
    public const string HttpClientName = "map-tiles";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MapOptions>(configuration.GetSection("Map"));

        services.AddHttpClient(HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(Math.Max(5, configuration.GetValue("Map:TimeoutSeconds", 15)));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("GroupGame/1.0 (local dev; map tile proxy)");
            client.DefaultRequestHeaders.Accept.ParseAdd("image/png,image/*;q=0.8");
        }).ConfigurePrimaryHttpMessageHandler(() =>
        {
            var handler = new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(10)
            };

            var proxyUrl = Environment.GetEnvironmentVariable("HTTPS_PROXY")
                           ?? Environment.GetEnvironmentVariable("HTTP_PROXY");
            if (!string.IsNullOrWhiteSpace(proxyUrl) && Uri.TryCreate(proxyUrl, UriKind.Absolute, out var proxyUri))
            {
                var proxy = new WebProxy(proxyUri.Host, proxyUri.Port)
                {
                    BypassList = new[] { "localhost", "127.0.0.1", "::1" }
                };
                if (!string.IsNullOrEmpty(proxyUri.UserInfo))
                {
                    var parts = proxyUri.UserInfo.Split(':', 2);
                    proxy.Credentials = new NetworkCredential(
                        Uri.UnescapeDataString(parts[0]),
                        parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty);
                }

                handler.Proxy = proxy;
                handler.UseProxy = true;
            }

            return handler;
        });

        services.AddSingleton<MapTileService>();
        services.AddSingleton<MapGeocodeService>();
    }
}
