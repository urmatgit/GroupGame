using GroupGame.Application.Features.Users;
using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Admin.Users;

public sealed record AdminUserListItemDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string DisplayName,
    AccountStatus AccountStatus,
    IReadOnlyList<string> Roles,
    bool EmailConfirmed,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt,
    string? PlanCode,
    string? CityName,
    int GamesPlayed,
    double AttendanceRate);

public sealed record AdminSubscriptionInfoDto(
    Guid Id,
    string PlanCode,
    string PlanName,
    SubscriptionStatus Status,
    DateTimeOffset CurrentPeriodStart,
    DateTimeOffset CurrentPeriodEnd,
    bool AutoRenew,
    PaymentProvider Provider);

public sealed record AdminUserStatsDto(
    int GamesOrganized,
    int GamesPlayed,
    int Attended,
    int NoShow,
    int Excused,
    double AttendanceRate,
    double? Rating,
    int RatingCount,
    int ComplaintsCount);

public sealed record AdminUserSessionDto(
    Guid Id,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastUsedAt,
    DateTimeOffset ExpiresAt,
    string? DeviceName,
    string? IpAddress,
    string? UserAgent);

public sealed record AdminUserDetailsDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string DisplayName,
    string? PhotoUrl,
    string? PhoneNumber,
    Guid? CityId,
    string? CityName,
    string PreferredLanguage,
    AccountStatus AccountStatus,
    bool EmailConfirmed,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset? DeletedAt,
    IReadOnlyList<string> Roles,
    IReadOnlyList<UserSportDto> Sports,
    AdminSubscriptionInfoDto? Subscription,
    AdminUserStatsDto Stats,
    IReadOnlyList<AdminUserSessionDto> ActiveSessions);

public sealed record ChangeUserStatusRequest(AccountStatus Status, string? Reason);

public sealed record ChangeUserRolesRequest(IReadOnlyList<string> Roles);

public sealed record AdminUserRolesDto(Guid UserId, IReadOnlyList<string> Roles);

/// <summary>Filters for <c>GET /api/admin/users</c>.</summary>
public sealed record AdminUsersQuery(string? Search, string? Role, AccountStatus? Status);
