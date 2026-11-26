using GroupGame.Application.Features.Map;
using Xunit;

namespace GroupGame.UnitTests.Map;

/// <summary>Геокодирование адресов: построение запроса к Nominatim и разбор ответа.</summary>
public sealed class MapGeocodeTests
{
    private const string Template = "https://nominatim.openstreetmap.org/search?format=jsonv2&limit=5&q={q}";

    [Fact]
    public void BuildUrl_EscapesQuery()
    {
        var url = MapGeocode.BuildUrl(Template, "ул. Тверская, 1");
        Assert.StartsWith("https://nominatim.openstreetmap.org/search?format=jsonv2&limit=5&q=", url);
        Assert.Contains("%D1%83%D0%BB", url); // percent-encoded UTF-8
        Assert.DoesNotContain(" ", url);
    }

    [Fact]
    public void BuildUrl_TrimsQuery()
    {
        var url = MapGeocode.BuildUrl(Template, "  Москва  ");
        Assert.EndsWith("q=%D0%9C%D0%BE%D1%81%D0%BA%D0%B2%D0%B0", url);
    }

    [Fact]
    public void Parse_ReadsNominatimItems()
    {
        const string json = """
        [
          { "display_name": "Москва, Россия", "lat": "55.755826", "lon": "37.617300" },
          { "display_name": "Санкт-Петербург, Россия", "lat": "59.938784", "lon": "30.314997" }
        ]
        """;

        var items = MapGeocode.Parse(json);

        Assert.Equal(2, items.Count);
        Assert.Equal("Москва, Россия", items[0].DisplayName);
        Assert.Equal(55.755826, items[0].Lat, 6);
        Assert.Equal(37.6173, items[0].Lng, 6);
    }

    [Fact]
    public void Parse_SkipsBrokenItemsAndClampsCount()
    {
        Assert.Empty(MapGeocode.Parse("not a json"));
        Assert.Empty(MapGeocode.Parse("{}"));
        Assert.Empty(MapGeocode.Parse(""));
        Assert.Empty(MapGeocode.Parse("""[{ "display_name": "Без координат" }]"""));
        Assert.Empty(MapGeocode.Parse("""[{ "display_name": "Вне диапазона", "lat": "120", "lon": "37" }]"""));
    }
}
