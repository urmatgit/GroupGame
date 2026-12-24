import { request, uploadFile } from './client';
import { authApi } from './client';
import type {
  AccountStatus,
  AdminUserDetailsDto,
  AuditLogDto,
  BlacklistEntryDto,
  BroadcastRequest,
  CancelGameRequest,
  CityDto,
  ComplaintCategory,
  ComplaintDto,
  ComplaintStatus,
  CreatePlanRequest,
  DashboardDto,
  EntitlementDto,
  EntitlementStateDto,
  GameDto,
  GameHistoryEntryDto,
  GameParticipantsDto,
  GameStatus,
  GeocodeResultDto,
  GameTemplateDto,
  NotificationDto,
  PagedResult,
  PublicUserProfileDto,
  ResolveComplaintRequest,
  Role,
  StatsDto,
  AdminSubscriptionDto,
  AdminSystemInfoDto,
  ActivateSubscriptionRequest,
  PauseSubscriptionRequest,
  PlayerSubscriptionDto,
  RejectSubscriptionPaymentRequest,
  SubscriptionPlanDto,
  SubscriptionStatus,
  SportDto,
  SportLevelDto,
  SystemSettingDto,
  UpdatePlanEntitlementsRequest,
  UpdateSettingsRequest,
  UpdateUserRolesRequest,
  UpdateUserStatusRequest,
  UpsertCityRequest,
  UpsertSportLevelRequest,
  UpsertSportRequest,
  UpsertVenueRequest,
  UserDto,
  VenueDto,
  LegalDocumentDto,
  OrganizerAnalyticsDto,
  GameAttendanceDto,
  AttendanceMarkPayload,
  AttendanceSummaryDto,
  CreateGamePayload,
  GameRatingDto,
  MyGameDto,
  MyProfileDto,
  MySubscriptionDto,
  NotificationPreferencesDto,
  ParticipationResultDto,
  UpdateGamePayload,
  VenueAvailabilityDto,
  VenuePayload,
  SubmitRatingsPayload,
} from './types';

export { authApi };

// ---------- Нормализация ответов, форма которых в docs/API.md описана не полностью ----------
// Панель остаётся устойчивой к тому, что backend вернёт массив, {items:[]} или объект-словарь.

function asRecord(value: unknown): Record<string, unknown> {
  return value && typeof value === 'object' && !Array.isArray(value) ? (value as Record<string, unknown>) : {};
}

function asArray(value: unknown): unknown[] {
  return Array.isArray(value) ? value : [];
}

function toNumber(value: unknown, fallback = 0): number {
  if (typeof value === 'number' && Number.isFinite(value)) return value;
  if (typeof value === 'string' && value.trim() !== '' && Number.isFinite(Number(value))) return Number(value);
  return fallback;
}

function toText(value: unknown, fallback = ''): string {
  return typeof value === 'string' ? value : fallback;
}

function toNullableText(value: unknown): string | null {
  return typeof value === 'string' ? value : null;
}

function normalizePaged<T>(data: unknown): PagedResult<T> {
  if (Array.isArray(data)) {
    const items = data as T[];
    return {
      items,
      page: 1,
      pageSize: items.length || 20,
      totalCount: items.length,
      totalPages: 1,
    };
  }
  const record = asRecord(data);
  const items = asArray(record.items ?? record.data ?? record.results) as T[];
  const totalCount = toNumber(record.totalCount ?? record.total ?? items.length, items.length);
  const pageSize = toNumber(record.pageSize ?? record.page ?? 20, 20) || 20;
  return {
    items,
    page: toNumber(record.page, 1) || 1,
    pageSize,
    totalCount,
    totalPages: toNumber(record.totalPages ?? record.pages, Math.max(1, Math.ceil(totalCount / pageSize))) || 1,
  };
}

function normalizeArray<T>(data: unknown, key: string): T[] {
  if (Array.isArray(data)) return data as T[];
  const record = asRecord(data);
  return asArray(record[key] ?? record.items ?? record.data) as T[];
}

function normalizeDashboard(data: unknown): DashboardDto {
  const record = asRecord(data);
  // Backend contract: { kpis: {...}, trends: [...] } (docs/API.md). Older/other shapes stay supported.
  const kpis = asRecord(record.kpis);
  const users = asRecord(record.users ?? record.usersSummary);
  const games = asRecord(record.games ?? record.gamesSummary);
  const complaints = asRecord(record.complaints ?? record.complaintsSummary);
  const subscriptions = asRecord(record.subscriptions ?? record.subscriptionsSummary);
  const rawTrends = asArray(record.trends ?? record.trend ?? record.series);
  return {
    users: {
      total: toNumber(users.total ?? users.totalCount ?? kpis.totalUsers),
      active: toNumber(users.active ?? users.activeCount ?? kpis.activeUsers),
      blocked: toNumber(users.blocked ?? users.blockedCount),
      newLast30Days: toNumber(users.newLast30Days ?? users.newUsers ?? kpis.newUsersLast30Days),
    },
    games: {
      total: toNumber(games.total ?? games.totalCount ?? kpis.totalGames),
      open: toNumber(games.open ?? games.openCount ?? kpis.upcomingGames),
      completed: toNumber(games.completed ?? games.completedCount ?? kpis.completedGamesLast30Days),
      cancelled: toNumber(games.cancelled ?? games.cancelledCount ?? kpis.cancelledGamesLast30Days),
      createdLast30Days: toNumber(games.createdLast30Days ?? games.created),
    },
    complaints: {
      total: toNumber(complaints.total ?? complaints.totalCount ?? kpis.openComplaints),
      new: toNumber(complaints.new ?? complaints.newCount ?? kpis.openComplaints),
      inReview: toNumber(complaints.inReview ?? complaints.inReviewCount),
      resolved: toNumber(complaints.resolved ?? complaints.resolvedCount),
    },
    subscriptions: {
      active: toNumber(subscriptions.active ?? subscriptions.activeCount ?? kpis.activeSubscriptions),
      total: toNumber(subscriptions.total ?? subscriptions.totalCount ?? kpis.activeSubscriptions),
      mrr: toNumber(subscriptions.mrr ?? subscriptions.revenue ?? subscriptions.monthlyRevenue),
    },
    trends: rawTrends.map((point) => {
      const item = asRecord(point);
      return {
        date: toText(item.date ?? item.day ?? item.period),
        users: toNumber(item.users ?? item.newUsers),
        games: toNumber(item.games ?? item.gamesCreated),
        complaints: toNumber(item.complaints ?? item.complaintsCount ?? item.complaintsCreated),
      };
    }),
  };
}
function normalizeStats(data: unknown): StatsDto {
  const record = asRecord(data);
  const totals = asRecord(record.totals ?? record.summary);
  const rawSeries = asArray(record.series ?? record.items ?? record.points);
  const series = rawSeries.map((point) => {
    const item = asRecord(point);
    return {
      period: toText(item.period ?? item.date ?? item.day),
      users: toNumber(item.users ?? item.newUsers),
      games: toNumber(item.games ?? item.gamesCreated),
      complaints: toNumber(item.complaints),
      revenue: toNumber(item.revenue ?? item.amount),
    };
  });
  return {
    from: toText(record.from),
    to: toText(record.to),
    groupBy: record.groupBy === 'week' ? 'week' : 'day',
    totals: {
      newUsers: toNumber(totals.newUsers ?? totals.users),
      gamesCreated: toNumber(totals.gamesCreated ?? totals.games),
      gamesCompleted: toNumber(totals.gamesCompleted),
      complaints: toNumber(totals.complaints),
      revenue: toNumber(totals.revenue ?? totals.amount),
    },
    series,
  };
}

function normalizeUserDetails(data: unknown): AdminUserDetailsDto {
  const record = asRecord(data);
  // Backend returns the card fields flat; the UI works with a nested user object.
  const rawUser = asRecord(record.user ?? data);
  const user = {
    id: toText(rawUser.id),
    email: toText(rawUser.email),
    firstName: toText(rawUser.firstName),
    lastName: toText(rawUser.lastName),
    displayName: toText(rawUser.displayName) || `${toText(rawUser.firstName)} ${toText(rawUser.lastName)}`.trim(),
    photoUrl: toNullableText(rawUser.photoUrl),
    phoneNumber: toNullableText(rawUser.phoneNumber),
    cityId: toNullableText(rawUser.cityId),
    cityName: toNullableText(rawUser.cityName),
    accountStatus: toText(rawUser.accountStatus) || 'Active',
    roles: asArray(rawUser.roles) as UserDto['roles'],
    preferredLanguage: toText(rawUser.preferredLanguage) || 'ru',
    emailConfirmed: rawUser.emailConfirmed === true,
    phoneConfirmed: rawUser.phoneConfirmed === true,
    createdAt: toText(rawUser.createdAt),
    lastLoginAt: toNullableText(rawUser.lastLoginAt),
    attendanceRate: 0,
    noShowCount: 0,
    gamesPlayed: 0,
    sports: asArray(rawUser.sports),
  } as unknown as UserDto;
  const stats = asRecord(record.stats ?? record.statistics);
  const sessions = asArray(record.sessions ?? record.activeSessions).map((raw) => {
    const session = asRecord(raw);
    return {
      id: toText(session.id),
      deviceName: toNullableText(session.deviceName),
      ipAddress: toNullableText(session.ipAddress),
      createdAt: toText(session.createdAt),
      lastSeenAt: toNullableText(session.lastUsedAt ?? session.lastSeenAt),
      expiresAt: toText(session.expiresAt),
      isCurrent: session.isCurrent === true,
    };
  }) as AdminUserDetailsDto['sessions'];
  return {
    user,
    sessions,
    subscription: record.subscription || record.currentSubscription
      ? normalizeAdminSubscription(record.subscription ?? record.currentSubscription)
      : null,
    games: asArray(record.games) as GameDto[],
    complaints: asArray(record.complaints) as ComplaintDto[],
    blacklist: asArray(record.blacklist ?? record.blacklistEntries) as BlacklistEntryDto[],
    stats: {
      gamesPlayed: toNumber(stats.gamesPlayed),
      gamesOrganized: toNumber(stats.gamesOrganized),
      attendanceRate: toNumber(stats.attendanceRate),
      noShowCount: toNumber(stats.noShowCount ?? stats.noShow),
    },
  };
}
function normalizeSettings(data: unknown): SystemSettingDto[] {
  const items = asArray(data);
  if (items.length > 0) {
    return items.map((item) => {
      const record = asRecord(item);
      return {
        key: toText(record.key),
        value: record.value === undefined || record.value === null ? '' : String(record.value),
        description: toNullableText(record.description),
        updatedAt: toNullableText(record.updatedAt ?? record.updated_at),
      };
    });
  }
  const record = asRecord(data);
  const nested = asArray(record.items ?? record.settings);
  if (nested.length > 0) return normalizeSettings(nested);
  // Словарь key -> value
  return Object.entries(record)
    .filter(([, value]) => typeof value === 'string' || typeof value === 'number' || typeof value === 'boolean')
    .map(([key, value]) => ({ key, value: String(value), description: null, updatedAt: null }));
}


function normalizeSports(data: unknown): SportDto[] {
  return normalizeArray<SportDto>(data, 'sports').map((sport) => ({
    ...sport,
    levels: Array.isArray(sport.levels) ? sport.levels : undefined,
  }));
}



function normalizeBlacklist(data: unknown): PagedResult<BlacklistEntryDto> {
  const paged = normalizePaged<Record<string, unknown>>(data);
  return {
    ...paged,
    items: paged.items.map((entry) => ({
      id: toText(entry.id),
      blockedUserId: toText(entry.blockedUserId),
      blockedUserName: toText(entry.blockedName ?? entry.blockedUserName),
      blockedUserEmail: toText(entry.blockedEmail ?? entry.blockedUserEmail),
      organizerId: toNullableText(entry.ownerUserId ?? entry.organizerId),
      organizerName: toNullableText(entry.ownerName ?? entry.organizerName),
      reason: toNullableText(entry.reason),
      createdAt: toText(entry.createdAt),
      endsAt: toNullableText(entry.endsAt),
      isActive: typeof entry.isActive === 'boolean' ? entry.isActive : true,
    })),
  };
}

// ---------- приведение admin-DTO backend к моделям UI ----------
// Админские списки отдают «плоские» DTO (organizerDisplayName, reporterDisplayName, actorRole…),
// а страницы работают с вложенными моделями. Нормализация выполняется в одном месте — здесь.

const RU_DEFAULT_TIMEZONE = 'Europe/Moscow';

function minutesBetween(startUtc: string, endUtc: string): number {
  const start = Date.parse(startUtc);
  const end = Date.parse(endUtc);
  if (!Number.isFinite(start) || !Number.isFinite(end)) return 0;
  return Math.max(0, Math.round((end - start) / 60000));
}


function normalizeAdminGame(raw: unknown): GameDto {
  const item = asRecord(raw);
  const maxPlayers = toNumber(item.maxPlayers);
  const occupiedPlaces = toNumber(item.occupiedPlaces);
  const startDateTimeUtc = toText(item.startDateTimeUtc);
  const endDateTimeUtc = toText(item.endDateTimeUtc);
  return {
    id: toText(item.id),
    name: toText(item.name),
    sportId: toText(item.sportId),
    sportName: toText(item.sportName),
    levelId: toNullableText(item.levelId),
    levelName: toNullableText(item.levelName),
    venueId: toNullableText(item.venueId),
    venueName: toNullableText(item.venueName),
    address: toNullableText(item.customAddress ?? item.address),
    cityId: toNullableText(item.cityId),
    cityName: toNullableText(item.cityName),
    latitude: typeof item.latitude === 'number' ? item.latitude : null,
    longitude: typeof item.longitude === 'number' ? item.longitude : null,
    startDateTimeUtc,
    endDateTimeUtc,
    // В списке админки часовой пояс не отдаётся — показываем в общем поясе платформы.
    timeZoneId: toText(item.timeZoneId) || RU_DEFAULT_TIMEZONE,
    startLocal: toText(item.startLocal) || startDateTimeUtc,
    durationMinutes: toNumber(item.durationMinutes) || minutesBetween(startDateTimeUtc, endDateTimeUtc),
    maxPlayers,
    occupiedPlaces,
    waitlistCount: toNumber(item.waitlistCount),
    freePlaces: Math.max(0, typeof item.freePlaces === 'number' ? item.freePlaces : maxPlayers - occupiedPlaces),
    priceAmount: toNumber(item.priceAmount),
    currency: (toText(item.currency) || 'RUB') as GameDto['currency'],
    description: toNullableText(item.description),
    rules: toNullableText(item.rules),
    visibility: (toText(item.visibility) || 'Public') as GameDto['visibility'],
    status: (toText(item.status) || 'Draft') as GameDto['status'],
    organizer: {
      id: toText(item.organizerId),
      displayName: toText(item.organizerDisplayName) || '—',
      photoUrl: toNullableText(item.organizerPhotoUrl),
      rating: toNumber(asRecord(item.organizer).rating),
      ratingCount: toNumber(asRecord(item.organizer).ratingCount),
    },
    cancellationDeadlineHours: toNumber(item.cancellationDeadlineHours, 3),
    createdAt: toText(item.createdAt),
    updatedAt: toText(item.updatedAt) || toText(item.createdAt),
  };
}

function normalizeAdminGamesPage(data: unknown): PagedResult<GameDto> {
  const paged = normalizePaged<unknown>(data);
  return { ...paged, items: paged.items.map(normalizeAdminGame) };
}

function normalizeComplaint(raw: unknown): ComplaintDto {
  // Детали жалобы приходят обёрткой {complaint, targetUser, targetStats, targetModerationActions},
  // список — «плоским» элементом; поддерживаем оба варианта.
  const wrapper = asRecord(raw);
  const item = wrapper.complaint ? asRecord(wrapper.complaint) : wrapper;
  const targetUser = asRecord(wrapper.targetUser);
  const targetGame = asRecord(wrapper.targetGame ?? wrapper.game);
  const resolution = toText(item.resolution);
  return {
    id: toText(item.id),
    targetType: (toText(item.targetType) || 'User') as ComplaintDto['targetType'],
    targetUserId: toNullableText(item.targetUserId),
    targetUserName: toNullableText(item.targetUserDisplayName ?? item.targetUserName ?? targetUser.displayName),
    targetGameId: toNullableText(item.targetGameId),
    targetGameName: toNullableText(item.targetGameDisplayName ?? item.targetGameName ?? targetGame.name),
    category: (toText(item.category) || 'Other') as ComplaintDto['category'],
    status: (toText(item.status) || 'New') as ComplaintDto['status'],
    description: toText(item.description),
    reporterUserId: toText(item.reporterUserId),
    reporterUserName: toNullableText(item.reporterDisplayName ?? item.reporterUserName),
    resolution: resolution && resolution !== 'None' ? (resolution as ComplaintDto['resolution']) : null,
    resolutionNote: toNullableText(item.resolutionNote),
    moderatorId: toNullableText(item.resolvedByUserId ?? item.moderatorId),
    moderatorName: toNullableText(item.resolvedByDisplayName ?? item.moderatorName),
    createdAt: toText(item.createdAt),
    updatedAt: toText(item.updatedAt) || toText(item.createdAt),
    resolvedAt: toNullableText(item.resolvedAt),
  };
}
function normalizeComplaintsPage(data: unknown): PagedResult<ComplaintDto> {
  const paged = normalizePaged<unknown>(data);
  return { ...paged, items: paged.items.map(normalizeComplaint) };
}

function normalizeAuditEntry(raw: unknown): AuditLogDto {
  const item = asRecord(raw);
  return {
    id: toText(item.id),
    actorUserId: toNullableText(item.actorUserId),
    actorEmail: toNullableText(item.actorDisplayName ?? item.actorEmail),
    action: toText(item.action),
    entityType: toText(item.entityType),
    entityId: toNullableText(item.entityId),
    details: toNullableText(item.detailsJson ?? item.details),
    ipAddress: toNullableText(item.ipAddress),
    createdAt: toText(item.createdAt),
  };
}

function normalizeAuditPage(data: unknown): PagedResult<AuditLogDto> {
  const paged = normalizePaged<unknown>(data);
  return { ...paged, items: paged.items.map(normalizeAuditEntry) };
}

const ADMIN_SUBSCRIPTION_STATUSES: readonly SubscriptionStatus[] = [
  'Pending',
  'PendingApproval',
  'Active',
  'Suspended',
  'Cancelled',
  'Expired',
];
const PAYMENT_PROVIDERS: readonly AdminSubscriptionDto['provider'][] = [
  'Manual',
  'GooglePlay',
  'Apple',
  'Web',
  'Simulated',
];

function normalizeSubscriptionStatus(raw: unknown): SubscriptionStatus {
  const value = toText(raw).toLowerCase();
  const match = ADMIN_SUBSCRIPTION_STATUSES.find((status) => status.toLowerCase() === value);
  return match ?? 'Active';
}

function normalizePaymentProvider(raw: unknown): AdminSubscriptionDto['provider'] {
  const value = toText(raw).toLowerCase();
  const match = PAYMENT_PROVIDERS.find((provider) => provider.toLowerCase() === value);
  return match ?? 'Manual';
}

function normalizeAdminSubscription(raw: unknown): AdminSubscriptionDto {
  const item = asRecord(raw);
  const user = asRecord(item.user);
  const plan = asRecord(item.plan);
  return {
    id: toText(item.id),
    userId: toText(item.userId ?? user.id),
    userDisplayName: toText(item.userDisplayName ?? item.userName) || '—',
    userEmail: toText(item.userEmail),
    planId: toText(item.planId ?? plan.id),
    planName: toText(item.planName ?? plan.name),
    status: normalizeSubscriptionStatus(item.status),
    startedAt: toText(item.startedAt),
    currentPeriodStart: toText(item.currentPeriodStart ?? item.startedAt),
    currentPeriodEnd: toText(item.currentPeriodEnd ?? item.endsAt),
    cancelledAt: toNullableText(item.cancelledAt),
    autoRenew: item.autoRenew !== false,
    provider: normalizePaymentProvider(item.provider),
    externalId: toNullableText(item.externalId),
    createdAt: toText(item.createdAt) || toText(item.startedAt),
    paidAt: toNullableText(item.paidAt),
    confirmedAt: toNullableText(item.confirmedAt),
    confirmedByUserId: toNullableText(item.confirmedByUserId),
  };
}

function normalizeSubscriptions2(data: unknown): PagedResult<AdminSubscriptionDto> {
  const paged = normalizePaged<unknown>(data);
  return { ...paged, items: paged.items.map(normalizeAdminSubscription) };
}

function normalizePlanEntitlement(raw: unknown): EntitlementDto {
  const item = asRecord(raw);
  return {
    code: toText(item.code),
    name: toText(item.name),
    description: toNullableText(item.description),
    limitValue: typeof item.limitValue === 'number' ? item.limitValue : null,
    period: null,
  };
}

function normalizePlan(raw: unknown): SubscriptionPlanDto {
  const item = asRecord(raw);
  return {
    id: toText(item.id),
    code: toText(item.code),
    name: toText(item.name),
    description: toNullableText(item.description),
    priceAmount: toNumber(item.priceAmount),
    currency: (toText(item.currency) || 'RUB') as SubscriptionPlanDto['currency'],
    billingPeriod: (toText(item.billingPeriod) || 'Month') as SubscriptionPlanDto['billingPeriod'],
    isActive: item.isActive !== false,
    entitlements: asArray(item.entitlements).map(normalizePlanEntitlement),
  };
}

function normalizeAdminTemplate(raw: unknown): GameTemplateDto {
  const item = asRecord(raw);
  const mask = toNumber(item.daysOfWeek);
  const days: number[] = [];
  for (let day = 1; day <= 7; day += 1) {
    if ((mask & (1 << (day - 1))) !== 0) days.push(day);
  }
  return {
    id: toText(item.id),
    name: toText(item.name),
    sportId: toText(item.sportId),
    sportName: toNullableText(item.sportName),
    venueId: toNullableText(item.venueId),
    venueName: toNullableText(item.venueName),
    levelId: toNullableText(item.levelId),
    levelName: toNullableText(item.levelName),
    durationMinutes: toNumber(item.durationMinutes),
    startTimeLocal: toText(item.startTimeLocal),
    recurrence: (toText(item.recurrence) || 'Weekly') as GameTemplateDto['recurrence'],
    daysOfWeek: days,
    startDate: toText(item.startDate),
    endDate: toNullableText(item.endDate),
    occurrences: null,
    maxPlayers: toNumber(item.maxPlayers),
    priceAmount: toNumber(item.priceAmount),
    currency: (toText(item.currency) || 'RUB') as GameTemplateDto['currency'],
    timeZoneId: toText(item.timeZoneId) || RU_DEFAULT_TIMEZONE,
    status: (toText(item.status) || 'Active') as GameTemplateDto['status'],
    generatedCount: toNumber(item.generatedGamesCount ?? item.generatedCount),
    nextOccurrenceUtc: toNullableText(item.nextOccurrenceUtc),
    organizerId: toNullableText(item.organizerId),
    organizerName: toNullableText(item.organizerDisplayName ?? item.organizerName),
  };
}

function normalizeTemplatesPage(data: unknown): PagedResult<GameTemplateDto> {
  const paged = normalizePaged<unknown>(data);
  return { ...paged, items: paged.items.map(normalizeAdminTemplate) };
}

function normalizeAdminUser(raw: unknown): UserDto {
  const item = asRecord(raw);
  const rawSubscription = item.subscription ? asRecord(item.subscription) : null;
  const subscription = rawSubscription
    ? {
        planCode: toText(rawSubscription.planCode),
        planName: toText(rawSubscription.planName) || toText(rawSubscription.planCode),
        status: toText(rawSubscription.status) as SubscriptionStatus,
        currentPeriodEnd: toText(rawSubscription.currentPeriodEnd),
      }
    : toNullableText(item.planCode)
      ? {
          planCode: toText(item.planCode),
          planName: toText(item.planName) || toText(item.planCode),
          status: 'Active' as const,
          currentPeriodEnd: '',
        }
      : null;
  return {
    id: toText(item.id),
    email: toText(item.email),
    firstName: toText(item.firstName),
    lastName: toText(item.lastName),
    photoUrl: toNullableText(item.photoUrl),
    cityId: toNullableText(item.cityId),
    cityName: toNullableText(item.cityName),
    accountStatus: (toText(item.accountStatus ?? item.status) || 'Active') as UserDto['accountStatus'],
    roles: asArray(item.roles) as UserDto['roles'],
    preferredLanguage: toText(item.preferredLanguage) || 'ru',
    emailConfirmed: item.emailConfirmed === true,
    phoneConfirmed: item.phoneConfirmed === true,
    createdAt: toText(item.createdAt),
    attendanceRate: toNumber(item.attendanceRate),
    noShowCount: toNumber(item.noShowCount),
    gamesPlayed: toNumber(item.gamesPlayed),
    subscription,
  } as UserDto;
}

function normalizeUsersPage(data: unknown): PagedResult<UserDto> {
  const paged = normalizePaged<unknown>(data);
  return { ...paged, items: paged.items.map(normalizeAdminUser) };
}

function normalizeAdminNotification(raw: unknown): NotificationDto {
  const item = asRecord(raw);
  return {
    id: toText(item.id),
    type: toText(item.type) as NotificationDto['type'],
    title: toText(item.title),
    message: toText(item.message),
    createdAt: toText(item.createdAt),
    isRead: item.isRead === true,
    userId: toNullableText(item.userId),
    userName: toNullableText(item.userDisplayName ?? item.userName),
  };
}

function normalizeAdminNotificationsPage(data: unknown): PagedResult<NotificationDto> {
  const paged = normalizePaged<unknown>(data);
  return { ...paged, items: paged.items.map(normalizeAdminNotification) };
}

function normalizeCity(raw: unknown): CityDto {
  const item = asRecord(raw);
  return {
    id: toText(item.id),
    name: toText(item.name),
    countryCode: toText(item.countryCode) || 'RU',
    timeZoneId: toText(item.timeZoneId) || RU_DEFAULT_TIMEZONE,
    isActive: item.isActive !== false,
    venuesCount: toNumber(item.venuesCount),
  };
}

function normalizeVenue(raw: unknown): VenueDto {
  const item = asRecord(raw);
  return {
    id: toText(item.id),
    cityId: toText(item.cityId),
    cityName: toNullableText(item.cityName),
    name: toText(item.name),
    address: toText(item.address),
    latitude: typeof item.latitude === 'number' ? item.latitude : null,
    longitude: typeof item.longitude === 'number' ? item.longitude : null,
    description: toNullableText(item.description),
    isActive: item.isActive !== false,
  };
}

function slugCode(value: string, fallback: string): string {
  const slug = value
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9а-яё]+/gi, '-')
    .replace(/^-+|-+$/g, '');
  return slug || fallback;
}

function normalizeSportLevel(raw: unknown, sportId: string): SportLevelDto {
  const item = asRecord(raw);
  const name = toText(item.name);
  return {
    id: toText(item.id),
    sportId: toText(item.sportId) || sportId,
    code: toText(item.code) || slugCode(name, 'level'),
    name,
    sortOrder: toNumber(item.sortOrder),
    isActive: item.isActive !== false,
  } as SportLevelDto;
}

function normalizeSportLevels(data: unknown, sportId: string): SportLevelDto[] {
  return asArray(data).map((item) => normalizeSportLevel(item, sportId));
}

function normalizeGameHistory(raw: unknown): GameHistoryEntryDto[] {
  return asArray(raw).map((entry) => {
    const item = asRecord(entry);
    return {
      id: toText(item.id),
      action: toText(item.description ?? item.action ?? item.changeType),
      field: null,
      oldValue: null,
      newValue: null,
      changedByName: toNullableText(item.changedByDisplayName),
      createdAt: toText(item.createdAt),
    };
  });
}



// ---------- Query-типы ----------

export interface PageQuery {
  page?: number;
  pageSize?: number;
}

export interface AdminUsersQuery extends PageQuery {
  search?: string;
  role?: Role | '';
  status?: AccountStatus | '';
}

export interface AdminGamesQuery extends PageQuery {
  search?: string;
  status?: GameStatus | '';
  sportId?: string;
  cityId?: string;
}

export interface AdminTemplatesQuery extends PageQuery {
  search?: string;
  status?: GameTemplateDto['status'] | '';
  sportId?: string;
}

export interface AdminComplaintsQuery extends PageQuery {
  status?: ComplaintStatus | '';
  category?: ComplaintCategory | '';
  search?: string;
}

export interface AdminBlacklistQuery extends PageQuery {
  search?: string;
  active?: 'true' | 'false' | '';
}

export interface AdminSubscriptionsQuery extends PageQuery {
  /** Статус подписки (backend: SubscriptionStatus). */
  status?: SubscriptionStatus | '';
  /** Тариф (backend: PlanId). */
  planId?: string;
  /** Пользователь (backend: UserId). */
  userId?: string;
}

export interface AdminNotificationsQuery extends PageQuery {
  type?: string;
  search?: string;
}

export interface AdminAuditQuery extends PageQuery {
  actorUserId?: string;
  entityType?: string;
  action?: string;
  search?: string;
}

export interface StatsQuery {
  from?: string;
  to?: string;
  groupBy?: 'day' | 'week';
}

// ---------- API ----------

export const adminApi = {
  dashboard: async (): Promise<DashboardDto> => normalizeDashboard(await request<unknown>('/admin/dashboard')),
  stats: async (query: StatsQuery): Promise<StatsDto> =>
    normalizeStats(await request<unknown>('/admin/stats', { query })),

  analytics: {
    forUser: (userId: string, from: string, to: string): Promise<OrganizerAnalyticsDto> =>
      request<OrganizerAnalyticsDto>('/organizer/analytics', { query: { userId, from, to } }),
  },

  users: {
    list: async (query: AdminUsersQuery): Promise<PagedResult<UserDto>> =>
      normalizeUsersPage(await request<unknown>('/admin/users', { query })),
    get: async (id: string): Promise<AdminUserDetailsDto> =>
      normalizeUserDetails(await request<unknown>(`/admin/users/${id}`)),
    updateStatus: (id: string, payload: UpdateUserStatusRequest) =>
      request<UserDto>(`/admin/users/${id}/status`, { method: 'PUT', body: payload }),
    confirmEmail: (id: string) =>
      request<AdminUserDetailsDto>(`/admin/users/${id}/confirm-email`, { method: 'POST' }),
    confirmPhone: (id: string) =>
      request<AdminUserDetailsDto>(`/admin/users/${id}/confirm-phone`, { method: 'POST' }),
    updateRoles: (id: string, payload: UpdateUserRolesRequest) =>
      request<UserDto>(`/admin/users/${id}/roles`, { method: 'PUT', body: payload }),
  },

  games: {
    list: async (query: AdminGamesQuery): Promise<PagedResult<GameDto>> =>
      normalizeAdminGamesPage(await request<unknown>('/admin/games', { query })),
    get: async (id: string): Promise<GameDto> =>
      normalizeAdminGame(await request<unknown>(`/admin/games/${id}`)),
    cancel: async (id: string, payload: CancelGameRequest): Promise<GameDto> =>
      normalizeAdminGame(await request<unknown>(`/admin/games/${id}/cancel`, { method: 'POST', body: payload })),
    participants: (id: string) => request<GameParticipantsDto>(`/games/${id}/participants`),
    history: async (id: string): Promise<GameHistoryEntryDto[]> =>
      normalizeGameHistory(await request<unknown>(`/games/${id}/history`)),
  },

  templates: {
    list: async (query: AdminTemplatesQuery): Promise<PagedResult<GameTemplateDto>> =>
      normalizeTemplatesPage(await request<unknown>('/admin/game-templates', { query })),
    pause: (id: string, paused: boolean) =>
      request<GameTemplateDto>(`/game-templates/${id}/pause`, { method: 'POST', body: { paused } }),
    remove: (id: string) => request<void>(`/game-templates/${id}`, { method: 'DELETE' }),
  },

  complaints: {
    list: async (query: AdminComplaintsQuery): Promise<PagedResult<ComplaintDto>> =>
      normalizeComplaintsPage(await request<unknown>('/admin/complaints', { query })),
    get: async (id: string): Promise<ComplaintDto> =>
      normalizeComplaint(await request<unknown>(`/admin/complaints/${id}`)),
    resolve: async (id: string, payload: ResolveComplaintRequest): Promise<ComplaintDto> =>
      normalizeComplaint(await request<unknown>(`/admin/complaints/${id}`, { method: 'PUT', body: payload })),
  },

  blacklist: {
    list: async (query: AdminBlacklistQuery): Promise<PagedResult<BlacklistEntryDto>> =>
      normalizeBlacklist(await request<unknown>('/admin/blacklist', { query })),
    remove: (id: string) => request<void>(`/admin/blacklist/${id}`, { method: 'DELETE' }),
  },

  subscriptions: {
    list: async (query: AdminSubscriptionsQuery): Promise<PagedResult<AdminSubscriptionDto>> =>
      normalizeSubscriptions2(await request<unknown>('/admin/subscriptions', { query })),
    getForUser: async (userId: string): Promise<AdminSubscriptionDto[]> =>
      asArray(await request<unknown>(`/admin/subscriptions/users/${userId}`)).map(
        normalizeAdminSubscription,
      ),
    activate: async (payload: ActivateSubscriptionRequest): Promise<AdminSubscriptionDto> =>
      normalizeAdminSubscription(
        await request<unknown>('/admin/subscriptions/activate', { method: 'POST', body: payload }),
      ),
    pause: async (id: string, payload?: PauseSubscriptionRequest): Promise<AdminSubscriptionDto> =>
      normalizeAdminSubscription(
        await request<unknown>(`/admin/subscriptions/${id}/pause`, {
          method: 'POST',
          body: payload ?? {},
        }),
      ),
    resume: async (id: string): Promise<AdminSubscriptionDto> =>
      normalizeAdminSubscription(
        await request<unknown>(`/admin/subscriptions/${id}/resume`, { method: 'POST' }),
      ),
    delete: (id: string): Promise<void> =>
      request<void>(`/admin/subscriptions/${id}`, { method: 'DELETE' }),
    confirmPayment: async (id: string): Promise<AdminSubscriptionDto> =>
      normalizeAdminSubscription(
        await request<unknown>(`/admin/subscriptions/${id}/confirm-payment`, { method: 'POST' }),
      ),
    rejectPayment: async (id: string, reason?: string | null): Promise<AdminSubscriptionDto> =>
      normalizeAdminSubscription(
        await request<unknown>(`/admin/subscriptions/${id}/reject-payment`, {
          method: 'POST',
          body: { reason: reason?.trim() || null } satisfies RejectSubscriptionPaymentRequest,
        }),
      ),
    plans: async (): Promise<SubscriptionPlanDto[]> =>
      asArray(await request<unknown>('/admin/plans')).map(normalizePlan),
    createPlan: (payload: CreatePlanRequest) =>
      request<SubscriptionPlanDto>('/admin/plans', { method: 'POST', body: payload }),
    updatePlan: (id: string, payload: CreatePlanRequest) =>
      request<SubscriptionPlanDto>(`/admin/plans/${id}`, { method: 'PUT', body: payload }),
    deletePlan: (id: string) => request<void>(`/admin/plans/${id}`, { method: 'DELETE' }),
    updateEntitlements: (id: string, payload: UpdatePlanEntitlementsRequest) =>
      request<SubscriptionPlanDto>(`/admin/plans/${id}/entitlements`, { method: 'PUT', body: payload }),
  },

  sports: {
    list: async (): Promise<SportDto[]> => normalizeSports(await request<unknown>('/admin/sports')),
    create: (payload: UpsertSportRequest) =>
      request<SportDto>('/admin/sports', { method: 'POST', body: payload }),
    update: (id: string, payload: UpsertSportRequest) =>
      request<SportDto>(`/admin/sports/${id}`, { method: 'PUT', body: payload }),
    remove: (id: string) => request<void>(`/admin/sports/${id}`, { method: 'DELETE' }),
    levels: async (sportId: string): Promise<SportLevelDto[]> =>
      normalizeSportLevels(await request<unknown>(`/admin/sports/${sportId}/levels`), sportId),
    createLevel: async (sportId: string, payload: UpsertSportLevelRequest): Promise<SportLevelDto> =>
      normalizeSportLevel(await request<unknown>(`/admin/sports/${sportId}/levels`, { method: 'POST', body: payload }), sportId),
    updateLevel: async (sportId: string, levelId: string, payload: UpsertSportLevelRequest): Promise<SportLevelDto> =>
      normalizeSportLevel(await request<unknown>(`/admin/sports/${sportId}/levels/${levelId}`, { method: 'PUT', body: payload }), sportId),
    removeLevel: (sportId: string, levelId: string) =>
      request<void>(`/admin/sports/${sportId}/levels/${levelId}`, { method: 'DELETE' }),
  },

  cities: {
    list: async (): Promise<CityDto[]> => asArray(await request<unknown>('/admin/cities')).map(normalizeCity),
    create: async (payload: UpsertCityRequest): Promise<CityDto> =>
      normalizeCity(await request<unknown>('/admin/cities', { method: 'POST', body: payload })),
    update: async (id: string, payload: UpsertCityRequest): Promise<CityDto> =>
      normalizeCity(await request<unknown>(`/admin/cities/${id}`, { method: 'PUT', body: payload })),
    remove: (id: string) => request<void>(`/admin/cities/${id}`, { method: 'DELETE' }),
  },

  venues: {
    list: async (query?: { cityId?: string; search?: string }): Promise<VenueDto[]> =>
      asArray(await request<unknown>('/admin/venues', { query })).map(normalizeVenue),
    create: async (payload: UpsertVenueRequest): Promise<VenueDto> =>
      normalizeVenue(await request<unknown>('/admin/venues', { method: 'POST', body: payload })),
    update: async (id: string, payload: UpsertVenueRequest): Promise<VenueDto> =>
      normalizeVenue(await request<unknown>(`/admin/venues/${id}`, { method: 'PUT', body: payload })),
    remove: (id: string) => request<void>(`/admin/venues/${id}`, { method: 'DELETE' }),
  },

  notifications: {
    list: async (query: AdminNotificationsQuery): Promise<PagedResult<NotificationDto>> =>
      normalizeAdminNotificationsPage(await request<unknown>('/admin/notifications', { query })),
    broadcast: async (payload: BroadcastRequest): Promise<{ sentCount: number }> => {
      const result = asRecord(await request<unknown>('/admin/notifications/broadcast', { method: 'POST', body: payload }));
      return { sentCount: toNumber(result.recipients ?? result.created ?? result.sentCount) };
    },
  },

  settings: {
    get: async (): Promise<SystemSettingDto[]> => normalizeSettings(await request<unknown>('/admin/settings')),
    update: async (payload: UpdateSettingsRequest): Promise<SystemSettingDto[]> =>
      normalizeSettings(await request<unknown>('/admin/settings', { method: 'PUT', body: payload })),
  },

  systemInfo: (): Promise<AdminSystemInfoDto> =>
    request<AdminSystemInfoDto>('/admin/system/info'),

  audit: {
    list: async (query: AdminAuditQuery): Promise<PagedResult<AuditLogDto>> =>
      normalizeAuditPage(await request<unknown>('/admin/audit', { query })),
  },
};

export interface DemoAccountDto {
  role: 'player' | 'admin' | 'moderator';
  email: string;
  password: string;
}

/** Публичная информация о режиме API (Production не отдаёт демо-доступы). */
export interface SystemInfoDto {
  environment: string;
  demoAccessEnabled: boolean;
  demoAccounts: DemoAccountDto[];
}

export const legalApi = {
  get: (code: string) => request<LegalDocumentDto>(`/legal/documents/${encodeURIComponent(code)}`, { auth: false }),
};

export const systemApi = {
  info: () => request<SystemInfoDto>('/system/info'),
};

export const referenceApi = {
  sports: () => request<SportDto[]>('/sports'),
  sportLevels: (sportId: string) => request<SportLevelDto[]>(`/sports/${sportId}/levels`),
  cities: () => request<CityDto[]>('/cities'),
  venues: (query?: { cityId?: string; search?: string }) =>
    request<VenueDto[]>('/venues', { query }),
  entitlements: () => request<EntitlementDto[]>('/entitlements'),
};

/** Карта: геокодирование адреса на сервере (браузеру не нужен доступ к Nominatim напрямую). */
export const mapApi = {
  geocode: (query: string) =>
    request<{ items: GeocodeResultDto[] }>('/map/geocode', { query: { query } }),
};

export const notificationsApi = {
  list: (query: { page?: number; pageSize?: number; unreadOnly?: boolean }) =>
    request<PagedResult<NotificationDto>>('/notifications', { query }),
  unreadCount: () => request<{ count: number }>('/notifications/unread-count'),
  read: (id: string) => request<void>(`/notifications/${id}/read`, { method: 'POST' }),
  readAll: () => request<void>('/notifications/read-all', { method: 'POST' }),
};

// ---------- Кабинет игрока ----------

export interface PlayerCatalogQuery {
  page?: number;
  pageSize?: number;
  search?: string;
  sportId?: string;
  cityId?: string;
  levelId?: string;
  dateFrom?: string;
  dateTo?: string;
  timeFrom?: string;
  timeTo?: string;
  freeOnly?: boolean;
  maxPrice?: number;
  minFreePlaces?: number;
  status?: GameStatus;
  sort?: 'startAt' | 'distance' | 'createdAt' | 'popularity';
  lat?: number;
  lng?: number;
  radiusKm?: number;
}

export interface MyGamesQuery {
  scope?: 'upcoming' | 'past';
  role?: 'organizer' | 'player';
  page?: number;
  pageSize?: number;
}

function normalizeMyGame(raw: unknown): MyGameDto {
  const item = asRecord(raw);
  const maxPlayers = toNumber(item.maxPlayers);
  const occupiedPlaces = toNumber(item.occupiedPlaces);
  return {
    id: toText(item.id),
    name: toText(item.name),
    sportName: toText(item.sportName),
    cityName: toNullableText(item.cityName),
    venueName: toNullableText(item.venueName),
    startDateTimeUtc: toText(item.startDateTimeUtc),
    endDateTimeUtc: toText(item.endDateTimeUtc),
    status: (toText(item.status) || 'Open') as MyGameDto['status'],
    role: (toText(item.role) === 'organizer' ? 'organizer' : 'player') as MyGameDto['role'],
    myParticipantStatus: (toNullableText(item.myParticipantStatus) as MyGameDto['myParticipantStatus']) ?? null,
    maxPlayers,
    occupiedPlaces,
    waitlistCount: toNumber(item.waitlistCount),
    freePlaces: Math.max(0, typeof item.freePlaces === 'number' ? item.freePlaces : maxPlayers - occupiedPlaces),
    priceAmount: toNumber(item.priceAmount),
    currency: (toText(item.currency) || 'RUB') as MyGameDto['currency'],
  };
}

function normalizeMyGamesPage(data: unknown): PagedResult<MyGameDto> {
  const paged = normalizePaged<unknown>(data);
  return { ...paged, items: paged.items.map(normalizeMyGame) };
}

function normalizeRatings(data: unknown): GameRatingDto[] {
  return asArray(data).map((entry) => {
    const item = asRecord(entry);
    return {
      id: toText(item.id),
      gameId: toText(item.gameId),
      fromUserId: toText(item.fromUserId),
      fromDisplayName: toText(item.fromDisplayName) || 'Игрок',
      toUserId: toText(item.toUserId),
      toDisplayName: toText(item.toDisplayName) || 'Игрок',
      score: toNumber(item.score),
      comment: toNullableText(item.comment),
      createdAt: toText(item.createdAt),
    };
  });
}

function normalizePreferences(data: unknown): NotificationPreferencesDto {
  const record = asRecord(data);
  const perTypeRaw = asRecord(record.perType);
  const perType: NotificationPreferencesDto['perType'] = {};
  for (const [type, value] of Object.entries(perTypeRaw)) {
    const channels = asRecord(value);
    perType[type] = {
      push: channels.push !== false,
      email: channels.email !== false,
      inApp: channels.inApp !== false,
    };
  }
  return {
    pushEnabled: record.pushEnabled !== false,
    emailEnabled: record.emailEnabled !== false,
    perType,
  };
}

function normalizeEntitlementState(raw: unknown): EntitlementStateDto {
  const item = asRecord(raw);
  return {
    code: toText(item.code),
    name: toText(item.name),
    usedCount: toNumber(item.usedCount),
    limitValue: typeof item.limitValue === 'number' ? item.limitValue : null,
    periodDays: typeof item.periodDays === 'number' ? item.periodDays : null,
    remaining: typeof item.remaining === 'number' ? item.remaining : null,
  };
}

function normalizePlayerSubscription(raw: unknown): PlayerSubscriptionDto {
  const item = asRecord(raw);
  return {
    id: toText(item.id),
    planCode: toText(item.planCode),
    planName: toText(item.planName),
    status: normalizeSubscriptionStatus(item.status),
    startedAt: toText(item.startedAt),
    currentPeriodStart: toText(item.currentPeriodStart),
    currentPeriodEnd: toText(item.currentPeriodEnd),
    autoRenew: item.autoRenew !== false,
    cancelledAt: toNullableText(item.cancelledAt),
    provider: normalizePaymentProvider(item.provider),
    entitlements: asArray(item.entitlements).map(normalizeEntitlementState),
  };
}

function normalizeMySubscription(data: unknown): MySubscriptionDto {
  const record = asRecord(data);
  const subscription = record.subscription ? asRecord(record.subscription) : null;
  return {
    subscription: subscription ? normalizePlayerSubscription(subscription) : null,
    entitlements: asArray(record.entitlements).map(normalizeEntitlementState),
  };
}

export const playerApi = {
  /** Каталог игр (docs/API.md §Игры): фильтры и сортировка выполняются сервером. */
  catalog: (query: PlayerCatalogQuery): Promise<PagedResult<GameDto>> =>
    request<PagedResult<GameDto>>('/games', { query }),
  game: (id: string): Promise<GameDto> => request<GameDto>(`/games/${id}`),
  createGameTeam: (id: string, name: string): Promise<GameDto> =>
    request<GameDto>(`/games/${id}/teams`, { method: 'POST', body: { name } }),
  joinGameTeam: (id: string, teamId: string): Promise<GameDto> =>
    request<GameDto>(`/games/${id}/teams/${teamId}/join`, { method: 'POST' }),
  addGameTeamMembers: (id: string, teamId: string, userIds: string[]): Promise<GameDto> =>
    request<GameDto>(`/games/${id}/teams/${teamId}/members`, { method: 'POST', body: { userIds } }),
  participants: (id: string): Promise<GameParticipantsDto> =>
    request<GameParticipantsDto>(`/games/${id}/participants`),
  history: async (id: string): Promise<GameHistoryEntryDto[]> =>
    normalizeGameHistory(await request<unknown>(`/games/${id}/history`)),

  join: (id: string, guests = 0): Promise<ParticipationResultDto> =>
    request<ParticipationResultDto>(`/games/${id}/join`, { method: 'POST', body: { guests } }),
  leave: (id: string, reason?: string | null): Promise<ParticipationResultDto> =>
    request<ParticipationResultDto>(`/games/${id}/leave`, { method: 'POST', body: { reason } }),
  cancelGame: (id: string, reason: string): Promise<GameDto> =>
    request<GameDto>(`/games/${id}/cancel`, { method: 'POST', body: { reason } }),
  removeParticipant: (gameId: string, userId: string, reason: string): Promise<unknown> =>
    request<unknown>(`/games/${gameId}/participants/${userId}/remove`, {
      method: 'POST',
      body: { reason },
    }),
  promoteParticipant: (gameId: string, userId: string): Promise<unknown> =>
    request<unknown>(`/games/${gameId}/participants/${userId}/promote`, { method: 'POST' }),
  attendance: (gameId: string): Promise<GameAttendanceDto> =>
    request<GameAttendanceDto>(`/games/${gameId}/attendance`),

  markAttendance: (gameId: string, marks: AttendanceMarkPayload[]): Promise<unknown> =>
    request<unknown>(`/games/${gameId}/attendance`, { method: 'POST', body: { marks } }),

  organizerAnalytics: (from: string, to: string): Promise<OrganizerAnalyticsDto> =>
    request<OrganizerAnalyticsDto>('/organizer/analytics', { query: { from, to } }),

  ratings: async (gameId: string): Promise<GameRatingDto[]> =>
    normalizeRatings(await request<unknown>(`/games/${gameId}/ratings`)),
  submitRatings: (gameId: string, payload: SubmitRatingsPayload): Promise<unknown> =>
    request<unknown>(`/games/${gameId}/ratings`, { method: 'POST', body: payload }),

  createGame: (payload: CreateGamePayload): Promise<GameDto> =>
    request<GameDto>('/games', { method: 'POST', body: payload }),
  updateGame: (gameId: string, payload: UpdateGamePayload): Promise<GameDto> =>
    request<GameDto>(`/games/${gameId}`, { method: 'PUT', body: payload }),
  uploadGamePhoto: async (gameId: string, file: File): Promise<string> => {
    const result = await uploadFile<{ url: string }>(`/games/${gameId}/photo`, file);
    return result.url;
  },
  setGameCover: async (gameId: string, photoId: string): Promise<string> => {
    const result = await request<{ url: string }>(`/games/${gameId}/photos/${photoId}/cover`, { method: 'POST' });
    return result.url;
  },
  deleteGamePhoto: (gameId: string, photoId: string): Promise<void> =>
    request<void>(`/games/${gameId}/photos/${photoId}`, { method: 'DELETE' }),
  uploadMyPhoto: async (file: File): Promise<string> => {
    const result = await uploadFile<{ url: string }>('/users/me/photo', file);
    return result.url;
  },


  venues: {
    mine: (): Promise<VenueDto[]> => request<VenueDto[]>('/venues/my'),
    create: (payload: VenuePayload): Promise<VenueDto> =>
      request<VenueDto>('/venues', { method: 'POST', body: payload }),
    update: (venueId: string, payload: Partial<VenuePayload> & { isActive?: boolean }): Promise<VenueDto> =>
      request<VenueDto>(`/venues/${venueId}`, { method: 'PUT', body: payload }),
    remove: (venueId: string): Promise<void> =>
      request<void>(`/venues/${venueId}`, { method: 'DELETE' }),
    availability: (
      venueId: string,
      startUtc: string,
      durationMinutes: number,
      excludeGameId?: string,
    ): Promise<VenueAvailabilityDto> =>
      request<VenueAvailabilityDto>(`/venues/${venueId}/availability`, {
        query: { startUtc, durationMinutes, excludeGameId },
      }),
  },
  myGames: async (query: MyGamesQuery): Promise<PagedResult<MyGameDto>> =>
    normalizeMyGamesPage(await request<unknown>('/users/me/games', { query })),
  attendanceSummary: (): Promise<AttendanceSummaryDto> =>
    request<AttendanceSummaryDto>('/users/me/attendance-summary'),
  me: (): Promise<MyProfileDto> => request<MyProfileDto>('/users/me'),
  updateMe: (
    payload: Partial<UserDto> & { cityId?: string | null; phoneNumber?: string | null },
  ): Promise<UserDto> => request<UserDto>('/users/me', { method: 'PUT', body: payload }),
  updateSports: (sports: Array<{ sportId: string; levelId: string | null }>): Promise<UserDto> =>
    request<UserDto>('/users/me/sports', { method: 'PUT', body: { sports } }),
  publicProfile: (userId: string): Promise<PublicUserProfileDto> =>
    request<PublicUserProfileDto>(`/users/${userId}`),
  userRatings: async (userId: string): Promise<GameRatingDto[]> =>
    normalizeRatings(await request<unknown>(`/users/${userId}/ratings`, { query: { page: 1, pageSize: 50 } })),

  preferences: {
    get: async (): Promise<NotificationPreferencesDto> =>
      normalizePreferences(await request<unknown>('/notification-preferences')),
    update: async (payload: {
      pushEnabled?: boolean;
      emailEnabled?: boolean;
      perType?: Record<string, { push?: boolean; email?: boolean; inApp?: boolean }>;
    }): Promise<NotificationPreferencesDto> =>
      normalizePreferences(
        await request<unknown>('/notification-preferences', { method: 'PUT', body: payload }),
      ),
  },

  subscriptions: {
    plans: async (): Promise<SubscriptionPlanDto[]> =>
      asArray(await request<unknown>('/subscriptions/plans')).map(normalizePlan),
    me: async (): Promise<MySubscriptionDto> =>
      normalizeMySubscription(await request<unknown>('/subscriptions/me')),
    checkout: async (planCode: string, acceptOrganizerAgreement: boolean): Promise<PlayerSubscriptionDto> =>
      normalizePlayerSubscription(
        await request<unknown>('/subscriptions/checkout', {
          method: 'POST',
          body: { planCode, acceptOrganizerAgreement },
        }),
      ),
    simulatePayment: async (subscriptionId: string): Promise<PlayerSubscriptionDto> =>
      normalizePlayerSubscription(
        await request<unknown>(`/subscriptions/${subscriptionId}/simulate-payment`, {
          method: 'POST',
        }),
      ),
    cancel: async (): Promise<PlayerSubscriptionDto> =>
      normalizePlayerSubscription(
        await request<unknown>('/subscriptions/cancel', { method: 'POST', body: {} }),
      ),
  },
};
