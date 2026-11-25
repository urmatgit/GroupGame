using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Complaints;
using GroupGame.Domain.Enums;
using Xunit;

namespace GroupGame.UnitTests.Complaints;

/// <summary>
/// Unit tests for moderation rules (ТЗ §14, BUSINESS_RULES R33–R35): resolution → sanction mapping,
/// moderator/administrator permissions and complaint lifecycle transitions.
/// </summary>
public sealed class ModerationRulesTests
{
    private static readonly IReadOnlyCollection<string> ModeratorRoles =
        new[] { SystemRoles.User, SystemRoles.Moderator };

    private static readonly IReadOnlyCollection<string> AdministratorRoles =
        new[] { SystemRoles.User, SystemRoles.Administrator };

    private static readonly IReadOnlyCollection<string> UserRoles = new[] { SystemRoles.User };

    [Fact]
    public void Warning_DoesNotChangeAccountStatus()
    {
        var plan = ModerationRules.GetSanctionPlan(ModerationResolution.Warning);

        Assert.NotNull(plan);
        Assert.Equal(ModerationActionType.Warning, plan!.ActionType);
        Assert.Null(plan.AccountStatus);
        Assert.False(plan.IsTemporary);
    }

    [Fact]
    public void Restriction_RecordsActionWithoutBlockingSignIn()
    {
        var plan = ModerationRules.GetSanctionPlan(ModerationResolution.Restriction);

        Assert.NotNull(plan);
        Assert.Equal(ModerationActionType.Restriction, plan!.ActionType);
        Assert.Null(plan.AccountStatus);
    }

    [Fact]
    public void TemporaryBlock_SuspendsAccountForDefaultPeriod()
    {
        var plan = ModerationRules.GetSanctionPlan(ModerationResolution.TemporaryBlock);

        Assert.NotNull(plan);
        Assert.Equal(ModerationActionType.TemporaryBlock, plan!.ActionType);
        Assert.Equal(AccountStatus.Suspended, plan.AccountStatus);
        Assert.True(plan.IsTemporary);
        Assert.Equal(ModerationRules.DefaultTemporaryBlockDays, plan.DefaultDurationDays);
    }

    [Fact]
    public void PermanentBlock_BlocksAccount()
    {
        var plan = ModerationRules.GetSanctionPlan(ModerationResolution.PermanentBlock);

        Assert.NotNull(plan);
        Assert.Equal(ModerationActionType.PermanentBlock, plan!.ActionType);
        Assert.Equal(AccountStatus.Blocked, plan.AccountStatus);
        Assert.False(plan.IsTemporary);
    }

    [Theory]
    [InlineData(ModerationResolution.None)]
    [InlineData(ModerationResolution.GameCancelled)]
    public void NonUserSanctions_HaveNoAccountPlan(ModerationResolution resolution)
    {
        Assert.Null(ModerationRules.GetSanctionPlan(resolution));
    }

    [Theory]
    [InlineData(ModerationResolution.Warning, true, false)]
    [InlineData(ModerationResolution.Restriction, true, false)]
    [InlineData(ModerationResolution.TemporaryBlock, true, false)]
    [InlineData(ModerationResolution.PermanentBlock, true, false)]
    [InlineData(ModerationResolution.GameCancelled, false, true)]
    [InlineData(ModerationResolution.None, false, false)]
    public void TargetRequirements_AreDerivedFromResolution(ModerationResolution resolution,
        bool requiresUser, bool requiresGame)
    {
        Assert.Equal(requiresUser, ModerationRules.RequiresTargetUser(resolution));
        Assert.Equal(requiresGame, ModerationRules.RequiresTargetGame(resolution));
    }

    [Theory]
    [InlineData(ModerationResolution.Warning, true)]
    [InlineData(ModerationResolution.Restriction, true)]
    [InlineData(ModerationResolution.TemporaryBlock, true)]
    [InlineData(ModerationResolution.PermanentBlock, false)]
    [InlineData(ModerationResolution.GameCancelled, true)]
    [InlineData(ModerationResolution.None, true)]
    public void Moderator_CannotApplyPermanentBlock(ModerationResolution resolution, bool expected)
    {
        Assert.Equal(expected, ModerationRules.CanApply(ModeratorRoles, resolution));
    }

    [Theory]
    [InlineData(ModerationResolution.Warning)]
    [InlineData(ModerationResolution.Restriction)]
    [InlineData(ModerationResolution.TemporaryBlock)]
    [InlineData(ModerationResolution.PermanentBlock)]
    [InlineData(ModerationResolution.GameCancelled)]
    public void Administrator_CanApplyEveryResolution(ModerationResolution resolution)
    {
        Assert.True(ModerationRules.CanApply(AdministratorRoles, resolution));
    }

    [Fact]
    public void RegularUser_CannotApplyModeration()
    {
        Assert.False(ModerationRules.CanApply(UserRoles, ModerationResolution.Warning));
        Assert.False(ModerationRules.CanApply(Array.Empty<string>(), ModerationResolution.None));
    }

    [Theory]
    [InlineData(ComplaintStatus.New, ComplaintStatus.InReview, true)]
    [InlineData(ComplaintStatus.New, ComplaintStatus.Resolved, true)]
    [InlineData(ComplaintStatus.New, ComplaintStatus.Rejected, true)]
    [InlineData(ComplaintStatus.InReview, ComplaintStatus.Resolved, true)]
    [InlineData(ComplaintStatus.InReview, ComplaintStatus.Rejected, true)]
    [InlineData(ComplaintStatus.InReview, ComplaintStatus.New, false)]
    [InlineData(ComplaintStatus.Resolved, ComplaintStatus.InReview, false)]
    [InlineData(ComplaintStatus.Rejected, ComplaintStatus.Resolved, false)]
    [InlineData(ComplaintStatus.Resolved, ComplaintStatus.Rejected, false)]
    public void Transitions_FollowLifecycle(ComplaintStatus from, ComplaintStatus to, bool expected)
    {
        Assert.Equal(expected, ModerationRules.IsValidTransition(from, to));
    }

    [Theory]
    [InlineData(ComplaintStatus.Rejected, ModerationResolution.None, true)]
    [InlineData(ComplaintStatus.Rejected, ModerationResolution.Warning, false)]
    [InlineData(ComplaintStatus.Resolved, ModerationResolution.PermanentBlock, true)]
    [InlineData(ComplaintStatus.Resolved, ModerationResolution.None, true)]
    [InlineData(ComplaintStatus.New, ModerationResolution.Warning, false)]
    [InlineData(ComplaintStatus.InReview, ModerationResolution.None, true)]
    public void Resolutions_AreConsistentWithStatus(ComplaintStatus status, ModerationResolution resolution,
        bool expected)
    {
        Assert.Equal(expected, ModerationRules.IsResolutionConsistent(status, resolution));
    }

    [Theory]
    [InlineData(null, ModerationRules.DefaultTemporaryBlockDays)]
    [InlineData(1, 1)]
    [InlineData(30, 30)]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(9999, ModerationRules.MaxTemporaryBlockDays)]
    public void BlockDuration_IsClamped(int? requested, int expected)
    {
        Assert.Equal(expected, ModerationRules.NormalizeBlockDays(requested));
    }
}
