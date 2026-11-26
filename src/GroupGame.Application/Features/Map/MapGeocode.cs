using System.Text.Json;

namespace GroupGame.Application.Features.Map;

/// <summary>Результат геокодирования адреса (Nominatim/OSM).</summary>
public sealed record GeocodeResultDto(string DisplayName, double Lat, double Lng);

/// <summary>Чистые функции геокодирования: построение URL и разбор ответа Nominatim. Покрыты unit-тестами.</summary>
public static class MapGeocode
{
    public static string BuildUrl(string template, string query) =>
        template.Replace("{q}", Uri.EscapeDataString(query.Trim()));

    /// <summary>
    /// Разбор ответа Nominatim search: массив объектов с display_name и строковыми lat/lon.
    /// Некорректный JSON или отсутствие полей не бросают исключение — просто пустой список.
    /// </summary>
    public static IReadOnlyList<GeocodeResultDto> Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<GeocodeResultDto>();
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return Array.Empty<GeocodeResultDto>();

            var result = new List<GeocodeResultDto>();
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var displayName = item.TryGetProperty("display_name", out var name) ? name.GetString() : null;
                if (string.IsNullOrWhiteSpace(displayName)) continue;
                if (!item.TryGetProperty("lat", out var latValue) ||
                    !item.TryGetProperty("lon", out var lonValue)) continue;
                if (!double.TryParse(latValue.GetString(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var lat)) continue;
                if (!double.TryParse(lonValue.GetString(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var lng)) continue;
                if (lat is < -90 or > 90 || lng is < -180 or > 180) continue;
                if (result.Count >= 10) break;
                result.Add(new GeocodeResultDto(displayName, Math.Round(lat, 6), Math.Round(lng, 6)));
            }

            return result;
        }
        catch (JsonException)
        {
            return Array.Empty<GeocodeResultDto>();
        }
    }
}
