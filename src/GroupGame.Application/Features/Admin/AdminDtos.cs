using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Admin;

// ------------------------------------------------------------------ dashboard

public sealed record DashboardKpiDto(int TotalUsers, int ActiveUsers, int NewUsersLast30Days,
    int UpcomingGames, int InProgressGames, int OpenComplaints, int ActiveSubscriptions,
    int CompletedGamesLast30Days, int CancelledGamesLast30Days, int TotalGames);

public sealed record DashboardTrendPointDto(DateOnly Date, int NewUsers, int GamesCreated,
    int ComplaintsCreated, int SubscriptionsActivated);

public sealed record AdminDashboardDto(DashboardKpiDto Kpis, IReadOnlyList<DashboardTrendPointDto> Trends);

// ------------------------------------------------------------------ stats

public sealed record AdminStatsPointDto(DateOnly PeriodStart, int NewUsers, int GamesCreated,
    int GamesCompleted, int GamesCancelled, int ComplaintsCreated, int ComplaintsResolved,
    int SubscriptionsActivated);

public sealed record AdminStatsTotalsDto(int NewUsers, int GamesCreated, int GamesCompleted,
    int GamesCancelled, int ComplaintsCreated, int ComplaintsResolved, int SubscriptionsActivated);

public sealed record AdminStatsDto(DateOnly From, DateOnly To, string GroupBy,
    IReadOnlyList<AdminStatsPointDto> Points, AdminStatsTotalsDto Totals);

// ------------------------------------------------------------------ audit

public sealed record AuditLogDto(Guid Id, Guid? ActorUserId, string? ActorDisplayName, string ActorRole,
    string Action, string EntityType, Guid? EntityId, string? DetailsJson, string? IpAddress,
    DateTimeOffset CreatedAt);

// ------------------------------------------------------------------ games

public sealed record AdminGameListItemDto(Guid Id, string Name, Guid SportId, string SportName, Guid? CityId,
    string? CityName, Guid? VenueId, string? VenueName, Guid OrganizerId, string OrganizerDisplayName,
    DateTimeOffset StartDateTimeUtc, DateTimeOffset EndDateTimeUtc, GameStatus Status,
    GameVisibility Visibility, int MaxPlayers, int OccupiedPlaces, int WaitlistCount, decimal PriceAmount,
    string Currency, int ComplaintsCount, DateTimeOffset CreatedAt);

public sealed record AdminGameParticipantDto(Guid UserId, string DisplayName, string? PhotoUrl,
    ParticipantStatus Status, int? QueuePosition, DateTimeOffset JoinedAt);

public sealed record AdminGameHistoryDto(Guid Id, GameChangeType ChangeType, string Description,
    Guid? ChangedByUserId, DateTimeOffset CreatedAt);

public sealed record AdminGameDetailDto(Guid Id, string Name, Guid SportId, string SportName, Guid? CityId,
    string? CityName, Guid? VenueId, string? VenueName, Guid OrganizerId, string OrganizerDisplayName,
    DateTimeOffset StartDateTimeUtc, DateTimeOffset EndDateTimeUtc, string TimeZoneId, int DurationMinutes,
    int MaxPlayers, int OccupiedPlaces, int WaitlistCount, decimal PriceAmount, string Currency,
    GameStatus Status, GameVisibility Visibility, string? Description, string? Rules, string? CustomAddress,
    int CancellationDeadlineHours, DateTimeOffset? CancelledAt, string? CancelReason, Guid? CancelledByUserId,
    int ComplaintsCount, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    IReadOnlyList<AdminGameParticipantDto> Participants, IReadOnlyList<AdminGameHistoryDto> History);

public sealed record AdminCancelGameRequest(string? Reason);

public sealed record AdminGameTemplateDto(Guid Id, string Name, Guid OrganizerId, string OrganizerDisplayName,
    Guid SportId, string SportName, Guid? CityId, string? CityName, Guid? VenueId, string? VenueName,
    RecurrenceType Recurrence, int DaysOfWeek, DateOnly StartDate, DateOnly? EndDate, TimeOnly StartTimeLocal,
    int DurationMinutes, string TimeZoneId, int MaxPlayers, decimal PriceAmount, string Currency,
    TemplateStatus Status, int GeneratedGamesCount, DateOnly? GeneratedUntil, DateTimeOffset CreatedAt);

// ------------------------------------------------------------------ plans & subscriptions

public sealed record PlanEntitlementDto(Guid EntitlementId, string Code, string Name, int? LimitValue,
    int? PeriodDays);

public sealed record AdminPlanDto(Guid Id, string Code, string Name, string? Description, decimal PriceAmount,
    string Currency, BillingPeriod BillingPeriod, bool IsActive, int SortOrder,
    IReadOnlyList<PlanEntitlementDto> Entitlements, int ActiveSubscriptions, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record PlanEntitlementInputDto(string? Code, Guid? EntitlementId, int? LimitValue,
    int? PeriodDays);

public sealed record CreatePlanRequest(string? Code, string? Name, string? Description, decimal? PriceAmount,
    string? Currency, BillingPeriod? BillingPeriod, bool? IsActive, int? SortOrder,
    IReadOnlyList<PlanEntitlementInputDto>? Entitlements);

public sealed record UpdatePlanRequest(string? Name, string? Description, decimal? PriceAmount,
    string? Currency, BillingPeriod? BillingPeriod, bool? IsActive, int? SortOrder);

public sealed record UpdatePlanEntitlementsRequest(IReadOnlyList<PlanEntitlementInputDto>? Entitlements);

public sealed record AdminSubscriptionDto(Guid Id, Guid UserId, string UserDisplayName, string UserEmail,
    Guid PlanId, string PlanName, SubscriptionStatus Status, DateTimeOffset StartedAt,
    DateTimeOffset CurrentPeriodStart, DateTimeOffset CurrentPeriodEnd, DateTimeOffset? CancelledAt,
    bool AutoRenew, PaymentProvider Provider, string? ExternalId, DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt = null, DateTimeOffset? ConfirmedAt = null, Guid? ConfirmedByUserId = null);

// ------------------------------------------------------------------ settings

public sealed record SystemSettingDto(string Key, string Value, SystemSettingValueType ValueType,
    string? Description, DateTimeOffset UpdatedAt, Guid? UpdatedByUserId);

public sealed record SystemSettingsDto(IReadOnlyList<SystemSettingDto> Settings);

public sealed record SystemSettingInputDto(string? Key, string? Value, SystemSettingValueType? ValueType);

public sealed record UpdateSystemSettingsRequest(IReadOnlyList<SystemSettingInputDto>? Settings);
