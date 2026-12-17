using GroupGame.Domain.Common;
using GroupGame.Domain.Enums;

namespace GroupGame.Domain.Entities;

/// <summary>1..5 star score. Only visible after the rating window opens (anti-retaliation).</summary>
public class Rating : Entity
{
    public Guid GameId { get; set; }
    public Game Game { get; set; } = null!;
    public Guid FromUserId { get; set; }
    public User FromUser { get; set; } = null!;
    public Guid ToUserId { get; set; }
    public User ToUser { get; set; } = null!;
    public int Score { get; set; }
    public bool IsVisible { get; set; }
    public DateTimeOffset? VisibleAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Review? Review { get; set; }
}

public class Review : Entity
{
    public Guid RatingId { get; set; }
    public Rating Rating { get; set; } = null!;
    public string Text { get; set; } = null!;
    public bool IsHidden { get; set; }
    public Guid? ModeratedByUserId { get; set; }
    public string? ModerationNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Personal blacklist: the owner blocks a user from joining the owner's games.</summary>
public class BlacklistEntry : Entity
{
    /// <summary>Владелец личной блокировки; null — автоматическая блокировка платформой.</summary>
    public Guid? OwnerUserId { get; set; }
    public User? OwnerUser { get; set; }
    public Guid BlockedUserId { get; set; }
    public User BlockedUser { get; set; } = null!;
    public bool IsAutomatic { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Complaint : AuditableEntity
{
    public Guid ReporterUserId { get; set; }
    public User ReporterUser { get; set; } = null!;
    public ComplaintTargetType TargetType { get; set; }
    public Guid? TargetUserId { get; set; }
    public User? TargetUser { get; set; }
    public Guid? TargetGameId { get; set; }
    public Game? TargetGame { get; set; }
    public ComplaintCategory Category { get; set; }
    public string Description { get; set; } = null!;
    public ComplaintStatus Status { get; set; } = ComplaintStatus.New;
    public ModerationResolution Resolution { get; set; } = ModerationResolution.None;
    public string? ResolutionNote { get; set; }
    public Guid? ResolvedByUserId { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
}

/// <summary>Applied moderation sanction. Kept as history; user status mirrors the active sanction.</summary>
public class ModerationAction : Entity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public ModerationActionType Type { get; set; }
    public string Reason { get; set; } = null!;
    public Guid? ComplaintId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset StartsAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EndsAt { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class AuditLog : Entity
{
    public Guid? ActorUserId { get; set; }
    public string ActorRole { get; set; } = "System";
    public string Action { get; set; } = null!;
    public string EntityType { get; set; } = null!;
    public Guid? EntityId { get; set; }
    public string? DetailsJson { get; set; }
    public string? IpAddress { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
