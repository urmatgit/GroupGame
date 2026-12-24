/**
 * DTO-типы REST-контракта Group Game (docs/API.md).
 * Единственное место, где описаны серверные структуры. Все запросы идут через src/api/client.ts.
 */

// ---------- Общие ----------

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  errors?: Record<string, string[]>;
  traceId?: string;
}

export type Role = 'User' | 'Moderator' | 'Administrator';
export type AccountStatus = 'Active' | 'Suspended' | 'Blocked';

export interface UserSubscriptionSummary {
  planCode: string;
  planName: string;
  status: SubscriptionStatus;
  currentPeriodEnd: string;
}

export interface UserDto {
  id: string;
  email: string;
  firstName: string;
  lastName: string;
  photoUrl: string | null;
  cityId: string | null;
  cityName: string | null;
  accountStatus: AccountStatus;
  roles: Role[];
  preferredLanguage: string;
  emailConfirmed: boolean;
  phoneConfirmed?: boolean;
  reliability?: number;
  phoneNumber?: string | null;
  createdAt: string;
  attendanceRate: number;
  noShowCount: number;
  gamesPlayed: number;
  /** Активная/приостановленная подписка (для таблицы пользователей в админке). */
  subscription?: UserSubscriptionSummary | null;
}

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  expiresIn: number;
  user: UserDto;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface RegisterRequest {
  email: string;
  password: string;
  firstName: string;
  lastName: string;
  cityId?: string | null;
  preferredLanguage?: string | null;
  /** Confirmation that the user accepted the User Agreement. */
  acceptTerms: boolean;
}

export interface LegalDocumentDto {
  code: string;
  title: string;
  version: string;
  effectiveDate: string;
  content: string;
}

export interface UserSessionDto {
  id: string;
  deviceName: string | null;
  ipAddress: string | null;
  createdAt: string;
  lastSeenAt: string | null;
  expiresAt: string;
  isCurrent: boolean;
}

// ---------- Справочники ----------

export interface EntitlementDto {
  code: string;
  name: string;
  description?: string | null;
  limitValue?: number | null;
  period?: 'Day' | 'Week' | 'Month' | 'Year' | 'Lifetime' | null;
}

export interface SportLevelDto {
  id: string;
  sportId: string;
  code: string;
  name: string;
  sortOrder: number;
  isActive: boolean;
}

export interface SportDto {
  id: string;
  code: string;
  name: string;
  isActive: boolean;
  levels?: SportLevelDto[];
  levelsCount?: number;
}

export interface CityDto {
  id: string;
  name: string;
  countryCode: string;
  timeZoneId: string;
  isActive: boolean;
  venuesCount?: number;
}

export interface GeocodeResultDto {
  displayName: string;
  lat: number;
  lng: number;
}

export interface VenueDto {
  id: string;
  cityId: string;
  cityName?: string | null;
  name: string;
  address: string;
  latitude: number | null;
  longitude: number | null;
  description?: string | null;
  isActive: boolean;
  /** null — общая площадка платформы; иначе личный зал организатора. */
  ownerUserId?: string | null;
  /** Сумма аренды зала за игру. */
  rentalCost?: number;
}

export interface VenueConflictDto {
  gameId: string;
  gameName: string;
  startUtc: string;
  endUtc: string;
}

export interface VenueAvailabilityDto {
  venueId: string;
  startUtc: string;
  endUtc: string;
  isAvailable: boolean;
  conflicts: VenueConflictDto[];
}

export interface VenuePayload {
  cityId: string;
  name: string;
  address: string;
  latitude?: number | null;
  longitude?: number | null;
  description?: string | null;
  contactInfo?: string | null;
  rentalCost?: number;
}

export interface UpdateGamePayload {
  name?: string;
  levelId?: string | null;
  venueId?: string | null;
  cityId?: string | null;
  customAddress?: string | null;
  startDateTimeUtc?: string;
  durationMinutes?: number;
  timeZoneId?: string;
  maxPlayers?: number;
  minParticipants?: number;
  maxPlayersPerBooking?: number;
  priceAmount?: number;
  currency?: string;
  description?: string | null;
  rules?: string | null;
  format?: GameFormat;
  maxTeams?: number | null;
  maxTeamSize?: number | null;
  allowPlayerTeams?: boolean;
  visibility?: GameVisibility;
  cancellationDeadlineHours?: number | null;
}

// ---------- Игры и шаблоны ----------

export type GameStatus = 'Draft' | 'Open' | 'Full' | 'InProgress' | 'Completed' | 'Cancelled';
/** Формат события: игра, тренировка, отдых/пикник или встреча/обсуждение. */
export type GameFormat = 'Game' | 'Training' | 'Leisure' | 'Meetup' | 'Tournament';
export type GameVisibility = 'Public' | 'Unlisted' | 'Private';
export type ParticipationStatus = 'Main' | 'Waitlist' | 'Cancelled' | 'Removed';
export type Currency = 'RUB' | 'USD' | 'EUR';

export interface GameOrganizerDto {
  id: string;
  displayName: string;
  photoUrl: string | null;
  rating: number;
  ratingCount: number;
}

export interface GameTeamMemberDto {
  userId: string;
  displayName: string;
  photoUrl: string | null;
}

export interface GameTeamDto {
  id: string;
  name: string;
  captainUserId: string;
  captainName: string;
  memberCount: number;
  maxMembers: number;
  isFull: boolean;
  members: GameTeamMemberDto[];
}

export interface GamePhotoDto {
  id: string;
  url: string;
  isCover: boolean;
}

export interface GameDto {
  id: string;
  name: string;
  sportId: string;
  sportName: string;
  levelId: string | null;
  levelName: string | null;
  venueId: string | null;
  venueName: string | null;
  address: string | null;
  cityId: string | null;
  cityName: string | null;
  latitude: number | null;
  longitude: number | null;
  startDateTimeUtc: string;
  endDateTimeUtc: string;
  timeZoneId: string;
  startLocal: string;
  durationMinutes: number;
  maxPlayers: number;
  minParticipants?: number;
  maxPlayersPerBooking?: number;
  occupiedPlaces: number;
  waitlistCount: number;
  freePlaces: number;
  priceAmount: number;
  currency: Currency;
  description: string | null;
  rules: string | null;
  /** URL фото площадки/обложки, загруженного организатором. */
  coverImageUrl?: string | null;
  /** Фото площадки (обложка + галерея). */
  photos?: GamePhotoDto[];
  /** Формат события (по умолчанию Game). */
  format?: GameFormat;
  maxTeams?: number | null;
  maxTeamSize?: number | null;
  allowPlayerTeams?: boolean;
  teams?: GameTeamDto[];
  visibility: GameVisibility;
  status: GameStatus;
  organizer: GameOrganizerDto;
  cancellationDeadlineHours: number;
  createdAt: string;
  updatedAt: string;
  // Поля карточки игрока (приходят в публичном каталоге для авторизованного пользователя).
  isFree?: boolean;
  cancellationDeadline?: string | null;
  canJoin?: boolean;
  canLeave?: boolean;
  myParticipation?: MyParticipationDto | null;
}

// ---------- Кабинет игрока ----------

export interface MyParticipationDto {
  status: ParticipationStatus;
  joinedAt?: string | null;
  queuePosition?: number | null;
}

export interface PublicUserProfileDto {
  id: string;
  displayName: string;
  photoUrl: string | null;
  cityId: string | null;
  cityName: string | null;
  createdAt: string;
  sports: MySportDto[];
  rating: number | null;
  ratingCount: number;
  attendance: AttendanceSummaryDto;
}

export interface MySportDto {
  sportId: string;
  sportCode: string;
  sportName: string;
  levelId: string | null;
  levelName: string | null;
}

export interface MyProfileDto extends UserDto {
  phoneNumber?: string | null;
  sports?: MySportDto[];
  attendance?: AttendanceSummaryDto;
  rating?: number | null;
  ratingCount?: number;
  lastLoginAt?: string | null;
}
export interface ParticipationResultDto {
  gameId: string;
  userId: string;
  status: ParticipationStatus;
  joinedAt: string;
  occupiedPlaces: number;
  waitlistCount: number;
  freePlaces: number;
  gameStatus: GameStatus;
  promotedFromWaitlist: boolean;
}

export interface MyGameDto {
  id: string;
  name: string;
  sportName: string;
  cityName: string | null;
  venueName: string | null;
  startDateTimeUtc: string;
  endDateTimeUtc: string;
  status: GameStatus;
  role: 'organizer' | 'player';
  myParticipantStatus: ParticipationStatus | null;
  maxPlayers: number;
  occupiedPlaces: number;
  waitlistCount: number;
  freePlaces: number;
  priceAmount: number;
  currency: Currency;
}

export interface AttendanceSummaryDto {
  played: number;
  attended: number;
  noShow: number;
  excused: number;
  attendanceRate: number;
}

export interface GameRatingDto {
  id: string;
  gameId: string;
  fromUserId: string;
  fromDisplayName: string;
  toUserId: string;
  toDisplayName: string;
  score: number;
  comment: string | null;
  createdAt: string;
}

export interface NotificationChannelPrefsDto {
  push: boolean;
  email: boolean;
  inApp: boolean;
}

export interface NotificationPreferencesDto {
  pushEnabled: boolean;
  emailEnabled: boolean;
  perType: Record<string, NotificationChannelPrefsDto>;
}

export interface EntitlementStateDto {
  code: string;
  name: string;
  usedCount: number;
  limitValue?: number | null;
  periodDays?: number | null;
  remaining?: number | null;
}

export interface MySubscriptionDto {
  subscription: PlayerSubscriptionDto | null;
  entitlements: EntitlementStateDto[];
}

export interface CreateGamePayload {
  sportId: string;
  name: string;
  levelId: string | null;
  venueId: string | null;
  cityId?: string | null;
  customAddress?: string | null;
  startDateTimeUtc: string;
  durationMinutes: number;
  timeZoneId: string;
  maxPlayers: number;
  minParticipants?: number;
  maxPlayersPerBooking?: number;
  priceAmount: number;
  currency: string;
  description?: string | null;
  rules?: string | null;
  format?: GameFormat;
  maxTeams?: number | null;
  maxTeamSize?: number | null;
  allowPlayerTeams?: boolean;
  visibility: GameVisibility;
  cancellationDeadlineHours?: number | null;
}

export interface AttendanceMarkPayload {
  userId: string;
  status: 'Attended' | 'NoShow' | 'Excused';
  paid?: boolean;
}

export interface AttendanceItemDto {
  userId: string;
  displayName: string;
  status: 'Attended' | 'NoShow' | 'Excused';
  comment?: string | null;
  markedAt: string;
  paid?: boolean;
}

export interface GameAttendanceDto {
  gameId: string;
  marks: AttendanceItemDto[];
}

export interface OrganizerAnalyticsTotalsDto {
  gamesCompleted: number;
  attendedPlayers: number;
  paidPlayers: number;
  unpaidPlayers: number;
  noShow: number;
  excused: number;
  revenue: number;
  rentalExpenses: number;
  netProfit: number;
  averageRevenuePerGame: number;
}

export interface OrganizerAnalyticsPointDto {
  date: string;
  games: number;
  attendedPlayers: number;
  paidPlayers: number;
  unpaidPlayers: number;
  noShow: number;
  revenue: number;
  rentalExpenses: number;
  netProfit: number;
}

export interface OrganizerAnalyticsGameDto {
  gameId: string;
  name: string;
  startDateTimeUtc: string;
  venueName?: string | null;
  rentalCost: number;
  priceAmount: number;
  attendedPlayers: number;
  paidPlayers: number;
  unpaidPlayers: number;
  noShow: number;
  excused: number;
  revenue: number;
  rentalExpenses: number;
  netProfit: number;
}

export interface OrganizerAnalyticsDto {
  from: string;
  to: string;
  currency: string;
  totals: OrganizerAnalyticsTotalsDto;
  series: OrganizerAnalyticsPointDto[];
  games: OrganizerAnalyticsGameDto[];
}

export interface SubmitRatingsPayload {
  ratings: Array<{ toUserId: string; score: number; comment?: string | null }>;
}

export interface GameParticipantDto {
  userId: string;
  displayName: string;
  email?: string | null;
  photoUrl: string | null;
  status: ParticipationStatus;
  queuePosition: number | null;
  guestCount?: number;
  joinedAt: string;
  attendance?: 'Attended' | 'NoShow' | 'Excused' | 'Unknown';
  rating?: number | null;
  isOrganizer?: boolean;
  ratingCount?: number;
  /** Уровень пользователя в спорте/категории игры (если выбран в профиле). */
  levelName?: string | null;
  /** Надёжность: доля посещённых игр среди отмеченных (0..100), null — нет истории. */
  reliability?: number | null;
}

export interface GameParticipantsDto {
  main: GameParticipantDto[];
  waitlist: GameParticipantDto[];
}

export interface GameHistoryEntryDto {
  id: string;
  action: string;
  field?: string | null;
  oldValue?: string | null;
  newValue?: string | null;
  changedByName?: string | null;
  createdAt: string;
}

export type TemplateStatus = 'Active' | 'Paused' | 'Archived';
export type RecurrenceType = 'Daily' | 'Weekly' | 'SelectedDays';

export interface GameTemplateDto {
  id: string;
  name: string;
  sportId: string;
  sportName?: string | null;
  venueId: string | null;
  venueName?: string | null;
  levelId: string | null;
  levelName?: string | null;
  durationMinutes: number;
  startTimeLocal: string;
  recurrence: RecurrenceType;
  daysOfWeek: number[];
  startDate: string;
  endDate: string | null;
  occurrences: number | null;
  maxPlayers: number;
  priceAmount: number;
  currency: Currency;
  timeZoneId: string;
  status: TemplateStatus;
  generatedCount: number;
  nextOccurrenceUtc: string | null;
  organizerId?: string | null;
  organizerName?: string | null;
}

// ---------- Жалобы и блокировки ----------

export type ComplaintTargetType = 'User' | 'Game';
export type ComplaintCategory =
  | 'NoShow'
  | 'Insult'
  | 'AggressiveBehavior'
  | 'Fraud'
  | 'InappropriateContent'
  | 'Other';
export type ComplaintStatus = 'New' | 'InReview' | 'Resolved' | 'Rejected';
export type ComplaintResolution =
  | 'Warning'
  | 'Restriction'
  | 'TemporaryBlock'
  | 'PermanentBlock'
  | 'GameCancelled'
  | 'None';

export interface ComplaintDto {
  id: string;
  targetType: ComplaintTargetType;
  targetUserId: string | null;
  targetUserName: string | null;
  targetGameId: string | null;
  targetGameName: string | null;
  category: ComplaintCategory;
  status: ComplaintStatus;
  description: string;
  reporterUserId: string;
  reporterUserName: string | null;
  resolution: ComplaintResolution | null;
  resolutionNote: string | null;
  moderatorId?: string | null;
  moderatorName?: string | null;
  createdAt: string;
  updatedAt: string;
  resolvedAt: string | null;
}

export interface BlacklistEntryDto {
  id: string;
  blockedUserId: string;
  blockedUserName: string;
  blockedUserEmail: string;
  reason: string | null;
  organizerId?: string | null;
  organizerName?: string | null;
  createdAt: string;
  endsAt: string | null;
  isActive: boolean;
}

// ---------- Подписки ----------

export type BillingPeriod = 'Month' | 'Year';
export type SubscriptionStatus =
  | 'Pending'
  | 'PendingApproval'
  | 'Active'
  | 'Suspended'
  | 'Cancelled'
  | 'Expired';
/** Платёжный провайдер. Simulated — встроенный симулятор оплаты (демо-режим). */
export type PaymentProvider = 'Manual' | 'GooglePlay' | 'Apple' | 'Web' | 'Simulated';

export interface SubscriptionPlanDto {
  id: string;
  code: string;
  name: string;
  description: string | null;
  priceAmount: number;
  currency: Currency;
  billingPeriod: BillingPeriod;
  isActive: boolean;
  entitlements: EntitlementDto[];
}

/**
 * Подписка пользователя в админ-разделе (GET /api/admin/subscriptions).
 * paidAt/confirmedAt — отметки симулированной оплаты и подтверждения администратором.
 */
export interface AdminSubscriptionDto {
  id: string;
  userId: string;
  userDisplayName: string;
  userEmail: string;
  planId: string;
  planName: string;
  status: SubscriptionStatus;
  startedAt: string;
  currentPeriodStart: string;
  currentPeriodEnd: string;
  cancelledAt: string | null;
  autoRenew: boolean;
  provider: PaymentProvider;
  externalId: string | null;
  createdAt: string;
  paidAt: string | null;
  confirmedAt: string | null;
  confirmedByUserId: string | null;
}

/** Подписка с точки зрения игрока: ответ checkout, simulate-payment, me и cancel. */
export interface PlayerSubscriptionDto {
  id: string;
  planCode: string;
  planName: string;
  status: SubscriptionStatus;
  startedAt: string;
  currentPeriodStart: string;
  currentPeriodEnd: string;
  autoRenew: boolean;
  cancelledAt: string | null;
  provider: PaymentProvider;
  entitlements: EntitlementStateDto[];
}

/** @deprecated Используйте AdminSubscriptionDto — поля приведены к контракту backend. */
export type SubscriptionDto = AdminSubscriptionDto;

export interface ActivateSubscriptionRequest {
  userId: string;
  planCode: string;
  durationMonths?: number | null;
  reason?: string | null;
}

export interface PauseSubscriptionRequest {
  reason?: string | null;
}

export interface RejectSubscriptionPaymentRequest {
  reason?: string | null;
}

// ---------- Уведомления ----------

export type NotificationType =
  | 'JoinConfirmed'
  | 'WaitlistJoined'
  | 'PromotedFromWaitlist'
  | 'GameCancelled'
  | 'GameChanged'
  | 'Reminder24h'
  | 'Reminder12h'
  | 'Reminder3h'
  | 'RatingsOpen'
  | 'NewRating'
  | 'SubscriptionChanged'
  | 'ModerationAction'
  | 'ComplaintResolved'
  | 'GameFull'
  | 'RemovedFromGame'
  | 'AttendanceMarked'
  | 'ParticipantJoined'
  | 'ParticipantLeft'
  | 'Broadcast';

export interface NotificationDto {
  id: string;
  type: NotificationType;
  title: string;
  message: string;
  createdAt: string;
  isRead: boolean;
  readAt?: string | null;
  /** Полезная нагрузка для перехода к связанной сущности, обычно `{ gameId }`. */
  data?: Record<string, unknown> | null;
  dataJson?: string | null;
  userId?: string | null;
  userName?: string | null;
}

export interface BroadcastRequest {
  userIds?: string[] | null;
  role?: Role | null;
  type: NotificationType;
  title: string;
  message: string;
}

// ---------- Настройки, аудит, статистика ----------

export interface SystemSettingDto {
  key: string;
  value: string;
  description: string | null;
  updatedAt: string | null;
}

export interface AuditLogDto {
  id: string;
  actorUserId: string | null;
  actorEmail: string | null;
  action: string;
  entityType: string;
  entityId: string | null;
  details: string | null;
  ipAddress: string | null;
  createdAt: string;
}

export interface DashboardTrendPointDto {
  date: string;
  users: number;
  games: number;
  complaints: number;
}

export interface DashboardDto {
  users: {
    total: number;
    active: number;
    blocked: number;
    newLast30Days: number;
  };
  games: {
    total: number;
    open: number;
    completed: number;
    cancelled: number;
    createdLast30Days: number;
  };
  complaints: {
    total: number;
    new: number;
    inReview: number;
    resolved: number;
  };
  subscriptions: {
    active: number;
    total: number;
    mrr: number;
  };
  trends: DashboardTrendPointDto[];
}

export interface StatsSeriesPointDto {
  period: string;
  users: number;
  games: number;
  complaints: number;
  revenue: number;
}

export interface StatsDto {
  from: string;
  to: string;
  groupBy: 'day' | 'week';
  totals: {
    newUsers: number;
    gamesCreated: number;
    gamesCompleted: number;
    complaints: number;
    revenue: number;
  };
  series: StatsSeriesPointDto[];
}

// ---------- Админ-карточка пользователя ----------

export interface AdminUserDetailsDto {
  user: UserDto;
  sessions: UserSessionDto[];
  subscription: SubscriptionDto | null;
  games: GameDto[];
  complaints: ComplaintDto[];
  blacklist: BlacklistEntryDto[];
  stats: {
    gamesPlayed: number;
    gamesOrganized: number;
    attendanceRate: number;
    noShowCount: number;
  };
}

// ---------- Полу-инвентарные payload'ы ----------

export interface CancelGameRequest {
  reason: string;
}

export interface UpdateUserStatusRequest {
  status: AccountStatus;
  reason: string;
}

export interface UpdateUserRolesRequest {
  roles: Role[];
}

export interface ResolveComplaintRequest {
  status: Exclude<ComplaintStatus, 'New'>;
  resolution: ComplaintResolution;
  resolutionNote: string;
}

export interface CreatePlanRequest {
  code: string;
  name: string;
  description: string | null;
  priceAmount: number;
  currency: Currency;
  billingPeriod: BillingPeriod;
  isActive: boolean;
}

export interface UpdatePlanEntitlementsRequest {
  entitlements: Array<{ code: string; limitValue: number | null }>;
}

export interface UpsertSportRequest {
  code: string;
  name: string;
  isActive: boolean;
}

export interface UpsertSportLevelRequest {
  code: string;
  name: string;
  sortOrder: number;
  isActive: boolean;
}

export interface UpsertCityRequest {
  name: string;
  countryCode: string;
  timeZoneId: string;
  isActive: boolean;
}

export interface UpsertVenueRequest {
  cityId: string;
  name: string;
  address: string;
  latitude: number | null;
  longitude: number | null;
  description: string | null;
  isActive: boolean;
}

export interface UpdateSettingsRequest {
  /** Backend contract: массив пар key/value (PUT /api/admin/settings). */
  settings: Array<{ key: string; value: string }>;
}

export interface AdminSystemInfoDto {
  environment: string;
  connectionString: string;
  serverIps: string[];
  clientIp?: string | null;
}
