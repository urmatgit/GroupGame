using GroupGame.Application.Features.Map;
using Xunit;

namespace GroupGame.UnitTests.Map;

/// <summary>Математика тайлов карты: границы координат, URL и ограничение широты.</summary>
public sealed class MapTileMathTests
{
    private static MapOptions Options() => new()
    {
        Enabled = true,
        MinZoom = 2,
        MaxZoom = 18,
        TileUrlTemplate = "https://tile.openstreetmap.org/{z}/{x}/{y}.png"
    };

    [Theory]
    [InlineData(2, 0, 0, true)]
    [InlineData(2, 3, 3, true)]
    [InlineData(2, 4, 0, false)]
    [InlineData(2, 0, 4, false)]
    [InlineData(-1, 0, 0, false)]
    [InlineData(19, 0, 0, false)]
    [InlineData(18, 262143, 262143, true)]
    public void IsValid_ChecksZoomAndTileBounds(int zoom, int x, int y, bool expected) =>
        Assert.Equal(expected, MapTileMath.IsValid(zoom, x, y, Options()));

    [Fact]
    public void IsValid_DisabledMapRejectsTiles()
    {
        var options = Options();
        options.Enabled = false;
        Assert.False(MapTileMath.IsValid(10, 1, 1, options));
    }

    [Fact]
    public void TileUrl_ReplacesPlaceholders()
    {
        Assert.Equal("https://tile.openstreetmap.org/12/2476/1280.png",
            MapTileMath.TileUrl("https://tile.openstreetmap.org/{z}/{x}/{y}.png", 12, 2476, 1280));
        Assert.Equal("https://a.example.com/5/1/2.png",
            MapTileMath.TileUrl("https://{s}.example.com/{z}/{x}/{y}.png", 5, 1, 2));
    }

    [Theory]
    [InlineData(90, 85.05112878)]
    [InlineData(-90, -85.05112878)]
    [InlineData(55.75, 55.75)]
    public void ClampLatitude_LimitsMercator(double input, double expected) =>
        Assert.Equal(expected, MapTileMath.ClampLatitude(input), 5);
}
