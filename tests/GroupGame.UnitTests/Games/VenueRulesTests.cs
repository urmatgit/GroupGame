using GroupGame.Domain.Entities;
using GroupGame.Domain.Rules;
using Xunit;

namespace GroupGame.UnitTests.Games;

/// <summary>Правила площадок: пересечение интервалов игр и доступ к личным залам организатора.</summary>
public sealed class VenueRulesTests
{
    private static Venue VenueWithOwner(Guid? ownerUserId) => new()
    {
        Id = Guid.NewGuid(),
        CityId = Guid.NewGuid(),
        Name = "Зал",
        Address = "Адрес",
        OwnerUserId = ownerUserId
    };

    [Fact]
    public void Overlaps_DetectsIntersection()
    {
        var start = new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

        Assert.True(VenueRules.Overlaps(start, start.AddHours(2), start.AddMinutes(30), start.AddHours(1)));
        Assert.True(VenueRules.Overlaps(start, start.AddHours(2), start, start.AddHours(2)));
        Assert.True(VenueRules.Overlaps(start, start.AddHours(2), start.AddHours(1), start.AddHours(3)));
        Assert.True(VenueRules.Overlaps(start, start.AddHours(2), start.AddMinutes(-30), start.AddMinutes(30)));
    }

    [Fact]
    public void Overlaps_AdjacentIntervalsDoNotConflict()
    {
        var start = new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

        Assert.False(VenueRules.Overlaps(start, start.AddHours(2), start.AddHours(2), start.AddHours(4)));
        Assert.False(VenueRules.Overlaps(start.AddHours(2), start.AddHours(4), start, start.AddHours(2)));
        Assert.False(VenueRules.Overlaps(start, start.AddHours(2), start.AddHours(3), start.AddHours(4)));
    }

    [Fact]
    public void CanUse_PlatformVenueForEveryone()
    {
        var venue = VenueWithOwner(null);
        var user = Guid.NewGuid();

        Assert.True(VenueRules.CanUse(venue, user, false));
        Assert.True(VenueRules.CanUse(venue, null, false));
        Assert.True(VenueRules.CanUse(venue, null, true));
    }

    [Fact]
    public void CanUse_PersonalVenueOnlyForOwnerOrAdmin()
    {
        var owner = Guid.NewGuid();
        var venue = VenueWithOwner(owner);

        Assert.True(VenueRules.CanUse(venue, owner, false));
        Assert.False(VenueRules.CanUse(venue, Guid.NewGuid(), false));
        Assert.False(VenueRules.CanUse(venue, null, false));
        Assert.True(VenueRules.CanUse(venue, Guid.NewGuid(), true));
    }

    [Fact]
    public void IsPersonal_ReflectsOwner()
    {
        Assert.False(VenueRules.IsPersonal(VenueWithOwner(null)));
        Assert.True(VenueRules.IsPersonal(VenueWithOwner(Guid.NewGuid())));
    }
}
