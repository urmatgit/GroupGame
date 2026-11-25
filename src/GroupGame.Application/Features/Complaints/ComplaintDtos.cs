using System.Linq.Expressions;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Complaints;

/// <summary>Contract of the complaints API (docs/API.md §«blacklist, жалобы» и §Админ-панель).</summary>
public sealed record ComplaintDto(Guid Id, Guid ReporterUserId, string ReporterDisplayName,
    ComplaintTargetType TargetType, Guid? TargetUserId, string? TargetUserDisplayName, Guid? TargetGameId,
    string? TargetGameName, ComplaintCategory Category, string Description, ComplaintStatus Status,
    ModerationResolution Resolution, string? ResolutionNote, Guid? ResolvedByUserId,
    DateTimeOffset? ResolvedAt, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record CreateComplaintRequest(ComplaintTargetType TargetType, Guid? TargetUserId,
    Guid? TargetGameId, ComplaintCategory Category, string? Description);

public sealed record ComplaintUserBriefDto(Guid Id, string DisplayName, string? PhotoUrl,
    AccountStatus AccountStatus, double? AverageRating, int RatingsCount);

public sealed record ComplaintGameBriefDto(Guid Id, string Name, GameStatus Status,
    DateTimeOffset StartDateTimeUtc, Guid OrganizerId, string OrganizerDisplayName, string? CityName,
    string? VenueName);

public sealed record ComplaintModerationActionDto(Guid Id, Guid UserId, string? UserDisplayName,
    ModerationActionType Type, string Reason, Guid? ComplaintId, DateTimeOffset StartsAt, DateTimeOffset? EndsAt,
    bool IsActive, DateTimeOffset CreatedAt, Guid CreatedByUserId);

public sealed record ComplaintTargetStatsDto(int Total, int Open, int Resolved);

public sealed record AdminComplaintDetailDto(ComplaintDto Complaint, ComplaintUserBriefDto? TargetUser,
    ComplaintGameBriefDto? TargetGame, ComplaintTargetStatsDto TargetStats,
    IReadOnlyList<ComplaintModerationActionDto> TargetModerationActions);

public sealed record ResolveComplaintRequest(ComplaintStatus Status, ModerationResolution Resolution,
    string? ResolutionNote, int? BlockDurationDays);

/// <summary>Translation between the <see cref="Complaint"/> entity and the API contract (EF-translatable).</summary>
public static class ComplaintMappings
{
    /// <summary>Complaint projection shared by «Мои жалобы» and the admin queue.</summary>
    public static readonly Expression<Func<Complaint, ComplaintDto>> ToDto = c => new ComplaintDto(
        c.Id,
        c.ReporterUserId,
        c.ReporterUser.FirstName + " " + c.ReporterUser.LastName,
        c.TargetType,
        c.TargetUserId,
        c.TargetUser == null ? null : c.TargetUser.FirstName + " " + c.TargetUser.LastName,
        c.TargetGameId,
        c.TargetGame == null ? null : c.TargetGame.Name,
        c.Category,
        c.Description,
        c.Status,
        c.Resolution,
        c.ResolutionNote,
        c.ResolvedByUserId,
        c.ResolvedAt,
        c.CreatedAt,
        c.UpdatedAt);
}
