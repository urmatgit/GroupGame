using GroupGame.Application.Features.Catalog;
using GroupGame.Domain.Entities;
using Xunit;

namespace GroupGame.UnitTests.Catalog;

/// <summary>Unit tests for catalog DTO mapping (public and admin APIs share these shapes).</summary>
public sealed class CatalogMappingTests
{
    [Fact]
    public void Sport_MapsAllFields()
    {
        var sport = new Sport
        {
            Code = "volleyball",
            Name = "Волейбол",
            Description = "6x6",
            IconName = "volleyball",
            SortOrder = 3,
            IsActive = true
        };

        var dto = sport.ToDto();

        Assert.Equal(sport.Id, dto.Id);
        Assert.Equal("volleyball", dto.Code);
        Assert.Equal("Волейбол", dto.Name);
        Assert.Equal(3, dto.SortOrder);
        Assert.True(dto.IsActive);
    }

    [Fact]
    public void SportLevel_MapsSportForeignKey()
    {
        var sportId = Guid.NewGuid();
        var level = new SportLevel { SportId = sportId, Name = "Advanced", SortOrder = 2 };

        var dto = level.ToDto();

        Assert.Equal(sportId, dto.SportId);
        Assert.Equal("Advanced", dto.Name);
        Assert.Equal(2, dto.SortOrder);
    }

    [Fact]
    public void City_MapsCoordinates()
    {
        var city = new City { Name = "Москва", Region = "Москва", Latitude = 55.75, Longitude = 37.61 };

        var dto = city.ToDto();

        Assert.Equal("Москва", dto.Name);
        Assert.Equal(55.75, dto.Latitude);
        Assert.Equal(37.61, dto.Longitude);
    }

    [Fact]
    public void Venue_UsesProvidedCityName()
    {
        var venue = new Venue
        {
            CityId = Guid.NewGuid(),
            Name = "СК «Юность»",
            Address = "ул. Ленина, 12",
            IsActive = true
        };

        var dto = venue.ToDto("Москва");

        Assert.Equal("Москва", dto.CityName);
        Assert.Equal("СК «Юность»", dto.Name);
        Assert.True(dto.IsActive);
    }

    [Fact]
    public void Venue_FallsBackToEmptyCityNameWhenNavigationMissing()
    {
        var venue = new Venue { CityId = Guid.NewGuid(), Name = "Площадка", Address = "адрес" };

        var dto = venue.ToDto();

        Assert.Equal(string.Empty, dto.CityName);
    }
}
