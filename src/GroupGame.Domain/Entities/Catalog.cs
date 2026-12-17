using GroupGame.Domain.Common;

namespace GroupGame.Domain.Entities;

public class City : AuditableEntity
{
    public string Name { get; set; } = null!;
    public string? Region { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<Venue> Venues { get; set; } = new List<Venue>();
}

public class Sport : AuditableEntity
{
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public string? IconName { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public ICollection<SportLevel> Levels { get; set; } = new List<SportLevel>();
}

/// <summary>Skill level that belongs to exactly one sport (configurable from the admin panel).</summary>
public class SportLevel : AuditableEntity
{
    public Guid SportId { get; set; }
    public Sport Sport { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Venue : AuditableEntity
{
    public Guid CityId { get; set; }
    public City City { get; set; } = null!;

    /// <summary>
    /// Владелец личной площадки (организатор). <c>null</c> — площадка платформы, видна всем.
    /// Личные площадки видны только владельцу и администраторам.
    /// </summary>
    public Guid? OwnerUserId { get; set; }

    public User? Owner { get; set; }
    public string Name { get; set; } = null!;
    public string Address { get; set; } = null!;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Description { get; set; }
    public string? ContactInfo { get; set; }
    /// <summary>Стоимость аренды зала за одну игру (0 — не задана).</summary>
    public decimal RentalCost { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Sports and level a user plays (level is optional but tied to the sport).</summary>
public class UserSport : Entity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public Guid SportId { get; set; }
    public Sport Sport { get; set; } = null!;
    public Guid? LevelId { get; set; }
    public SportLevel? Level { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
