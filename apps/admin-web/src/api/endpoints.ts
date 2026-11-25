import { request } from './client';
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
  GameDto,
  GameHistoryEntryDto,
  GameParticipantsDto,
  GameStatus,
  GameTemplateDto,
  NotificationDto,
  PagedResult,
  ResolveComplaintRequest,
  Role,
  StatsDto,
  SubscriptionDto,
  SubscriptionPlanDto,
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
    createdAt: toText(rawUser.createdAt),
    lastLoginAt: toNullableText(rawUser.lastLoginAt),
    attendanceRate: 0,
    noShowCount: 0,
    gamesPlayed: 0,
    sports: asArray(rawUser.sports),
  } as unknown as UserDto;
  const stats = asRecord(record.stats ?? record.statistics);
  const sessions = asArray(record.sessions ?? record.activeSessions) as AdminUserDetailsDto['sessions'];
  return {
    user,
    sessions,
    subscription: (record.subscription ?? record.currentSubscription ?? null) as AdminUserDetailsDto['subscription'],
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

function normalizePlans(data: unknown): SubscriptionPlanDto[] {
  return normalizeArray<SubscriptionPlanDto>(data, 'plans').map((plan) => ({
    ...plan,
    entitlements: Array.isArray(plan.entitlements) ? plan.entitlements : [],
  }));
}

function normalizeSports(data: unknown): SportDto[] {
  return normalizeArray<SportDto>(data, 'sports').map((sport) => ({
    ...sport,
    levels: Array.isArray(sport.levels) ? sport.levels : undefined,
  }));
}

function normalizeCities(data: unknown): CityDto[] {
  return normalizeArray<CityDto>(data, 'cities');
}

function normalizeVenues(data: unknown): VenueDto[] {
  return normalizeArray<VenueDto>(data, 'venues');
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

function normalizeSubscriptions(data: unknown): PagedResult<SubscriptionDto> {
  return normalizePaged<SubscriptionDto>(data);
}

function normalizeAudit(data: unknown): PagedResult<AuditLogDto> {
  return normalizePaged<AuditLogDto>(data);
}

function normalizeNotifications(data: unknown): PagedResult<NotificationDto> {
  return normalizePaged<NotificationDto>(data);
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
  search?: string;
  status?: string;
  planCode?: string;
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

  users: {
    list: (query: AdminUsersQuery) => request<PagedResult<UserDto>>('/admin/users', { query }),
    get: async (id: string): Promise<AdminUserDetailsDto> =>
      normalizeUserDetails(await request<unknown>(`/admin/users/${id}`)),
    updateStatus: (id: string, payload: UpdateUserStatusRequest) =>
      request<UserDto>(`/admin/users/${id}/status`, { method: 'PUT', body: payload }),
    updateRoles: (id: string, payload: UpdateUserRolesRequest) =>
      request<UserDto>(`/admin/users/${id}/roles`, { method: 'PUT', body: payload }),
  },

  games: {
    list: (query: AdminGamesQuery) => request<PagedResult<GameDto>>('/admin/games', { query }),
    get: (id: string) => request<GameDto>(`/admin/games/${id}`),
    cancel: (id: string, payload: CancelGameRequest) =>
      request<GameDto>(`/admin/games/${id}/cancel`, { method: 'POST', body: payload }),
    participants: (id: string) => request<GameParticipantsDto>(`/games/${id}/participants`),
    history: (id: string) => request<GameHistoryEntryDto[]>(`/games/${id}/history`),
  },

  templates: {
    list: (query: AdminTemplatesQuery) =>
      request<unknown>('/admin/game-templates', { query }).then((data) => normalizePaged<GameTemplateDto>(data)),
    pause: (id: string, paused: boolean) =>
      request<GameTemplateDto>(`/game-templates/${id}/pause`, { method: 'POST', body: { paused } }),
    remove: (id: string) => request<void>(`/game-templates/${id}`, { method: 'DELETE' }),
  },

  complaints: {
    list: (query: AdminComplaintsQuery) =>
      request<PagedResult<ComplaintDto>>('/admin/complaints', { query }),
    get: (id: string) => request<ComplaintDto>(`/admin/complaints/${id}`),
    resolve: (id: string, payload: ResolveComplaintRequest) =>
      request<ComplaintDto>(`/admin/complaints/${id}`, { method: 'PUT', body: payload }),
  },

  blacklist: {
    list: async (query: AdminBlacklistQuery): Promise<PagedResult<BlacklistEntryDto>> =>
      normalizeBlacklist(await request<unknown>('/admin/blacklist', { query })),
    remove: (id: string) => request<void>(`/admin/blacklist/${id}`, { method: 'DELETE' }),
  },

  subscriptions: {
    list: async (query: AdminSubscriptionsQuery): Promise<PagedResult<SubscriptionDto>> =>
      normalizeSubscriptions(await request<unknown>('/admin/subscriptions', { query })),
    plans: async (): Promise<SubscriptionPlanDto[]> =>
      normalizePlans(await request<unknown>('/admin/plans')),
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
    levels: (sportId: string) =>
      request<SportLevelDto[]>(`/admin/sports/${sportId}/levels`),
    createLevel: (sportId: string, payload: UpsertSportLevelRequest) =>
      request<SportLevelDto>(`/admin/sports/${sportId}/levels`, { method: 'POST', body: payload }),
    updateLevel: (sportId: string, levelId: string, payload: UpsertSportLevelRequest) =>
      request<SportLevelDto>(`/admin/sports/${sportId}/levels/${levelId}`, { method: 'PUT', body: payload }),
    removeLevel: (sportId: string, levelId: string) =>
      request<void>(`/admin/sports/${sportId}/levels/${levelId}`, { method: 'DELETE' }),
  },

  cities: {
    list: async (): Promise<CityDto[]> => normalizeCities(await request<unknown>('/admin/cities')),
    create: (payload: UpsertCityRequest) => request<CityDto>('/admin/cities', { method: 'POST', body: payload }),
    update: (id: string, payload: UpsertCityRequest) =>
      request<CityDto>(`/admin/cities/${id}`, { method: 'PUT', body: payload }),
    remove: (id: string) => request<void>(`/admin/cities/${id}`, { method: 'DELETE' }),
  },

  venues: {
    list: async (query?: { cityId?: string; search?: string }): Promise<VenueDto[]> =>
      normalizeVenues(await request<unknown>('/admin/venues', { query })),
    create: (payload: UpsertVenueRequest) => request<VenueDto>('/admin/venues', { method: 'POST', body: payload }),
    update: (id: string, payload: UpsertVenueRequest) =>
      request<VenueDto>(`/admin/venues/${id}`, { method: 'PUT', body: payload }),
    remove: (id: string) => request<void>(`/admin/venues/${id}`, { method: 'DELETE' }),
  },

  notifications: {
    list: async (query: AdminNotificationsQuery): Promise<PagedResult<NotificationDto>> =>
      normalizeNotifications(await request<unknown>('/admin/notifications', { query })),
    broadcast: (payload: BroadcastRequest) =>
      request<{ sentCount: number }>('/admin/notifications/broadcast', { method: 'POST', body: payload }),
  },

  settings: {
    get: async (): Promise<SystemSettingDto[]> => normalizeSettings(await request<unknown>('/admin/settings')),
    update: async (payload: UpdateSettingsRequest): Promise<SystemSettingDto[]> =>
      normalizeSettings(await request<unknown>('/admin/settings', { method: 'PUT', body: payload })),
  },

  audit: {
    list: async (query: AdminAuditQuery): Promise<PagedResult<AuditLogDto>> =>
      normalizeAudit(await request<unknown>('/admin/audit', { query })),
  },
};

export const referenceApi = {
  sports: () => request<SportDto[]>('/sports'),
  sportLevels: (sportId: string) => request<SportLevelDto[]>(`/sports/${sportId}/levels`),
  cities: () => request<CityDto[]>('/cities'),
  venues: (query?: { cityId?: string; search?: string }) =>
    request<VenueDto[]>('/venues', { query }),
  entitlements: () => request<EntitlementDto[]>('/entitlements'),
};

export const notificationsApi = {
  list: (query: { page?: number; pageSize?: number; unreadOnly?: boolean }) =>
    request<PagedResult<NotificationDto>>('/notifications', { query }),
  unreadCount: () => request<{ count: number }>('/notifications/unread-count'),
  read: (id: string) => request<void>(`/notifications/${id}/read`, { method: 'POST' }),
  readAll: () => request<void>('/notifications/read-all', { method: 'POST' }),
};
