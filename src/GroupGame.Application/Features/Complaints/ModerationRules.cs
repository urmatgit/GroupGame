using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Complaints;

/// <summary>
/// What a moderation resolution means for the platform: which sanction to record, whether the account
/// status changes and whether the block is temporary. Pure data, evaluated in unit tests.
/// </summary>
public sealed record SanctionPlan(ModerationActionType? ActionType, AccountStatus? AccountStatus,
    bool IsTemporary, int? DefaultDurationDays);

/// <summary>
/// Pure moderation rules (ТЗ §14, BUSINESS_RULES R33–R35): mapping resolution → sanction, role
/// permissions (permanent blocks are Administrator-only) and allowed complaint status transitions.
/// </summary>
public static class ModerationRules
{
    public const int DefaultTemporaryBlockDays = 7;

    public const int MaxTemporaryBlockDays = 365;

    /// <summary>Warning/Restriction do not change the account status; blocks do.</summary>
    public static SanctionPlan? GetSanctionPlan(ModerationResolution resolution) => resolution switch
    {
        ModerationResolution.Warning => new SanctionPlan(ModerationActionType.Warning, null, false, null),
        ModerationResolution.Restriction => new SanctionPlan(ModerationActionType.Restriction, null, false, null),
        ModerationResolution.TemporaryBlock => new SanctionPlan(ModerationActionType.TemporaryBlock,
            AccountStatus.Suspended, true, DefaultTemporaryBlockDays),
        ModerationResolution.PermanentBlock => new SanctionPlan(ModerationActionType.PermanentBlock,
            AccountStatus.Blocked, false, null),
        _ => null
    };

    public static bool RequiresTargetUser(ModerationResolution resolution) =>
        resolution is ModerationResolution.Warning or ModerationResolution.Restriction
            or ModerationResolution.TemporaryBlock or ModerationResolution.PermanentBlock;

    public static bool RequiresTargetGame(ModerationResolution resolution) =>
        resolution == ModerationResolution.GameCancelled;

    /// <summary>Permanent blocks are reserved for administrators; every moderator may warn/restrict/block.</summary>
    public static bool CanApply(IReadOnlyCollection<string> roles, ModerationResolution resolution)
    {
        var isAdministrator = roles.Contains(SystemRoles.Administrator);
        var isModerator = isAdministrator || roles.Contains(SystemRoles.Moderator);
        if (!isModerator) return false;

        return resolution != ModerationResolution.PermanentBlock || isAdministrator;
    }

    /// <summary>Closed complaints are immutable: resolving twice would duplicate sanctions and notifications.</summary>
    public static bool IsFinalStatus(ComplaintStatus status) =>
        status is ComplaintStatus.Resolved or ComplaintStatus.Rejected;

    public static bool IsValidTransition(ComplaintStatus from, ComplaintStatus to) => from switch
    {
        ComplaintStatus.New => to is ComplaintStatus.InReview or ComplaintStatus.Resolved or ComplaintStatus.Rejected,
        ComplaintStatus.InReview => to is ComplaintStatus.Resolved or ComplaintStatus.Rejected,
        _ => false
    };

    /// <summary>A rejection cannot carry a sanction; an open complaint must not carry one either.</summary>
    public static bool IsResolutionConsistent(ComplaintStatus status, ModerationResolution resolution) =>
        status switch
        {
            ComplaintStatus.Rejected => resolution == ModerationResolution.None,
            ComplaintStatus.Resolved => true,
            _ => resolution == ModerationResolution.None
        };

    public static int NormalizeBlockDays(int? requestedDays) =>
        Math.Clamp(requestedDays ?? DefaultTemporaryBlockDays, 1, MaxTemporaryBlockDays);
}
