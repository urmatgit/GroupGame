namespace GroupGame.Application.Features.Map;

/// <summary>Настройки карты (тайловый прокси: OpenStreetMap через сервер, чтобы клиенты не ходили во внешнюю сеть).</summary>
public sealed class MapOptions
{
    public bool Enabled { get; set; } = true;
    public string TileUrlTemplate { get; set; } = "https://tile.openstreetmap.org/{z}/{x}/{y}.png";
    public string Attribution { get; set; } = "© OpenStreetMap contributors";
    public int MinZoom { get; set; } = 2;
    public int MaxZoom { get; set; } = 18;
    public string? CacheDirectory { get; set; }
    public int CacheSizeLimit { get; set; } = 2000;
    public int TimeoutSeconds { get; set; } = 15;
    public string GeocodeUrlTemplate { get; set; } =
        "https://nominatim.openstreetmap.org/search?format=jsonv2&limit=5&q={q}";
    public int GeocodeCacheMinutes { get; set; } = 1440;
}

/// <summary>Чистая математика тайлов: валидация и построение URL. Покрыта unit-тестами.</summary>
public static class MapTileMath
{
    public static bool IsValid(int zoom, int x, int y, MapOptions options)
    {
        if (!options.Enabled) return false;
        if (zoom < options.MinZoom || zoom > options.MaxZoom) return false;
        if (x < 0 || y < 0) return false;
        var tiles = 1L << zoom;
        return x < tiles && y < tiles;
    }

    public static string TileUrl(string template, int zoom, int x, int y) =>
        template
            .Replace("{z}", zoom.ToString())
            .Replace("{x}", x.ToString())
            .Replace("{y}", y.ToString())
            .Replace("{s}", "a");

    /// <summary>Ограничение широты для Web Mercator (±85.05112878).</summary>
    public static double ClampLatitude(double latitude) =>
        Math.Clamp(latitude, -85.05112878, 85.05112878);
}
