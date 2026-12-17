using GroupGame.Domain.Common;
using GroupGame.Domain.Enums;

namespace GroupGame.Domain.Entities;

public class User : AuditableEntity
{
    public string Email { get; set; } = null!;
    public string NormalizedEmail { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public string FirstName { get; set; } = null!;
    public string LastName { get; set; } = null!;
    public string? PhotoUrl { get; set; }
    public string? PhoneNumber { get; set; }
    public Guid? CityId { get; set; }
    public City? City { get; set; }
    public string PreferredLanguage { get; set; } = "ru";
    public AccountStatus Status { get; set; } = AccountStatus.Active;
    public DateTimeOffset? EmailConfirmedAt { get; set; }
    public DateTimeOffset? PhoneConfirmedAt { get; set; }
    public int Reliability { get; set; } = 100;
    public int ConsecutiveAttended { get; set; }
    public int ConsecutiveNoShow { get; set; }
    public bool IsBlacklisted { get; set; }
    public DateTimeOffset? BlacklistedAt { get; set; }
    public string? BlacklistReason { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<UserRole> Roles { get; set; } = new List<UserRole>();
    public ICollection<UserSport> Sports { get; set; } = new List<UserSport>();
    public ICollection<UserSession> Sessions { get; set; } = new List<UserSession>();

    public string DisplayName => string.Concat(FirstName, " ", LastName).Trim();
    public bool IsEmailConfirmed => EmailConfirmedAt.HasValue;
    public bool IsPhoneConfirmed => PhoneConfirmedAt.HasValue;
    public bool IsContactConfirmed => IsEmailConfirmed || IsPhoneConfirmed;
    public bool CanSignIn => Status == AccountStatus.Active;
}

public class Role : Entity
{
    public string Name { get; set; } = null!;
    public string? Description { get; set; }

    public ICollection<UserRole> Users { get; set; } = new List<UserRole>();
}

public class UserRole : Entity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public Guid RoleId { get; set; }
    public Role Role { get; set; } = null!;
}

/// <summary>One device session. The refresh token itself is never stored — only its SHA-256 hash.</summary>
public class UserSession : Entity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string RefreshTokenHash { get; set; } = null!;
    public DateTimeOffset RefreshTokenExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastUsedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevocationReason { get; set; }
    public Guid? ReplacedBySessionId { get; set; }
    public string? DeviceName { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && RefreshTokenExpiresAt > now;
}

/// <summary>Single-use token for e-mail confirmation / password reset (stored hashed).</summary>
public class UserToken : Entity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public UserTokenPurpose Purpose { get; set; }
    public string TokenHash { get; set; } = null!;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public bool IsValid(DateTimeOffset now) => UsedAt is null && ExpiresAt > now;
}
