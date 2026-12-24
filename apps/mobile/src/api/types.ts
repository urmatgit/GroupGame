/**
 * Типы REST-контракта Group Game (docs/API.md).
 * Enum'ы приходят строками, JSON — camelCase, время — ISO 8601 UTC.
 *
 * Поля, которые сервер может не отдавать в MVP, помечены как optional —
 * UI нормализует их через helpers в src/lib.
 */

export type IsoDateTime = string;

export type PagedResult<T> = {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

/** RFC 7807 ProblemDetails */
export type ProblemDetails = {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  errors?: Record<string, string[]>;
  traceId?: string;
};

export type AccountStatus = 'Active' | 'Suspended' | 'Blocked' | 'Deleted';
export type UserRole = 'User' | 'Moderator' | 'Administrator';

export type GameStatus = 'Draft' | 'Open' | 'Full' | 'InProgress' | 'Completed' | 'Cancelled';
export type GameVisibility = 'Public' | 'Unlisted' | 'Private';
export type ParticipationStatus = 'Main' | 'Waitlist' | 'Cancelled' | 'Removed';
export type AttendanceStatus = 'Attended' | 'NoShow' | 'Excused';
export type GameSort = 'startAt' | 'distance' | 'createdAt' | 'popularity';
export type TemplateRecurrence = 'Daily' | 'Weekly' | 'SelectedDays';
export type TemplateStatus = 'Active' | 'Paused' | 'Archived';
export type BillingPeriod = 'Month' | 'Year';
export type SubscriptionStatus =
  | 'Pending'
  | 'PendingApproval'
  | 'Active'
  | 'Suspended'
  | 'Cancelled'
  | 'Expired';
export type ComplaintTargetType = 'User' | 'Game';
export type ComplaintCategory =
  | 'NoShow'
  | 'Insult'
  | 'AggressiveBehavior'
  | 'Fraud'
  | 'InappropriateContent'
  | 'Other';
export type ComplaintStatus = 'New' | 'InReview' | 'Resolved' | 'Rejected';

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
  | 'ParticipantLeft';

export type EntitlementCode =
  | 'CREATE_GAME'
  | 'CREATE_RECURRING_GAME'
  | 'ADVANCED_SEARCH'
  | 'ADVANCED_STATISTICS';

// --- Пользователи и авторизация -------------------------------------------------

export type UserSportDto = {
  sportId: string;
  sportName?: string;
  levelId?: string | null;
  levelName?: string | null;
};

export type UserDto = {
  id: string;
  email: string;
  firstName: string;
  lastName: string;
  photoUrl?: string | null;
  phoneNumber?: string | null;
  cityId?: string | null;
  cityName?: string | null;
  accountStatus?: AccountStatus;
  roles?: UserRole[] | string[];
  preferredLanguage?: string;
  emailConfirmed?: boolean;
  phoneConfirmed?: boolean;
  reliability?: number;
  createdAt?: IsoDateTime;
  attendanceRate?: number | null;
  noShowCount?: number;
  gamesPlayed?: number;
  rating?: number | null;
  ratingCount?: number;
  sports?: UserSportDto[];
};

export type AuthResponse = {
  accessToken: string;
  refreshToken: string;
  expiresIn?: number;
  user: UserDto;
};

export type RegisterRequest = {
  email: string;
  password: string;
  firstName: string;
  lastName: string;
  cityId?: string | null;
  preferredLanguage?: string;
  acceptTerms: boolean;
};

export type LegalDocumentDto = {
  code: string;
  title: string;
  version: string;
  effectiveDate: string;
  content: string;
};

export type LoginRequest = {
  email: string;
  password: string;
  deviceId?: string;
  deviceName?: string;
};

export type RefreshRequest = { refreshToken: string };
export type ForgotPasswordRequest = { email: string };
export type ResetPasswordRequest = { email: string; token: string; newPassword: string };
export type UpdateProfileRequest = {
  firstName?: string;
  lastName?: string;
  photoUrl?: string | null;
  phoneNumber?: string | null;
  cityId?: string | null;
  preferredLanguage?: string;
};
export type UpdateUserSportsRequest = {
  sports: Array<{ sportId: string; levelId: string | null }>;
};
export type SessionDto = {
  id: string;
  deviceName?: string | null;
  ipAddress?: string | null;
  createdAt?: IsoDateTime;
  lastUsedAt?: IsoDateTime;
  isCurrent?: boolean;
};
export type AttendanceSummaryDto = {
  played: number;
  attended: number;
  noShow: number;
  excused: number;
  attendanceRate: number;
};

// --- Справочники -----------------------------------------------------------------

export type SportDto = {
  id: string;
  name: string;
  slug?: string | null;
  iconUrl?: string | null;
  isActive?: boolean;
};

export type SportLevelDto = {
  id: string;
  sportId: string;
  name: string;
  sortOrder?: number;
};

export type CityDto = {
  id: string;
  name: string;
  region?: string | null;
  country?: string | null;
};

export type VenueDto = {
  id: string;
  name: string;
  address: string;
  cityId: string;
  cityName?: string | null;
  latitude?: number | null;
  longitude?: number | null;
  description?: string | null;
  contactInfo?: string | null;
  isActive?: boolean;
};

// --- Игры ------------------------------------------------------------------------

export type OrganizerDto = {
  id: string;
  displayName: string;
  photoUrl?: string | null;
  rating?: number | null;
  ratingCount?: number;
};

export type MyParticipationDto = {
  status: ParticipationStatus;
  guestCount?: number;
  queuePosition?: number | null;
};

export type GameFormat = 'Game' | 'Training' | 'Leisure' | 'Meetup' | 'Tournament';

export type GamePhotoDto = { id: string; url: string; isCover: boolean };

export type GameTeamMemberDto = {
  userId: string;
  displayName: string;
  photoUrl?: string | null;
};

export type GameTeamDto = {
  id: string;
  name: string;
  captainUserId: string;
  captainName: string;
  memberCount: number;
  maxMembers: number;
  isFull: boolean;
  members: GameTeamMemberDto[];
};

export type GameDto = {
  id: string;
  name: string;
  sportId?: string;
  sportName?: string;
  levelId?: string | null;
  levelName?: string | null;
  venueId?: string | null;
  venueName?: string | null;
  address?: string | null;
  cityId?: string | null;
  cityName?: string | null;
  latitude?: number | null;
  longitude?: number | null;
  startDateTimeUtc: string;
  endDateTimeUtc?: string | null;
  timeZoneId?: string;
  startLocal?: string | null;
  durationMinutes?: number;
  maxPlayers: number;
  minParticipants?: number;
  maxPlayersPerBooking?: number;
  occupiedPlaces?: number;
  waitlistCount?: number;
  freePlaces?: number;
  priceAmount?: number;
  currency?: string;
  description?: string | null;
  rules?: string | null;
  format?: GameFormat;
  maxTeams?: number | null;
  maxTeamSize?: number | null;
  allowPlayerTeams?: boolean;
  teams?: GameTeamDto[];
  coverImageUrl?: string | null;
  photos?: GamePhotoDto[];
  visibility?: GameVisibility;
  status: GameStatus;
  organizer?: OrganizerDto;
  organizerId?: string;
  cancellationDeadlineHours?: number;
  myParticipation?: MyParticipationDto | null;
  createdAt?: IsoDateTime;
  updatedAt?: IsoDateTime;
};

export type CreateGameRequest = {
  sportId: string;
  format?: GameFormat;
  maxTeams?: number | null;
  maxTeamSize?: number | null;
  allowPlayerTeams?: boolean;
  name: string;
  levelId?: string | null;
  venueId?: string | null;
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
  visibility: GameVisibility;
  cancellationDeadlineHours: number;
};

export type UpdateGameRequest = Partial<CreateGameRequest>;

export type GameParticipantsDto = {
  main: GameParticipantDto[];
  waitlist: GameParticipantDto[];
};

export type GameParticipantDto = {
  userId: string;
  displayName: string;
  photoUrl?: string | null;
  status: ParticipationStatus;
  guestCount?: number;
  queuePosition?: number | null;
  joinedAt?: IsoDateTime;
  rating?: number | null;
  isOrganizer?: boolean;
  levelName?: string | null;
  reliability?: number | null;
};

export type ParticipationDto = {
  gameId?: string;
  userId?: string;
  status: ParticipationStatus;
  queuePosition?: number | null;
  joinedAt?: IsoDateTime;
};

export type LeaveGameRequest = { reason?: string | null; force?: boolean };
export type RemoveParticipantRequest = { reason?: string | null };
export type CancelGameRequest = { reason: string };
export type AttendanceMarkRequest = { userId: string; status: AttendanceStatus; paid?: boolean };

export type GameAttendanceMarkDto = {
  userId: string;
  displayName: string;
  status: AttendanceStatus;
  comment?: string | null;
  markedAt: IsoDateTime;
  paid?: boolean;
};

export type OrganizerAnalyticsTotalsDto = {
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
};

export type OrganizerAnalyticsPointDto = {
  date: string;
  games: number;
  attendedPlayers: number;
  paidPlayers: number;
  unpaidPlayers: number;
  noShow: number;
  revenue: number;
  rentalExpenses: number;
  netProfit: number;
};

export type OrganizerAnalyticsGameDto = {
  gameId: string;
  name: string;
  startDateTimeUtc: IsoDateTime;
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
};

export type OrganizerAnalyticsDto = {
  from: string;
  to: string;
  currency: string;
  totals: OrganizerAnalyticsTotalsDto;
  series: OrganizerAnalyticsPointDto[];
  games: OrganizerAnalyticsGameDto[];
};

export type GameAttendanceDto = {
  gameId: string;
  marks: GameAttendanceMarkDto[];
};
export type SubmitAttendanceRequest = { marks: AttendanceMarkRequest[] };

export type GameHistoryEntryDto = {
  id?: string;
  changedAt: IsoDateTime;
  changedByUserName?: string | null;
  changeType?: string | null;
  description?: string | null;
};

export type RatingDto = {
  id?: string;
  gameId?: string | null;
  gameName?: string | null;
  fromUserId?: string;
  fromUserName?: string | null;
  toUserId?: string;
  toUserName?: string | null;
  score: number;
  comment?: string | null;
  createdAt?: IsoDateTime;
  isRevealed?: boolean;
};

export type SubmitRatingsRequest = {
  ratings: Array<{ toUserId: string; score: number; comment?: string | null }>;
};

// --- Шаблоны повторяющихся игр ----------------------------------------------------

export type GameTemplateDto = {
  id: string;
  name: string;
  sportId?: string;
  sportName?: string;
  venueId?: string | null;
  venueName?: string | null;
  levelId?: string | null;
  levelName?: string | null;
  durationMinutes: number;
  startTimeLocal: string;
  recurrence: TemplateRecurrence;
  daysOfWeek?: number[];
  startDate: string;
  endDate?: string | null;
  occurrences?: number | null;
  maxPlayers: number;
  priceAmount: number;
  currency: string;
  timeZoneId: string;
  status: TemplateStatus;
  generatedCount?: number;
  nextOccurrenceUtc?: IsoDateTime | null;
  cancellationDeadlineHours?: number;
  description?: string | null;
  rules?: string | null;
};

export type CreateTemplateRequest = {
  name: string;
  sportId: string;
  venueId?: string | null;
  levelId?: string | null;
  durationMinutes: number;
  startTimeLocal: string;
  recurrence: TemplateRecurrence;
  daysOfWeek?: number[];
  startDate: string;
  endDate?: string | null;
  occurrences?: number | null;
  maxPlayers: number;
  priceAmount: number;
  currency: string;
  timeZoneId: string;
  cancellationDeadlineHours?: number;
  visibility?: GameVisibility;
  description?: string | null;
  rules?: string | null;
};

export type PauseTemplateRequest = { paused: boolean };

// --- Жалобы и чёрный список -------------------------------------------------------

export type CreateComplaintRequest = {
  targetType: ComplaintTargetType;
  targetUserId?: string;
  targetGameId?: string;
  category: ComplaintCategory;
  description: string;
};

export type ComplaintDto = {
  id: string;
  targetType?: ComplaintTargetType;
  category?: ComplaintCategory;
  description?: string;
  status?: ComplaintStatus;
  createdAt?: IsoDateTime;
  resolvedAt?: IsoDateTime | null;
  resolutionNote?: string | null;
};

export type BlacklistEntryDto = {
  id: string;
  blockedUserId: string;
  blockedUserName?: string | null;
  blockedUserPhotoUrl?: string | null;
  reason?: string | null;
  createdAt?: IsoDateTime;
};

export type CreateBlacklistEntryRequest = { blockedUserId: string; reason?: string | null };

// --- Подписки и права -------------------------------------------------------------

export type EntitlementDto = {
  code: string;
  name?: string;
  limitValue?: number | null;
  period?: string | null;
};

export type SubscriptionPlanDto = {
  id: string;
  code: string;
  name: string;
  description?: string | null;
  priceAmount: number;
  currency: string;
  billingPeriod: BillingPeriod;
  isActive: boolean;
  entitlements: EntitlementDto[];
};

export type EntitlementUsageDto = EntitlementDto & {
  used?: number;
  remaining?: number | null;
};

export type MySubscriptionDto = {
  id?: string | null;
  planCode?: string | null;
  planName?: string | null;
  status?: SubscriptionStatus | string | null;
  provider?: string | null;
  currentPeriodEndUtc?: IsoDateTime | null;
  autoRenew?: boolean | null;
  entitlements?: EntitlementUsageDto[];
  usage?: EntitlementUsageDto[];
  priceAmount?: number | null;
  currency?: string | null;
};

/** Ответ checkout / simulate-payment. */
export type SubscriptionDto = {
  id: string;
  planCode?: string | null;
  planName?: string | null;
  status: SubscriptionStatus;
  provider?: string | null;
  priceAmount?: number | null;
  currency?: string | null;
  currentPeriodEndUtc?: IsoDateTime | null;
  autoRenew?: boolean | null;
  createdAtUtc?: IsoDateTime | null;
  entitlements?: EntitlementUsageDto[];
};

export type CheckoutRequest = { planCode: string; acceptOrganizerAgreement: boolean };

// --- Уведомления ------------------------------------------------------------------

export type AppNotificationDto = {
  id: string;
  type: NotificationType | string;
  title: string;
  message: string;
  isRead: boolean;
  createdAt: IsoDateTime;
  dataJson?: unknown;
  /** API отдаёт payload в поле `data`; клиент нормализует его в dataJson. */
  data?: unknown;
};

export type NotificationPreferences = {
  pushEnabled: boolean;
  emailEnabled: boolean;
  perType: Record<string, boolean>;
};

export type UnreadCountDto = { count: number };

// --- Прочее ------------------------------------------------------------------------

export type { PagedResult as Paged };
