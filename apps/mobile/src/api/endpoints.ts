import { apiRequest, apiUpload } from '@/api/client';
import type {
  AppNotificationDto,
  AttendanceSummaryDto,
  GameAttendanceDto,
  AuthResponse,
  BlacklistEntryDto,
  CancelGameRequest,
  CheckoutRequest,
  CityDto,
  ComplaintDto,
  CreateBlacklistEntryRequest,
  CreateComplaintRequest,
  CreateGameRequest,
  CreateTemplateRequest,
  GameDto,
  GameHistoryEntryDto,
  GameParticipantsDto,
  GameTemplateDto,
  IsoDateTime,
  LeaveGameRequest,
  LegalDocumentDto,
  LoginRequest,
  MySubscriptionDto,
  OrganizerAnalyticsDto,
  NotificationPreferences,
  PagedResult,
  ParticipationDto,
  PauseTemplateRequest,
  RatingDto,
  RegisterRequest,
  RemoveParticipantRequest,
  ResetPasswordRequest,
  SessionDto,
  SportDto,
  SportLevelDto,
  SubmitAttendanceRequest,
  SubmitRatingsRequest,
  SubscriptionDto,
  SubscriptionPlanDto,
  UnreadCountDto,
  UpdateGameRequest,
  UpdateProfileRequest,
  UpdateUserSportsRequest,
  UserDto,
  VenueDto,
} from '@/api/types';

function unwrapItems<T>(value: T[] | PagedResult<T> | null | undefined): T[] {
  if (!value) return [];
  if (Array.isArray(value)) return value;
  return Array.isArray(value.items) ? value.items : [];
}

export type MyGamesRole = 'organizer' | 'player';
export type MyGamesScope = 'upcoming' | 'past';

export const authApi = {
  register(payload: RegisterRequest): Promise<AuthResponse> {
    return apiRequest<AuthResponse>('/api/auth/register', {
      method: 'POST',
      body: payload,
      auth: false,
    });
  },
  login(payload: LoginRequest): Promise<AuthResponse> {
    return apiRequest<AuthResponse>('/api/auth/login', {
      method: 'POST',
      body: payload,
      auth: false,
    });
  },
  refresh(refreshToken: string): Promise<AuthResponse> {
    return apiRequest<AuthResponse>('/api/auth/refresh', {
      method: 'POST',
      body: { refreshToken },
      auth: false,
    });
  },
  logout(refreshToken: string): Promise<void> {
    return apiRequest<void>('/api/auth/logout', {
      method: 'POST',
      body: { refreshToken },
      retryOnUnauthorized: false,
    });
  },
  logoutAll(): Promise<void> {
    return apiRequest<void>('/api/auth/logout-all', { method: 'POST' });
  },
  forgotPassword(email: string): Promise<void> {
    return apiRequest<void>('/api/auth/forgot-password', {
      method: 'POST',
      body: { email },
      auth: false,
    });
  },
  resetPassword(payload: ResetPasswordRequest): Promise<void> {
    return apiRequest<void>('/api/auth/reset-password', {
      method: 'POST',
      body: payload,
      auth: false,
    });
  },
  confirmEmail(payload: { userId: string; token: string }): Promise<void> {
    return apiRequest<void>('/api/auth/confirm-email', {
      method: 'POST',
      body: payload,
      auth: false,
    });
  },
  resendConfirmation(email: string): Promise<void> {
    return apiRequest<void>('/api/auth/resend-confirmation', {
      method: 'POST',
      body: { email },
      auth: false,
    });
  },
  async sessions(): Promise<SessionDto[]> {
    const response = await apiRequest<SessionDto[] | PagedResult<SessionDto>>('/api/auth/sessions');
    return unwrapItems(response);
  },
  revokeSession(id: string): Promise<void> {
    return apiRequest<void>(`/api/auth/sessions/${encodeURIComponent(id)}`, { method: 'DELETE' });
  },
};

export const usersApi = {
  me(): Promise<UserDto> {
    return apiRequest<UserDto>('/api/users/me');
  },
  updateMe(payload: UpdateProfileRequest): Promise<UserDto> {
    return apiRequest<UserDto>('/api/users/me', { method: 'PUT', body: payload });
  },
  updateSports(payload: UpdateUserSportsRequest): Promise<UserDto> {
    return apiRequest<UserDto>('/api/users/me/sports', { method: 'PUT', body: payload });
  },
  uploadPhoto(formData: FormData): Promise<UserDto> {
    return apiUpload<UserDto>('/api/users/me/photo', formData);
  },
  user(id: string): Promise<UserDto> {
    return apiRequest<UserDto>(`/api/users/${encodeURIComponent(id)}`);
  },
  async userRatings(
    id: string,
    page: number = 1,
    pageSize: number = 20,
  ): Promise<PagedResult<RatingDto>> {
    return apiRequest<PagedResult<RatingDto>>(`/api/users/${encodeURIComponent(id)}/ratings`, {
      query: { page, pageSize },
    });
  },
  async myGames(role: MyGamesRole, scope: MyGamesScope): Promise<GameDto[]> {
    const response = await apiRequest<GameDto[] | PagedResult<GameDto>>('/api/users/me/games', {
      query: { role, scope },
    });
    return unwrapItems(response);
  },
  attendanceSummary(): Promise<AttendanceSummaryDto> {
    return apiRequest<AttendanceSummaryDto>('/api/users/me/attendance-summary');
  },
  deleteMe(): Promise<void> {
    return apiRequest<void>('/api/users/me', { method: 'DELETE' });
  },
};

export const catalogApi = {
  async sports(): Promise<SportDto[]> {
    const response = await apiRequest<SportDto[] | PagedResult<SportDto>>('/api/sports', {
      auth: false,
    });
    return unwrapItems(response);
  },
  async levels(sportId: string): Promise<SportLevelDto[]> {
    const response = await apiRequest<SportLevelDto[] | PagedResult<SportLevelDto>>(
      `/api/sports/${encodeURIComponent(sportId)}/levels`,
      { auth: false },
    );
    return unwrapItems(response);
  },
  async cities(search?: string): Promise<CityDto[]> {
    const response = await apiRequest<CityDto[] | PagedResult<CityDto>>('/api/cities', {
      query: { search },
      auth: false,
    });
    return unwrapItems(response);
  },
  async venues(cityId?: string | null, search?: string): Promise<VenueDto[]> {
    const response = await apiRequest<VenueDto[] | PagedResult<VenueDto>>('/api/venues', {
      query: { cityId, search },
      auth: false,
    });
    return unwrapItems(response);
  },
  venue(id: string): Promise<VenueDto> {
    return apiRequest<VenueDto>(`/api/venues/${encodeURIComponent(id)}`, { auth: false });
  },
  async entitlements(): Promise<Array<{ code: string; name?: string; limitValue?: number | null; period?: string | null }>> {
    const response = await apiRequest<Array<{ code: string; name?: string; limitValue?: number | null; period?: string | null }>>(
      '/api/entitlements',
      { auth: false },
    );
    return Array.isArray(response) ? response : [];
  },
};

export const gamesApi = {
  list(query: Record<string, string>): Promise<PagedResult<GameDto>> {
    return apiRequest<PagedResult<GameDto>>('/api/games', { query });
  },
  createTeam(id: string, name: string): Promise<GameDto> {
    return apiRequest<GameDto>(`/api/games/${encodeURIComponent(id)}/teams`, {
      method: 'POST',
      body: { name },
    });
  },
  joinTeam(id: string, teamId: string): Promise<GameDto> {
    return apiRequest<GameDto>(
      `/api/games/${encodeURIComponent(id)}/teams/${encodeURIComponent(teamId)}/join`,
      { method: 'POST' },
    );
  },
  addTeamMembers(id: string, teamId: string, userIds: string[]): Promise<GameDto> {
    return apiRequest<GameDto>(
      `/api/games/${encodeURIComponent(id)}/teams/${encodeURIComponent(teamId)}/members`,
      { method: 'POST', body: { userIds } },
    );
  },
  create(payload: CreateGameRequest): Promise<GameDto> {
    return apiRequest<GameDto>('/api/games', { method: 'POST', body: payload });
  },
  get(id: string): Promise<GameDto> {
    return apiRequest<GameDto>(`/api/games/${encodeURIComponent(id)}`);
  },
  uploadPhoto(id: string, formData: FormData): Promise<{ url: string }> {
    return apiUpload<{ url: string }>(`/api/games/${encodeURIComponent(id)}/photo`, formData);
  },
  update(id: string, payload: UpdateGameRequest): Promise<GameDto> {
    return apiRequest<GameDto>(`/api/games/${encodeURIComponent(id)}`, {
      method: 'PUT',
      body: payload,
    });
  },
  cancel(id: string, payload: CancelGameRequest): Promise<void> {
    return apiRequest<void>(`/api/games/${encodeURIComponent(id)}/cancel`, {
      method: 'POST',
      body: payload,
    });
  },
  participants(id: string): Promise<GameParticipantsDto> {
    return apiRequest<GameParticipantsDto>(`/api/games/${encodeURIComponent(id)}/participants`);
  },
  async history(id: string): Promise<GameHistoryEntryDto[]> {
    const response = await apiRequest<GameHistoryEntryDto[] | PagedResult<GameHistoryEntryDto>>(
      `/api/games/${encodeURIComponent(id)}/history`,
    );
    return unwrapItems(response);
  },
  join(id: string, guests = 0): Promise<ParticipationDto> {
    return apiRequest<ParticipationDto>(`/api/games/${encodeURIComponent(id)}/join`, {
      method: 'POST',
      body: { guests },
    });
  },
  leave(id: string, payload: LeaveGameRequest = {}): Promise<void> {
    return apiRequest<void>(`/api/games/${encodeURIComponent(id)}/leave`, {
      method: 'POST',
      body: payload,
    });
  },
  removeParticipant(id: string, userId: string, payload: RemoveParticipantRequest = {}): Promise<void> {
    return apiRequest<void>(
      `/api/games/${encodeURIComponent(id)}/participants/${encodeURIComponent(userId)}/remove`,
      { method: 'POST', body: payload },
    );
  },
  promoteParticipant(id: string, userId: string): Promise<void> {
    return apiRequest<void>(
      `/api/games/${encodeURIComponent(id)}/participants/${encodeURIComponent(userId)}/promote`,
      { method: 'POST' },
    );
  },
  getAttendance(id: string): Promise<GameAttendanceDto> {
    return apiRequest<GameAttendanceDto>(`/api/games/${encodeURIComponent(id)}/attendance`);
  },
  submitAttendance(id: string, payload: SubmitAttendanceRequest): Promise<void> {
    return apiRequest<void>(`/api/games/${encodeURIComponent(id)}/attendance`, {
      method: 'POST',
      body: payload,
    });
  },
  submitRatings(id: string, payload: SubmitRatingsRequest): Promise<void> {
    return apiRequest<void>(`/api/games/${encodeURIComponent(id)}/ratings`, {
      method: 'POST',
      body: payload,
    });
  },
  async ratings(id: string): Promise<RatingDto[]> {
    const response = await apiRequest<RatingDto[] | PagedResult<RatingDto>>(
      `/api/games/${encodeURIComponent(id)}/ratings`,
    );
    return unwrapItems(response);
  },
  report(id: string, payload: CreateComplaintRequest): Promise<void> {
    return apiRequest<void>(`/api/games/${encodeURIComponent(id)}/reports`, {
      method: 'POST',
      body: payload,
    });
  },
};

export const templatesApi = {
  async list(): Promise<GameTemplateDto[]> {
    const response = await apiRequest<GameTemplateDto[] | PagedResult<GameTemplateDto>>(
      '/api/game-templates',
    );
    return unwrapItems(response);
  },
  create(payload: CreateTemplateRequest): Promise<GameTemplateDto> {
    return apiRequest<GameTemplateDto>('/api/game-templates', { method: 'POST', body: payload });
  },
  get(id: string): Promise<GameTemplateDto> {
    return apiRequest<GameTemplateDto>(`/api/game-templates/${encodeURIComponent(id)}`);
  },
  update(id: string, payload: Partial<CreateTemplateRequest>): Promise<GameTemplateDto> {
    return apiRequest<GameTemplateDto>(`/api/game-templates/${encodeURIComponent(id)}`, {
      method: 'PUT',
      body: payload,
    });
  },
  remove(id: string): Promise<void> {
    return apiRequest<void>(`/api/game-templates/${encodeURIComponent(id)}`, { method: 'DELETE' });
  },
  pause(id: string, paused: boolean): Promise<void> {
    const payload: PauseTemplateRequest = { paused };
    return apiRequest<void>(`/api/game-templates/${encodeURIComponent(id)}/pause`, {
      method: 'POST',
      body: payload,
    });
  },
  async games(id: string): Promise<GameDto[]> {
    const response = await apiRequest<GameDto[] | PagedResult<GameDto>>(
      `/api/game-templates/${encodeURIComponent(id)}/games`,
    );
    return unwrapItems(response);
  },
};

export const analyticsApi = {
  organizer(from: string, to: string): Promise<OrganizerAnalyticsDto> {
    return apiRequest<OrganizerAnalyticsDto>('/api/organizer/analytics', { query: { from, to } });
  },
};

export const legalApi = {
  get(code: string): Promise<LegalDocumentDto> {
    return apiRequest<LegalDocumentDto>(`/api/legal/documents/${encodeURIComponent(code)}`, { auth: false });
  },
};

export const subscriptionsApi = {
  async plans(): Promise<SubscriptionPlanDto[]> {
    const response = await apiRequest<SubscriptionPlanDto[] | PagedResult<SubscriptionPlanDto>>(
      '/api/subscriptions/plans',
    );
    return unwrapItems(response);
  },
  me(): Promise<MySubscriptionDto> {
    return apiRequest<MySubscriptionDto>('/api/subscriptions/me');
  },
  /** Создаёт подписку в статусе Pending: оплата ещё не проведена, права не выданы. */
  checkout(planCode: string, acceptOrganizerAgreement: boolean): Promise<SubscriptionDto> {
    return apiRequest<SubscriptionDto>('/api/subscriptions/checkout', {
      method: 'POST',
      body: { planCode, acceptOrganizerAgreement } satisfies CheckoutRequest,
    });
  },
  /** Симулятор внешнего платёжного сервиса: Pending -> PendingApproval. */
  simulatePayment(subscriptionId: string): Promise<SubscriptionDto> {
    return apiRequest<SubscriptionDto>(
      `/api/subscriptions/${encodeURIComponent(subscriptionId)}/simulate-payment`,
      { method: 'POST' },
    );
  },
  cancel(): Promise<void> {
    return apiRequest<void>('/api/subscriptions/cancel', { method: 'POST' });
  },
};

/** API присылает payload в `data`; приводим его к единому `dataJson` для навигации по уведомлению. */
function normalizeNotification(raw: AppNotificationDto): AppNotificationDto {
  if (raw.dataJson !== undefined && raw.dataJson !== null) return raw;
  return { ...raw, dataJson: raw.data };
}

export const notificationsApi = {
  async list(page: number, pageSize: number, unreadOnly: boolean): Promise<PagedResult<AppNotificationDto>> {
    const pageResult = await apiRequest<PagedResult<AppNotificationDto>>('/api/notifications', {
      query: { page, pageSize, unreadOnly: unreadOnly ? 'true' : undefined },
    });
    return { ...pageResult, items: pageResult.items.map(normalizeNotification) };
  },
  unreadCount(): Promise<UnreadCountDto> {
    return apiRequest<UnreadCountDto>('/api/notifications/unread-count');
  },
  markRead(id: string): Promise<void> {
    return apiRequest<void>(`/api/notifications/${encodeURIComponent(id)}/read`, { method: 'POST' });
  },
  readAll(): Promise<void> {
    return apiRequest<void>('/api/notifications/read-all', { method: 'POST' });
  },
  preferences(): Promise<NotificationPreferences> {
    return apiRequest<NotificationPreferences>('/api/notification-preferences');
  },
  updatePreferences(payload: NotificationPreferences): Promise<NotificationPreferences> {
    return apiRequest<NotificationPreferences>('/api/notification-preferences', {
      method: 'PUT',
      body: payload,
    });
  },
};

export const complaintsApi = {
  create(payload: CreateComplaintRequest): Promise<ComplaintDto> {
    return apiRequest<ComplaintDto>('/api/complaints', { method: 'POST', body: payload });
  },
  async myReports(): Promise<ComplaintDto[]> {
    const response = await apiRequest<ComplaintDto[] | PagedResult<ComplaintDto>>('/api/my-reports');
    return unwrapItems(response);
  },
};

export const blacklistApi = {
  async list(): Promise<BlacklistEntryDto[]> {
    const response = await apiRequest<BlacklistEntryDto[] | PagedResult<BlacklistEntryDto>>(
      '/api/blacklist',
    );
    return unwrapItems(response);
  },
  add(payload: CreateBlacklistEntryRequest): Promise<BlacklistEntryDto> {
    return apiRequest<BlacklistEntryDto>('/api/blacklist', { method: 'POST', body: payload });
  },
  remove(id: string): Promise<void> {
    return apiRequest<void>(`/api/blacklist/${encodeURIComponent(id)}`, { method: 'DELETE' });
  },
};

export type { IsoDateTime };
