/**
 * Встроенный mock API (VITE_API_MOCK=true).
 *
 * Назначение: панель полностью работает без backend — удобно для демонстрации и разработки.
 * Контракт повторяет docs/API.md; для эндпоинтов, которые в документации описаны без точной формы
 * (dashboard, stats, settings, users/{id}, blacklist), ответы нормализуются на уровне endpoints.ts.
 *
 * Переключение на реальный backend: VITE_API_MOCK=false (в dev запросы проксируются на 127.0.0.1:5080).
 */
import { ApiError } from './errors';
import type { QueryRecord } from '@/lib/query';
import { firstQueryValue } from '@/lib/query';
import type {
  AccountStatus,
  AdminUserDetailsDto,
  AuditLogDto,
  AuthResponse,
  BlacklistEntryDto,
  CityDto,
  ComplaintCategory,
  ComplaintDto,
  ComplaintResolution,
  ComplaintStatus,
  DashboardDto,
  EntitlementDto,
  GameDto,
  GameParticipantsDto,
  GameStatus,
  GameTemplateDto,
  NotificationDto,
  NotificationType,
  PagedResult,
  Role,
  StatsDto,
  AdminSubscriptionDto,
  PlayerSubscriptionDto,
  SubscriptionPlanDto,
  SportDto,
  SportLevelDto,
  SystemSettingDto,
  UserDto,
  UserSessionDto,
  VenueDto,
} from './types';

type Method = 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';

interface MockRequest {
  method: Method;
  path: string;
  query: QueryRecord;
  body: unknown;
}

// ---------- Утилиты ----------

const clone = <T>(value: T): T => JSON.parse(JSON.stringify(value)) as T;

let sequence = 5000;
const newId = (): string => {
  sequence += 1;
  return `00000000-0000-4000-8000-${String(sequence).padStart(12, '0')}`;
};
const uid = (n: number): string => `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`;

const now = new Date();
const iso = (date: Date): string => date.toISOString();
const daysAgo = (days: number, hour = 12, minute = 0): string => {
  const date = new Date(now);
  date.setUTCDate(date.getUTCDate() - days);
  date.setUTCHours(hour, minute, 0, 0);
  return iso(date);
};
const daysFromNow = (days: number, hour = 18, minute = 0): string => daysAgo(-days, hour, minute);
const dateOnly = (value: string): string => value.slice(0, 10);

const unauthorized = (message = 'Требуется авторизация'): ApiError =>
  new ApiError({ status: 401, code: 'UNAUTHORIZED', message });
const forbidden = (message = 'Недостаточно прав'): ApiError =>
  new ApiError({ status: 403, code: 'FORBIDDEN', message });
const notFound = (message = 'Запись не найдена'): ApiError =>
  new ApiError({ status: 404, code: 'NOT_FOUND', message });
const validation = (field: string, message: string): ApiError =>
  new ApiError({ status: 400, code: 'VALIDATION_ERROR', message, errors: { [field]: [message] } });
const conflict = (field: string, message: string): ApiError =>
  new ApiError({ status: 409, code: 'CONFLICT', message, errors: { [field]: [message] } });

function bodyOf(request: MockRequest): Record<string, unknown> {
  return request.body && typeof request.body === 'object' ? (request.body as Record<string, unknown>) : {};
}

function text(body: Record<string, unknown>, key: string): string {
  const value = body[key];
  return typeof value === 'string' ? value.trim() : '';
}

function numberValue(body: Record<string, unknown>, key: string, fallback: number | null = null): number | null {
  const value = body[key];
  if (typeof value === 'number' && Number.isFinite(value)) return value;
  if (typeof value === 'string' && value.trim() !== '' && Number.isFinite(Number(value))) return Number(value);
  return fallback;
}

function boolValue(body: Record<string, unknown>, key: string, fallback = false): boolean {
  const value = body[key];
  return typeof value === 'boolean' ? value : fallback;
}

function paginate<T>(items: T[], query: QueryRecord): PagedResult<T> {
  const rawPage = Number(firstQueryValue(query, 'page') ?? '1');
  const rawSize = Number(firstQueryValue(query, 'pageSize') ?? '20');
  const pageSize = Math.min(Math.max(Number.isFinite(rawSize) ? rawSize : 20, 1), 100);
  const totalCount = items.length;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const page = Math.min(Math.max(Number.isFinite(rawPage) ? rawPage : 1, 1), totalPages);
  const start = (page - 1) * pageSize;
  return { items: items.slice(start, start + pageSize), page, pageSize, totalCount, totalPages };
}

function includesText(haystack: Array<string | null | undefined>, needle: string): boolean {
  const normalized = needle.trim().toLowerCase();
  if (!normalized) return true;
  return haystack.some((value) => (value ?? '').toLowerCase().includes(normalized));
}

function sortByCreatedDesc<T extends { createdAt: string }>(items: T[]): T[] {
  return [...items].sort((a, b) => b.createdAt.localeCompare(a.createdAt));
}

// ---------- Seed-данные ----------

const DISPLAY_PASSWORDS: Record<string, string> = {
  'admin@groupgame.local': 'Admin123!',
  'moderator@groupgame.local': 'Moderator123!',
  'player1@groupgame.local': 'Player123!',
  'player2@groupgame.local': 'Player123!',
  'player3@groupgame.local': 'Player123!',
  'player4@groupgame.local': 'Player123!',
  'player5@groupgame.local': 'Player123!',
  'player6@groupgame.local': 'Player123!',
};

function makeUser(
  n: number,
  email: string,
  firstName: string,
  lastName: string,
  roles: Role[],
  accountStatus: AccountStatus,
  cityName: string,
  overrides: Partial<UserDto> = {},
): UserDto {
  return {
    id: uid(n),
    email,
    firstName,
    lastName,
    photoUrl: null,
    cityId: cityName === 'Москва' ? uid(101) : uid(102),
    cityName,
    accountStatus,
    roles,
    preferredLanguage: 'ru',
    emailConfirmed: true,
    createdAt: daysAgo(120 - n * 7, 9),
    attendanceRate: 0.86 + n * 0.01,
    noShowCount: n % 3,
    gamesPlayed: 10 + n * 2,
    ...overrides,
  };
}

const inDays = (days: number) => new Date(Date.now() + days * 24 * 60 * 60 * 1000).toISOString();

const users: UserDto[] = [
  makeUser(1, 'admin@groupgame.local', 'Алексей', 'Админов', ['User', 'Administrator'], 'Active', 'Москва', {
    subscription: { planCode: 'premium', planName: 'Premium', status: 'Active', currentPeriodEnd: inDays(20) },
  }),
  makeUser(2, 'moderator@groupgame.local', 'Мария', 'Модераторова', ['User', 'Moderator'], 'Active', 'Санкт-Петербург'),
  makeUser(3, 'player1@groupgame.local', 'Иван', 'Петров', ['User'], 'Active', 'Москва', {
    attendanceRate: 0.95,
    subscription: { planCode: 'premium', planName: 'Premium', status: 'Active', currentPeriodEnd: inDays(14) },
  }),
  makeUser(4, 'player2@groupgame.local', 'Анна', 'Смирнова', ['User'], 'Active', 'Санкт-Петербург', {
    attendanceRate: 0.72,
    noShowCount: 2,
    subscription: { planCode: 'premium', planName: 'Premium', status: 'Suspended', currentPeriodEnd: inDays(7) },
  }),
  makeUser(5, 'player3@groupgame.local', 'Дмитрий', 'Козлов', ['User'], 'Suspended', 'Москва', { noShowCount: 4 }),
  makeUser(6, 'player4@groupgame.local', 'Елена', 'Волкова', ['User'], 'Active', 'Москва'),
  makeUser(7, 'player5@groupgame.local', 'Сергей', 'Новиков', ['User'], 'Blocked', 'Санкт-Петербург', { noShowCount: 5 }),
  makeUser(8, 'player6@groupgame.local', 'Ольга', 'Морозова', ['User'], 'Active', 'Москва'),
  makeUser(9, 'player7@groupgame.local', 'Павел', 'Орлов', ['User'], 'Active', 'Санкт-Петербург', { emailConfirmed: false }),
];

const sports: SportDto[] = [
  { id: uid(41), code: 'volleyball', name: 'Волейбол', isActive: true, levelsCount: 4 },
  { id: uid(42), code: 'football', name: 'Футбол', isActive: true, levelsCount: 3 },
  { id: uid(43), code: 'basketball', name: 'Баскетбол', isActive: true, levelsCount: 3 },
  { id: uid(44), code: 'hockey', name: 'Хоккей', isActive: false, levelsCount: 2 },
];

const levels: SportLevelDto[] = [
  { id: uid(51), sportId: uid(41), code: 'beginner', name: 'Новичок', sortOrder: 1, isActive: true },
  { id: uid(52), sportId: uid(41), code: 'amateur', name: 'Любитель', sortOrder: 2, isActive: true },
  { id: uid(53), sportId: uid(41), code: 'advanced', name: 'Продвинутый', sortOrder: 3, isActive: true },
  { id: uid(54), sportId: uid(41), code: 'pro', name: 'Профессионал', sortOrder: 4, isActive: true },
  { id: uid(55), sportId: uid(42), code: 'beginner', name: 'Новичок', sortOrder: 1, isActive: true },
  { id: uid(56), sportId: uid(42), code: 'amateur', name: 'Любитель', sortOrder: 2, isActive: true },
  { id: uid(57), sportId: uid(42), code: 'pro', name: 'Профессионал', sortOrder: 3, isActive: true },
  { id: uid(58), sportId: uid(43), code: 'beginner', name: 'Новичок', sortOrder: 1, isActive: true },
  { id: uid(59), sportId: uid(43), code: 'amateur', name: 'Любитель', sortOrder: 2, isActive: true },
  { id: uid(60), sportId: uid(43), code: 'pro', name: 'Профессионал', sortOrder: 3, isActive: true },
  { id: uid(61), sportId: uid(44), code: 'beginner', name: 'Новичок', sortOrder: 1, isActive: false },
  { id: uid(62), sportId: uid(44), code: 'amateur', name: 'Любитель', sortOrder: 2, isActive: false },
];

const cities: CityDto[] = [
  { id: uid(101), name: 'Москва', countryCode: 'RU', timeZoneId: 'Europe/Moscow', isActive: true, venuesCount: 3 },
  {
    id: uid(102),
    name: 'Санкт-Петербург',
    countryCode: 'RU',
    timeZoneId: 'Europe/Moscow',
    isActive: true,
    venuesCount: 2,
  },
  { id: uid(103), name: 'Казань', countryCode: 'RU', timeZoneId: 'Europe/Moscow', isActive: true, venuesCount: 1 },
  { id: uid(104), name: 'Сочи', countryCode: 'RU', timeZoneId: 'Europe/Moscow', isActive: false, venuesCount: 0 },
];

const venues: VenueDto[] = [
  {
    id: uid(201),
    cityId: uid(101),
    cityName: 'Москва',
    name: 'СК «Олимпийский»',
    address: 'ул. Спортивная, 12',
    latitude: 55.7558,
    longitude: 37.6173,
    description: '3 зала, паркет',
    isActive: true,
  },
  {
    id: uid(202),
    cityId: uid(101),
    cityName: 'Москва',
    name: 'Парк «Сокольники», площадка №2',
    address: 'Сокольнический вал, 1',
    latitude: 55.7931,
    longitude: 37.6756,
    description: 'Открытая площадка',
    isActive: true,
  },
  {
    id: uid(203),
    cityId: uid(101),
    cityName: 'Москва',
    name: 'Школа №1543',
    address: 'ул. Академика Бакулева, 6',
    latitude: 55.6421,
    longitude: 37.4743,
    description: 'Зал 24×12',
    isActive: true,
  },
  {
    id: uid(204),
    cityId: uid(102),
    cityName: 'Санкт-Петербург',
    name: 'Центр волейбола',
    address: 'Лиговский пр., 100',
    latitude: 59.9205,
    longitude: 30.3577,
    description: 'Профессиональный зал',
    isActive: true,
  },
  {
    id: uid(205),
    cityId: uid(102),
    cityName: 'Санкт-Петербург',
    name: 'Набережная реки Карповки',
    address: 'наб. реки Карповки, 5',
    latitude: 59.9665,
    longitude: 30.3187,
    description: 'Открытая площадка',
    isActive: true,
  },
  {
    id: uid(206),
    cityId: uid(103),
    cityName: 'Казань',
    name: 'Дворец спорта',
    address: 'ул. Баумана, 44',
    latitude: 55.7892,
    longitude: 49.1193,
    description: null,
    isActive: true,
  },
];

const entitlementsCatalog: EntitlementDto[] = [
  { code: 'CREATE_GAME', name: 'Создание игр', description: 'Создание одиночных игр', period: 'Month' },
  {
    code: 'CREATE_RECURRING_GAME',
    name: 'Повторяющиеся игры',
    description: 'Шаблоны регулярных игр',
    period: 'Month',
  },
  { code: 'ADVANCED_SEARCH', name: 'Расширенный поиск', description: 'Фильтры и геопоиск', period: 'Month' },
  {
    code: 'ADVANCED_STATISTICS',
    name: 'Расширенная статистика',
    description: 'Отчёты и выгрузки',
    period: 'Month',
  },
];

const plans: SubscriptionPlanDto[] = [
  {
    id: uid(301),
    code: 'free',
    name: 'Free',
    description: 'Базовый доступ: создание игр с лимитом',
    priceAmount: 0,
    currency: 'RUB',
    billingPeriod: 'Month',
    isActive: true,
    entitlements: [{ code: 'CREATE_GAME', name: 'Создание игр', limitValue: 4, period: 'Month' }],
  },
  {
    id: uid(302),
    code: 'premium',
    name: 'Premium',
    description: 'Для активных организаторов: повторяющиеся игры и поиск',
    priceAmount: 499,
    currency: 'RUB',
    billingPeriod: 'Month',
    isActive: true,
    entitlements: [
      { code: 'CREATE_GAME', name: 'Создание игр', limitValue: null, period: 'Month' },
      { code: 'CREATE_RECURRING_GAME', name: 'Повторяющиеся игры', limitValue: 5, period: 'Month' },
      { code: 'ADVANCED_SEARCH', name: 'Расширенный поиск', limitValue: null, period: 'Month' },
    ],
  },
  {
    id: uid(303),
    code: 'team',
    name: 'Team',
    description: 'Для клубов: все права и расширенная статистика',
    priceAmount: 4900,
    currency: 'RUB',
    billingPeriod: 'Year',
    isActive: false,
    entitlements: entitlementsCatalog.map((item) => ({ ...item, limitValue: null })),
  },
];

const subscriptions: AdminSubscriptionDto[] = [
  {
    id: uid(401),
    userId: uid(3),
    userDisplayName: 'Иван Петров',
    userEmail: 'player1@groupgame.local',
    planId: uid(302),
    planName: 'Premium',
    status: 'Active',
    startedAt: daysAgo(20),
    currentPeriodStart: daysAgo(20),
    currentPeriodEnd: daysFromNow(10),
    cancelledAt: null,
    autoRenew: true,
    provider: 'Simulated',
    externalId: 'mock-ext-401',
    createdAt: daysAgo(20),
    paidAt: daysAgo(20),
    confirmedAt: daysAgo(20),
    confirmedByUserId: uid(1),
  },
  {
    id: uid(402),
    userId: uid(4),
    userDisplayName: 'Анна Смирнова',
    userEmail: 'player2@groupgame.local',
    planId: uid(301),
    planName: 'Free',
    status: 'Active',
    startedAt: daysAgo(80),
    currentPeriodStart: daysAgo(80),
    currentPeriodEnd: daysFromNow(280),
    cancelledAt: null,
    autoRenew: false,
    provider: 'Manual',
    externalId: null,
    createdAt: daysAgo(80),
    paidAt: null,
    confirmedAt: daysAgo(80),
    confirmedByUserId: uid(1),
  },
  {
    id: uid(403),
    userId: uid(5),
    userDisplayName: 'Дмитрий Козлов',
    userEmail: 'player3@groupgame.local',
    planId: uid(302),
    planName: 'Premium',
    status: 'Expired',
    startedAt: daysAgo(60),
    currentPeriodStart: daysAgo(60),
    currentPeriodEnd: daysAgo(30),
    cancelledAt: null,
    autoRenew: false,
    provider: 'Simulated',
    externalId: 'mock-ext-403',
    createdAt: daysAgo(60),
    paidAt: daysAgo(60),
    confirmedAt: daysAgo(60),
    confirmedByUserId: uid(1),
  },
  {
    id: uid(404),
    userId: uid(8),
    userDisplayName: 'Ольга Морозова',
    userEmail: 'player6@groupgame.local',
    planId: uid(302),
    planName: 'Premium',
    status: 'Cancelled',
    startedAt: daysAgo(45),
    currentPeriodStart: daysAgo(45),
    currentPeriodEnd: daysFromNow(15),
    cancelledAt: daysAgo(5),
    autoRenew: false,
    provider: 'Simulated',
    externalId: 'mock-ext-404',
    createdAt: daysAgo(45),
    paidAt: daysAgo(45),
    confirmedAt: daysAgo(45),
    confirmedByUserId: uid(1),
  },
  {
    id: uid(405),
    userId: uid(6),
    userDisplayName: 'Елена Волкова',
    userEmail: 'player4@groupgame.local',
    planId: uid(302),
    planName: 'Premium',
    status: 'PendingApproval',
    startedAt: daysAgo(1),
    currentPeriodStart: daysAgo(1),
    currentPeriodEnd: daysFromNow(29),
    cancelledAt: null,
    autoRenew: true,
    provider: 'Simulated',
    externalId: 'mock-ext-405',
    createdAt: daysAgo(1),
    paidAt: daysAgo(1),
    confirmedAt: null,
    confirmedByUserId: null,
  },
];

/** Подписка в формате игрока: те же данные, но с кодом тарифа и правами. */
function playerSubscriptionDto(item: AdminSubscriptionDto): PlayerSubscriptionDto {
  const plan = plans.find((candidate) => candidate.id === item.planId);
  return {
    id: item.id,
    planCode: plan?.code ?? '',
    planName: item.planName,
    status: item.status,
    startedAt: item.startedAt,
    currentPeriodStart: item.currentPeriodStart,
    currentPeriodEnd: item.currentPeriodEnd,
    autoRenew: item.autoRenew,
    cancelledAt: item.cancelledAt,
    provider: item.provider,
    entitlements:
      item.status === 'Active' && plan
        ? plan.entitlements.map((entitlement) => ({
            code: entitlement.code,
            name: entitlement.name,
            usedCount: 0,
            limitValue: entitlement.limitValue ?? null,
          }))
        : [],
  };
}

interface GameSeed {
  n: number;
  name: string;
  sport: number;
  level: number;
  venue: number;
  status: GameStatus;
  start: string;
  duration: number;
  maxPlayers: number;
  occupied: number;
  waitlist: number;
  price: number;
  organizer: number;
  visibility?: GameDto['visibility'];
}

const gameSeeds: GameSeed[] = [
  {
    n: 501,
    name: 'Волейбол на закате',
    sport: 41,
    level: 52,
    venue: 201,
    status: 'Open',
    start: daysFromNow(1, 18),
    duration: 120,
    maxPlayers: 12,
    occupied: 10,
    waitlist: 0,
    price: 500,
    organizer: 3,
  },
  {
    n: 502,
    name: 'Утренняя тренировка: приём и подача',
    sport: 41,
    level: 51,
    venue: 203,
    status: 'Open',
    start: daysFromNow(2, 8),
    duration: 90,
    maxPlayers: 10,
    occupied: 4,
    waitlist: 0,
    price: 350,
    organizer: 4,
  },
  {
    n: 503,
    name: 'Пляжный волейбол 3×3',
    sport: 41,
    level: 53,
    venue: 202,
    status: 'Full',
    start: daysFromNow(3, 17),
    duration: 120,
    maxPlayers: 6,
    occupied: 6,
    waitlist: 2,
    price: 0,
    organizer: 3,
  },
  {
    n: 504,
    name: 'Футбол 8×8, вечерний',
    sport: 42,
    level: 56,
    venue: 205,
    status: 'Open',
    start: daysFromNow(4, 20),
    duration: 90,
    maxPlayers: 16,
    occupied: 11,
    waitlist: 0,
    price: 400,
    organizer: 6,
  },
  {
    n: 505,
    name: 'Баскетбол: стритбол на пару часов',
    sport: 43,
    level: 58,
    venue: 204,
    status: 'Completed',
    start: daysAgo(2, 19),
    duration: 120,
    maxPlayers: 10,
    occupied: 10,
    waitlist: 0,
    price: 300,
    organizer: 4,
  },
  {
    n: 506,
    name: 'Волейбол для новичков',
    sport: 41,
    level: 51,
    venue: 201,
    status: 'Cancelled',
    start: daysAgo(1, 19),
    duration: 90,
    maxPlayers: 12,
    occupied: 5,
    waitlist: 0,
    price: 300,
    organizer: 5,
    visibility: 'Public',
  },
  {
    n: 507,
    name: 'Игра в закрытом клубе',
    sport: 41,
    level: 54,
    venue: 204,
    status: 'Open',
    start: daysFromNow(5, 19),
    duration: 120,
    maxPlayers: 8,
    occupied: 7,
    waitlist: 0,
    price: 900,
    organizer: 8,
    visibility: 'Unlisted',
  },
  {
    n: 508,
    name: 'Черновик: турнир выходного дня',
    sport: 42,
    level: 57,
    venue: 203,
    status: 'Draft',
    start: daysFromNow(9, 11),
    duration: 180,
    maxPlayers: 20,
    occupied: 0,
    waitlist: 0,
    price: 1000,
    organizer: 3,
    visibility: 'Private',
  },
  {
    n: 509,
    name: 'Игра в процессе: волейбол',
    sport: 41,
    level: 53,
    venue: 204,
    status: 'InProgress',
    start: daysAgo(0, 15),
    duration: 120,
    maxPlayers: 12,
    occupied: 12,
    waitlist: 1,
    price: 450,
    organizer: 2,
  },
];

const games: GameDto[] = gameSeeds.map((seed) => {
  const sport = sports.find((item) => item.id === uid(seed.sport)) ?? sports[0]!;
  const level = levels.find((item) => item.id === uid(seed.level));
  const venue = venues.find((item) => item.id === uid(seed.venue)) ?? venues[0]!;
  const city = cities.find((item) => item.id === venue.cityId);
  const organizer = users.find((item) => item.id === uid(seed.organizer)) ?? users[0]!;
  const end = new Date(new Date(seed.start).getTime() + seed.duration * 60_000);
  return {
    id: uid(seed.n),
    name: seed.name,
    sportId: sport.id,
    sportName: sport.name,
    levelId: level?.id ?? null,
    levelName: level?.name ?? null,
    venueId: venue.id,
    venueName: venue.name,
    address: venue.address,
    cityId: city?.id ?? null,
    cityName: city?.name ?? null,
    latitude: venue.latitude,
    longitude: venue.longitude,
    startDateTimeUtc: seed.start,
    endDateTimeUtc: iso(end),
    timeZoneId: 'Europe/Moscow',
    startLocal: seed.start.slice(0, 16),
    durationMinutes: seed.duration,
    maxPlayers: seed.maxPlayers,
    occupiedPlaces: seed.occupied,
    waitlistCount: seed.waitlist,
    freePlaces: Math.max(0, seed.maxPlayers - seed.occupied),
    priceAmount: seed.price,
    currency: 'RUB',
    description: 'Дружеская игра для всех уровней. Приходите за 10 минут до начала.',
    rules: 'Не опаздывать, уважать соперников, обувь с нескользящей подошвой.',
    visibility: seed.visibility ?? 'Public',
    status: seed.status,
    organizer: {
      id: organizer.id,
      displayName: `${organizer.firstName} ${organizer.lastName}`,
      photoUrl: null,
      rating: 4.7,
      ratingCount: 12,
    },
    cancellationDeadlineHours: 3,
    createdAt: daysAgo(14, 10),
    updatedAt: daysAgo(2, 10),
  };
});

function makeParticipants(gameId: string, mainCount: number, waitlistCount: number): GameParticipantsDto {
  const main = users.slice(2, 2 + mainCount).map((user, index) => ({
    userId: user.id,
    displayName: `${user.firstName} ${user.lastName}`,
    email: user.email,
    photoUrl: null,
    status: 'Main' as const,
    queuePosition: null,
    joinedAt: daysAgo(5 - index, 12),
    attendance: 'Unknown' as const,
    rating: null,
  }));
  const waitlist = users.slice(2 + mainCount, 2 + mainCount + waitlistCount).map((user, index) => ({
    userId: user.id,
    displayName: `${user.firstName} ${user.lastName}`,
    email: user.email,
    photoUrl: null,
    status: 'Waitlist' as const,
    queuePosition: index + 1,
    joinedAt: daysAgo(1, 12),
    attendance: 'Unknown' as const,
    rating: null,
  }));
  void gameId;
  return { main, waitlist };
}

const participantsByGame = new Map<string, GameParticipantsDto>();
for (const game of games) {
  participantsByGame.set(game.id, makeParticipants(game.id, Math.min(game.occupiedPlaces, 8), game.waitlistCount));
}

const templates: GameTemplateDto[] = [
  {
    id: uid(601),
    name: 'Волейбол по вторникам и четвергам',
    sportId: uid(41),
    sportName: 'Волейбол',
    venueId: uid(201),
    venueName: 'СК «Олимпийский»',
    levelId: uid(52),
    levelName: 'Любитель',
    durationMinutes: 120,
    startTimeLocal: '19:00:00',
    recurrence: 'SelectedDays',
    daysOfWeek: [2, 4],
    startDate: dateOnly(daysAgo(30)),
    endDate: null,
    occurrences: null,
    maxPlayers: 12,
    priceAmount: 500,
    currency: 'RUB',
    timeZoneId: 'Europe/Moscow',
    status: 'Active',
    generatedCount: 18,
    nextOccurrenceUtc: daysFromNow(1, 19),
    organizerId: uid(3),
    organizerName: 'Иван Петров',
  },
  {
    id: uid(602),
    name: 'Футбол по субботам',
    sportId: uid(42),
    sportName: 'Футбол',
    venueId: uid(205),
    venueName: 'Набережная реки Карповки',
    levelId: uid(56),
    levelName: 'Любитель',
    durationMinutes: 90,
    startTimeLocal: '11:00:00',
    recurrence: 'Weekly',
    daysOfWeek: [6],
    startDate: dateOnly(daysAgo(60)),
    endDate: null,
    occurrences: null,
    maxPlayers: 16,
    priceAmount: 400,
    currency: 'RUB',
    timeZoneId: 'Europe/Moscow',
    status: 'Active',
    generatedCount: 9,
    nextOccurrenceUtc: daysFromNow(3, 11),
    organizerId: uid(6),
    organizerName: 'Елена Волкова',
  },
  {
    id: uid(603),
    name: 'Утренний баскетбол',
    sportId: uid(43),
    sportName: 'Баскетбол',
    venueId: uid(204),
    venueName: 'Центр волейбола',
    levelId: uid(59),
    levelName: 'Любитель',
    durationMinutes: 60,
    startTimeLocal: '07:30:00',
    recurrence: 'Daily',
    daysOfWeek: [],
    startDate: dateOnly(daysAgo(10)),
    endDate: dateOnly(daysFromNow(20)),
    occurrences: null,
    maxPlayers: 10,
    priceAmount: 250,
    currency: 'RUB',
    timeZoneId: 'Europe/Moscow',
    status: 'Paused',
    generatedCount: 10,
    nextOccurrenceUtc: null,
    organizerId: uid(4),
    organizerName: 'Анна Смирнова',
  },
  {
    id: uid(604),
    name: 'Архив: пляжный волейбол',
    sportId: uid(41),
    sportName: 'Волейбол',
    venueId: uid(202),
    venueName: 'Парк «Сокольники», площадка №2',
    levelId: uid(53),
    levelName: 'Продвинутый',
    durationMinutes: 120,
    startTimeLocal: '17:00:00',
    recurrence: 'Weekly',
    daysOfWeek: [7],
    startDate: dateOnly(daysAgo(200)),
    endDate: dateOnly(daysAgo(60)),
    occurrences: 12,
    maxPlayers: 6,
    priceAmount: 0,
    currency: 'RUB',
    timeZoneId: 'Europe/Moscow',
    status: 'Archived',
    generatedCount: 12,
    nextOccurrenceUtc: null,
    organizerId: uid(3),
    organizerName: 'Иван Петров',
  },
];

const complaintSeeds: Array<{
  n: number;
  targetType: 'User' | 'Game';
  targetUser: number | null;
  targetGame: number | null;
  reporter: number;
  category: ComplaintCategory;
  status: ComplaintStatus;
  description: string;
  resolution?: ComplaintResolution | null;
  note?: string | null;
  ageDays: number;
}> = [
  {
    n: 701,
    targetType: 'User',
    targetUser: 7,
    targetGame: null,
    reporter: 3,
    category: 'NoShow',
    status: 'New',
    description: 'Записался на игру и не пришёл без предупреждения. Уже второй раз за неделю.',
    ageDays: 1,
  },
  {
    n: 702,
    targetType: 'User',
    targetUser: 5,
    targetGame: null,
    reporter: 4,
    category: 'AggressiveBehavior',
    status: 'InReview',
    description: 'Во время игры вёл себя агрессивно, оскорблял других участников.',
    ageDays: 2,
  },
  {
    n: 703,
    targetType: 'Game',
    targetUser: null,
    targetGame: 506,
    reporter: 6,
    category: 'Fraud',
    status: 'New',
    description: 'Организатор собрал деньги и отменил игру, обещал вернуть — не вернул.',
    ageDays: 1,
  },
  {
    n: 704,
    targetType: 'User',
    targetUser: 7,
    targetGame: null,
    reporter: 8,
    category: 'Insult',
    status: 'Resolved',
    description: 'Оскорбления в комментариях к игре.',
    resolution: 'Warning',
    note: 'Вынесено предупреждение, пользователь уведомлён.',
    ageDays: 8,
  },
  {
    n: 705,
    targetType: 'Game',
    targetUser: null,
    targetGame: 507,
    reporter: 4,
    category: 'Other',
    status: 'Rejected',
    description: 'Игра скрыта из каталога, не могу найти.',
    resolution: 'None',
    note: 'Игра имеет статус Unlisted по решению организатора, нарушения нет.',
    ageDays: 4,
  },
  {
    n: 706,
    targetType: 'User',
    targetUser: 4,
    targetGame: null,
    reporter: 5,
    category: 'NoShow',
    status: 'New',
    description: 'Не пришла на игру, из-за неё не собралась команда.',
    ageDays: 0,
  },
];

const complaints: ComplaintDto[] = complaintSeeds.map((seed) => {
  const targetUserId = seed.targetUser;
  const targetGameId = seed.targetGame;
  const targetUser =
    typeof targetUserId === 'number'
      ? users.find((user) => user.id === uid(targetUserId))
      : null;
  const targetGame =
    typeof targetGameId === 'number'
      ? games.find((game) => game.id === uid(targetGameId))
      : null;
  const reporter = users.find((user) => user.id === uid(seed.reporter)) ?? users[0]!;
  return {
    id: uid(seed.n),
    targetType: seed.targetType,
    targetUserId: targetUser?.id ?? null,
    targetUserName: targetUser ? `${targetUser.firstName} ${targetUser.lastName}` : null,
    targetGameId: targetGame?.id ?? null,
    targetGameName: targetGame?.name ?? null,
    category: seed.category,
    status: seed.status,
    description: seed.description,
    reporterUserId: reporter.id,
    reporterUserName: `${reporter.firstName} ${reporter.lastName}`,
    resolution: seed.resolution ?? null,
    resolutionNote: seed.note ?? null,
    moderatorId: seed.status === 'New' || seed.status === 'InReview' ? null : uid(2),
    moderatorName: seed.status === 'New' || seed.status === 'InReview' ? null : 'Мария Модераторова',
    createdAt: daysAgo(seed.ageDays, 11),
    updatedAt: daysAgo(seed.ageDays, 13),
    resolvedAt: seed.status === 'Resolved' || seed.status === 'Rejected' ? daysAgo(seed.ageDays - 1, 15) : null,
  };
});

const blacklist: BlacklistEntryDto[] = [
  {
    id: uid(801),
    blockedUserId: uid(7),
    blockedUserName: 'Сергей Новиков',
    blockedUserEmail: 'player5@groupgame.local',
    reason: 'Пять неявок подряд, неуважение к участникам',
    organizerId: uid(3),
    organizerName: 'Иван Петров',
    createdAt: daysAgo(12),
    endsAt: null,
    isActive: true,
  },
  {
    id: uid(802),
    blockedUserId: uid(5),
    blockedUserName: 'Дмитрий Козлов',
    blockedUserEmail: 'player3@groupgame.local',
    reason: 'Агрессивное поведение на площадке',
    organizerId: uid(4),
    organizerName: 'Анна Смирнова',
    createdAt: daysAgo(5),
    endsAt: daysFromNow(25),
    isActive: true,
  },
  {
    id: uid(803),
    blockedUserId: uid(4),
    blockedUserName: 'Анна Смирнова',
    blockedUserEmail: 'player2@groupgame.local',
    reason: 'Систематические опоздания',
    organizerId: uid(6),
    organizerName: 'Елена Волкова',
    createdAt: daysAgo(40),
    endsAt: daysAgo(2),
    isActive: false,
  },
];

const notificationSeeds: Array<{
  n: number;
  type: NotificationType;
  title: string;
  message: string;
  user: number | null;
  ageHours: number;
  read: boolean;
}> = [
  {
    n: 901,
    type: 'JoinConfirmed',
    title: 'Вы записались на игру',
    message: 'Волейбол на закате — завтра в 18:00. Не забудьте спортивную форму.',
    user: 3,
    ageHours: 2,
    read: false,
  },
  {
    n: 902,
    type: 'GameFull',
    title: 'Игра заполнена',
    message: 'Пляжный волейбол 3×3: основной состав укомплектован, вы в резерве.',
    user: 4,
    ageHours: 5,
    read: false,
  },
  {
    n: 903,
    type: 'Reminder24h',
    title: 'Напоминание об игре',
    message: 'Футбол 8×8 начнётся завтра в 20:00.',
    user: 6,
    ageHours: 20,
    read: true,
  },
  {
    n: 904,
    type: 'ModerationAction',
    title: 'Жалоба рассмотрена',
    message: 'По вашей жалобе вынесено предупреждение пользователю.',
    user: 8,
    ageHours: 30,
    read: true,
  },
  {
    n: 905,
    type: 'SubscriptionChanged',
    title: 'Подписка активирована',
    message: 'Тариф Premium активен до конца месяца.',
    user: 3,
    ageHours: 48,
    read: true,
  },
  {
    n: 906,
    type: 'GameCancelled',
    title: 'Игра отменена',
    message: 'Волейбол для новичков отменён организатором. Причина: мало участников.',
    user: 5,
    ageHours: 26,
    read: false,
  },
  {
    n: 907,
    type: 'Broadcast',
    title: 'Плановые работы',
    message: 'Сегодня с 02:00 до 03:00 возможны перерывы в работе платформы.',
    user: null,
    ageHours: 72,
    read: true,
  },
  {
    n: 908,
    type: 'ComplaintResolved',
    title: 'Жалоба отклонена',
    message: 'Жалоба на игру «Игра в закрытом клубе» отклонена.',
    user: 4,
    ageHours: 96,
    read: true,
  },
  {
    n: 909,
    type: 'PromotedFromWaitlist',
    title: 'Вы в основном составе',
    message: 'Освободилось место в игре «Волейбол на закате» — вы переведены из резерва.',
    user: 5,
    ageHours: 12,
    read: false,
  },
  {
    n: 910,
    type: 'RatingsOpen',
    title: 'Оценки открыты',
    message: 'Оцените игру и участников: это поможет поднять качество игр.',
    user: 3,
    ageHours: 120,
    read: true,
  },
];

const notifications: NotificationDto[] = notificationSeeds.map((seed) => {
  const ownerId = seed.user;
  const user =
    typeof ownerId === 'number'
      ? users.find((item) => item.id === uid(ownerId))
      : null;
  return {
    id: uid(seed.n),
    type: seed.type,
    title: seed.title,
    message: seed.message,
    createdAt: new Date(now.getTime() - seed.ageHours * 3_600_000).toISOString(),
    isRead: seed.read,
    userId: user?.id ?? null,
    userName: user ? `${user.firstName} ${user.lastName}` : null,
  };
});

const auditLogs: AuditLogDto[] = Array.from({ length: 18 }, (_, index) => {
  const actors = ['admin@groupgame.local', 'moderator@groupgame.local'];
  const actions = [
    { action: 'users.status.updated', entityType: 'User', details: 'Статус изменён на Suspended' },
    { action: 'games.cancelled', entityType: 'Game', details: 'Игра отменена модератором' },
    { action: 'complaints.resolved', entityType: 'Complaint', details: 'Жалоба рассмотрена: Warning' },
    { action: 'plans.updated', entityType: 'SubscriptionPlan', details: 'Изменена цена тарифа' },
    { action: 'settings.updated', entityType: 'SystemSetting', details: 'Обновлены системные настройки' },
    { action: 'users.roles.updated', entityType: 'User', details: 'Выдана роль Moderator' },
  ];
  const action = actions[index % actions.length]!;
  return {
    id: uid(1001 + index),
    actorUserId: uid(index % 3 === 0 ? 2 : 1),
    actorEmail: actors[index % 2]!,
    action: action.action,
    entityType: action.entityType,
    entityId: uid(500 + index),
    details: action.details,
    ipAddress: `10.0.${index % 5}.${10 + index}`,
    createdAt: new Date(now.getTime() - (index + 1) * 5 * 3_600_000).toISOString(),
  };
});

const settings: SystemSettingDto[] = [
  {
    key: 'platform.defaultTimeZone',
    value: 'Europe/Moscow',
    description: 'Часовой пояс по умолчанию для новых пользователей',
    updatedAt: daysAgo(30),
  },
  {
    key: 'games.maxPlayersLimit',
    value: '30',
    description: 'Максимальное число игроков в игре',
    updatedAt: daysAgo(12),
  },
  {
    key: 'games.cancellationDeadlineHours',
    value: '3',
    description: 'Дедлайн отмены участия, часы',
    updatedAt: daysAgo(45),
  },
  {
    key: 'subscriptions.trialDays',
    value: '7',
    description: 'Длительность пробного периода, дни',
    updatedAt: daysAgo(20),
  },
  {
    key: 'moderation.autoBlockNoShowCount',
    value: '5',
    description: 'Порог авто-блокировки за неявки',
    updatedAt: daysAgo(8),
  },
  {
    key: 'notifications.broadcastEnabled',
    value: 'true',
    description: 'Разрешить массовые рассылки',
    updatedAt: daysAgo(3),
  },
  {
    key: 'support.email',
    value: 'support@groupgame.local',
    description: 'Почта поддержки',
    updatedAt: daysAgo(90),
  },
];

const sessionsByUser = new Map<string, UserSessionDto[]>();
for (const user of users) {
  sessionsByUser.set(user.id, [
    {
      id: uid(1100 + Number(user.id.slice(-3))),
      deviceName: 'Chrome 142 / Windows',
      ipAddress: '10.0.0.12',
      createdAt: daysAgo(3, 9),
      lastSeenAt: daysAgo(0, 8),
      expiresAt: daysFromNow(27),
      isCurrent: user.id === uid(1),
    },
    {
      id: uid(1200 + Number(user.id.slice(-3))),
      deviceName: 'Safari / iPhone',
      ipAddress: '10.0.0.44',
      createdAt: daysAgo(10, 19),
      lastSeenAt: daysAgo(1, 21),
      expiresAt: daysFromNow(20),
      isCurrent: false,
    },
  ]);
}

// ---------- Состояние сессии ----------

let sessionUserId: string | null = null;

function findUser(id: string): UserDto | undefined {
  return users.find((user) => user.id === id);
}

function currentUser(): UserDto {
  if (!sessionUserId) throw unauthorized();
  const user = findUser(sessionUserId);
  if (!user) throw unauthorized();
  if (user.accountStatus === 'Blocked') throw forbidden('Аккаунт заблокирован');
  return user;
}

function requireModerator(): UserDto {
  const user = currentUser();
  if (!user.roles.includes('Administrator') && !user.roles.includes('Moderator')) throw forbidden();
  return user;
}

function requireAdministrator(): UserDto {
  const user = currentUser();
  if (!user.roles.includes('Administrator')) throw forbidden();
  return user;
}

function displayName(user: UserDto): string {
  return `${user.firstName} ${user.lastName}`.trim() || user.email;
}

function authResponse(user: UserDto): AuthResponse {
  sessionUserId = user.id;
  return {
    accessToken: `mock-access:${user.id}:${Date.now()}`,
    refreshToken: `mock-refresh:${user.id}`,
    expiresIn: 900,
    user: clone(user),
  };
}

function pushAudit(action: string, entityType: string, entityId: string | null, details: string): void {
  const actor = sessionUserId ? findUser(sessionUserId) : null;
  auditLogs.unshift({
    id: newId(),
    actorUserId: actor?.id ?? null,
    actorEmail: actor?.email ?? null,
    action,
    entityType,
    entityId,
    details,
    ipAddress: '10.0.0.1',
    createdAt: new Date().toISOString(),
  });
}

function pushNotification(input: {
  type: NotificationType;
  title: string;
  message: string;
  userId?: string | null;
}): void {
  const user = input.userId ? findUser(input.userId) : null;
  notifications.unshift({
    id: newId(),
    type: input.type,
    title: input.title,
    message: input.message,
    createdAt: new Date().toISOString(),
    isRead: false,
    userId: user?.id ?? null,
    userName: user ? displayName(user) : null,
  });
}

// ---------- Обработчики ----------

function dashboard(): DashboardDto {
  const activeSubscriptions = subscriptions.filter((item) => item.status === 'Active');
  const mrr = activeSubscriptions.reduce((sum, item) => {
    const plan = plans.find((candidate) => candidate.id === item.planId);
    if (!plan) return sum;
    return sum + Math.round(plan.billingPeriod === 'Year' ? plan.priceAmount / 12 : plan.priceAmount);
  }, 0);
  const trends = Array.from({ length: 30 }, (_, index) => {
    const day = new Date(now);
    day.setUTCDate(day.getUTCDate() - (29 - index));
    return {
      date: day.toISOString().slice(0, 10),
      users: 2 + ((index * 5) % 7),
      games: 1 + ((index * 3) % 6),
      complaints: index % 4 === 0 ? 1 + (index % 2) : index % 5,
    };
  });
  return {
    users: {
      total: users.length,
      active: users.filter((user) => user.accountStatus === 'Active').length,
      blocked: users.filter((user) => user.accountStatus === 'Blocked').length,
      newLast30Days: 4,
    },
    games: {
      total: games.length,
      open: games.filter((game) => game.status === 'Open').length,
      completed: games.filter((game) => game.status === 'Completed').length,
      cancelled: games.filter((game) => game.status === 'Cancelled').length,
      createdLast30Days: 9,
    },
    complaints: {
      total: complaints.length,
      new: complaints.filter((item) => item.status === 'New').length,
      inReview: complaints.filter((item) => item.status === 'InReview').length,
      resolved: complaints.filter((item) => item.status === 'Resolved').length,
    },
    subscriptions: {
      active: activeSubscriptions.length,
      total: subscriptions.length,
      mrr,
    },
    trends,
  };
}

function stats(query: QueryRecord): StatsDto {
  const fromRaw = firstQueryValue(query, 'from');
  const toRaw = firstQueryValue(query, 'to');
  const groupBy = firstQueryValue(query, 'groupBy') === 'week' ? 'week' : 'day';
  const to = toRaw ? new Date(`${toRaw}T23:59:59Z`) : new Date(now);
  const from = fromRaw ? new Date(`${fromRaw}T00:00:00Z`) : new Date(now.getTime() - 29 * 86_400_000);
  const fromDay = Date.UTC(from.getUTCFullYear(), from.getUTCMonth(), from.getUTCDate());
  const toDay = Date.UTC(to.getUTCFullYear(), to.getUTCMonth(), to.getUTCDate());
  const days = Math.max(1, Math.min(180, Math.round((toDay - fromDay) / 86_400_000) + 1));
  const series = Array.from({ length: days }, (_, index) => {
    const day = new Date(from.getTime() + index * 86_400_000);
    return {
      period: day.toISOString().slice(0, 10),
      users: 2 + ((index * 5) % 7),
      games: 1 + ((index * 3) % 6),
      complaints: index % 4 === 0 ? 1 + (index % 2) : index % 5,
      revenue: ((index * 7) % 9) * 499,
    };
  });
  const totals = {
    newUsers: series.reduce((sum, point) => sum + point.users, 0),
    gamesCreated: series.reduce((sum, point) => sum + point.games, 0),
    gamesCompleted: Math.round(series.reduce((sum, point) => sum + point.games, 0) * 0.7),
    complaints: series.reduce((sum, point) => sum + point.complaints, 0),
    revenue: series.reduce((sum, point) => sum + point.revenue, 0),
  };
  return {
    from: from.toISOString().slice(0, 10),
    to: to.toISOString().slice(0, 10),
    groupBy,
    totals,
    series,
  };
}

function adminUserDetails(user: UserDto): AdminUserDetailsDto {
  return {
    user: clone(user),
    sessions: clone(sessionsByUser.get(user.id) ?? []),
    subscription: clone(subscriptions.find((item) => item.userId === user.id) ?? null),
    games: clone(games.filter((game) => game.organizer.id === user.id)),
    complaints: clone(
      complaints.filter(
        (item) => item.targetUserId === user.id || item.reporterUserId === user.id,
      ),
    ),
    blacklist: clone(blacklist.filter((item) => item.blockedUserId === user.id)),
    stats: {
      gamesPlayed: user.gamesPlayed,
      gamesOrganized: games.filter((game) => game.organizer.id === user.id).length,
      attendanceRate: user.attendanceRate,
      noShowCount: user.noShowCount,
    },
  };
}

function gameHistory(gameId: string): Array<{
  id: string;
  action: string;
  field: string | null;
  oldValue: string | null;
  newValue: string | null;
  changedByName: string | null;
  createdAt: string;
}> {
  const game = games.find((item) => item.id === gameId);
  if (!game) return [];
  return [
    {
      id: `${gameId}-h1`,
      action: 'GameCreated',
      field: null,
      oldValue: null,
      newValue: null,
      changedByName: game.organizer.displayName,
      createdAt: game.createdAt,
    },
    {
      id: `${gameId}-h2`,
      action: 'GameUpdated',
      field: 'startDateTimeUtc',
      oldValue: daysAgo(3, 18),
      newValue: game.startDateTimeUtc,
      changedByName: game.organizer.displayName,
      createdAt: daysAgo(2, 10),
    },
  ];
}

function route(request: MockRequest): unknown {
  const { method, path, query } = request;
  const body = bodyOf(request);
  const segments = path.split('/').filter(Boolean);
  const [root, second, third, fourth, fifth] = segments;

  // --- Auth ---
  if (path === '/auth/login' && method === 'POST') {
    const email = text(body, 'email').toLowerCase();
    const password = text(body, 'password');
    const user = users.find((item) => item.email.toLowerCase() === email);
    if (!user || DISPLAY_PASSWORDS[user.email] !== password) {
      throw new ApiError({ status: 401, code: 'INVALID_CREDENTIALS', message: 'Неверный email или пароль' });
    }
    if (user.accountStatus === 'Blocked') throw forbidden('Аккаунт заблокирован. Обратитесь в поддержку.');
    return authResponse(user);
  }

  if (path === '/auth/refresh' && method === 'POST') {
    const token = text(body, 'refreshToken');
    const match = /^mock-refresh:(.+)$/.exec(token);
    const user = match ? findUser(match[1]!) : undefined;
    if (!user) throw new ApiError({ status: 401, code: 'INVALID_REFRESH_TOKEN', message: 'Сессия истекла' });
    return authResponse(user);
  }

  if (path === '/auth/logout' && method === 'POST') {
    sessionUserId = null;
    return undefined;
  }

  if (path === '/system/info' && method === 'GET') {
    return {
      environment: 'Development',
      demoAccessEnabled: true,
      demoAccounts: [
        { role: 'player', email: 'player1@groupgame.local', password: 'Player123!' },
        { role: 'admin', email: 'admin@groupgame.local', password: 'Admin123!' },
        { role: 'moderator', email: 'moderator@groupgame.local', password: 'Moderator123!' },
      ],
    };
  }

  // --- Публичные справочники (до проверки авторизации) ---
  if (path === '/sports' && method === 'GET') {
    return clone(
      sports
        .filter((sport) => sport.isActive)
        .map((sport) => ({
          ...sport,
          levels: levels
            .filter((level) => level.sportId === sport.id && level.isActive)
            .sort((a, b) => a.sortOrder - b.sortOrder),
        })),
    );
  }

  if (root === 'sports' && second && third === 'levels' && method === 'GET') {
    return clone(levels.filter((level) => level.sportId === second).sort((a, b) => a.sortOrder - b.sortOrder));
  }

  if (path === '/cities' && method === 'GET') {
    const search = firstQueryValue(query, 'search') ?? '';
    return clone(cities.filter((city) => city.isActive && includesText([city.name], search)));
  }

  if (path === '/venues' && method === 'GET') {
    const search = firstQueryValue(query, 'search') ?? '';
    const cityId = firstQueryValue(query, 'cityId');
    return clone(
      venues.filter(
        (venue) =>
          venue.isActive &&
          (!cityId || venue.cityId === cityId) &&
          includesText([venue.name, venue.address], search),
      ),
    );
  }

  if (path === '/entitlements' && method === 'GET') {
    return clone(entitlementsCatalog);
  }

  if (path === '/users/me' && method === 'GET') {
    return clone(currentUser());
  }

  // --- Уведомления текущего администратора ---
  if (path === '/notifications' && method === 'GET') {
    const user = currentUser();
    const unreadOnly = firstQueryValue(query, 'unreadOnly') === 'true';
    const mine = notifications.filter(
      (item) => (item.userId === null || item.userId === user.id) && (!unreadOnly || !item.isRead),
    );
    return paginate(clone(mine), query);
  }

  if (path === '/notifications/unread-count' && method === 'GET') {
    const user = currentUser();
    return { count: notifications.filter((item) => item.userId === user.id && !item.isRead).length };
  }

  if (path === '/notifications/read-all' && method === 'POST') {
    const user = currentUser();
    for (const item of notifications) {
      if (item.userId === user.id) item.isRead = true;
    }
    return undefined;
  }

  if (root === 'notifications' && second && third === 'read' && method === 'POST') {
    const item = notifications.find((notification) => notification.id === second);
    if (!item) throw notFound('Уведомление не найдено');
    item.isRead = true;
    return undefined;
  }

  // --- Подписки игрока: checkout → страница-симулятор → подтверждение администратором ---
  if (path === '/subscriptions/plans' && method === 'GET') {
    return clone(plans.filter((plan) => plan.isActive));
  }

  if (path === '/subscriptions/me' && method === 'GET') {
    const user = currentUser();
    const activeStatuses: AdminSubscriptionDto['status'][] = [
      'Active',
      'Pending',
      'PendingApproval',
      'Suspended',
    ];
    const ownSubscription =
      [...subscriptions]
        .filter((item) => item.userId === user.id && activeStatuses.includes(item.status))
        .sort((a, b) => b.createdAt.localeCompare(a.createdAt))[0] ?? null;
    return {
      subscription: ownSubscription ? clone(playerSubscriptionDto(ownSubscription)) : null,
      entitlements: ownSubscription ? clone(playerSubscriptionDto(ownSubscription).entitlements) : [],
    };
  }

  if (path === '/subscriptions/checkout' && method === 'POST') {
    const user = currentUser();
    const planCode = text(body, 'planCode');
    const plan = plans.find((item) => item.code === planCode && item.isActive);
    if (!plan) throw notFound('Тариф не найден или недоступен');

    const reusable = subscriptions.find(
      (item) =>
        item.userId === user.id &&
        item.planId === plan.id &&
        (item.status === 'Active' || item.status === 'Pending' || item.status === 'PendingApproval'),
    );
    if (reusable) return clone(playerSubscriptionDto(reusable));

    const nowDate = new Date();
    const periodEnd = new Date(nowDate);
    if (plan.billingPeriod === 'Year') periodEnd.setFullYear(periodEnd.getFullYear() + 1);
    else periodEnd.setMonth(periodEnd.getMonth() + 1);

    const pending: AdminSubscriptionDto = {
      id: newId(),
      userId: user.id,
      userDisplayName: `${user.firstName} ${user.lastName}`,
      userEmail: user.email,
      planId: plan.id,
      planName: plan.name,
      status: 'Pending',
      startedAt: nowDate.toISOString(),
      currentPeriodStart: nowDate.toISOString(),
      currentPeriodEnd: periodEnd.toISOString(),
      cancelledAt: null,
      autoRenew: true,
      provider: 'Simulated',
      externalId: `mock-pay-${Date.now()}`,
      createdAt: nowDate.toISOString(),
      paidAt: null,
      confirmedAt: null,
      confirmedByUserId: null,
    };
    subscriptions.push(pending);
    pushAudit('subscription.checkout', 'Subscription', pending.id, `${user.email} → ${plan.code}`);
    return clone(playerSubscriptionDto(pending));
  }

  if (root === 'subscriptions' && second && third === 'simulate-payment' && method === 'POST') {
    const user = currentUser();
    const subscription = subscriptions.find((item) => item.id === second && item.userId === user.id);
    if (!subscription) throw notFound('Подписка не найдена');
    if (subscription.status === 'PendingApproval') return clone(playerSubscriptionDto(subscription));
    if (subscription.status !== 'Pending') {
      throw conflict('status', 'Платёж по этой подписке уже не ожидает оплаты');
    }
    subscription.paidAt = new Date().toISOString();
    subscription.status = 'PendingApproval';
    pushAudit('subscription.simulate_payment', 'Subscription', subscription.id, user.email);
    return clone(playerSubscriptionDto(subscription));
  }

  if (path === '/subscriptions/cancel' && method === 'POST') {
    const user = currentUser();
    const subscription = subscriptions.find(
      (item) => item.userId === user.id && item.status === 'Active',
    );
    if (!subscription) throw notFound('Активная подписка не найдена');
    subscription.autoRenew = false;
    subscription.cancelledAt = subscription.cancelledAt ?? new Date().toISOString();
    return clone(playerSubscriptionDto(subscription));
  }
  // --- Эндпоинты шаблонов и игр (не /admin, но требуют модератора) ---
  if (path === '/game-templates' && method === 'GET') {
    requireModerator();
    return paginate(clone(templates), query);
  }

  if (root === 'game-templates' && second && third === 'pause' && method === 'POST') {
    requireModerator();
    const template = templates.find((item) => item.id === second);
    if (!template) throw notFound('Шаблон не найден');
    const paused = boolValue(body, 'paused', true);
    template.status = paused ? 'Paused' : 'Active';
    template.nextOccurrenceUtc = paused ? null : daysFromNow(2, 19);
    pushAudit(paused ? 'templates.paused' : 'templates.resumed', 'GameTemplate', template.id, template.name);
    return clone(template);
  }

  if (root === 'game-templates' && second && segments.length === 2 && method === 'DELETE') {
    requireModerator();
    const index = templates.findIndex((item) => item.id === second);
    if (index === -1) throw notFound('Шаблон не найден');
    const [removed] = templates.splice(index, 1);
    pushAudit('templates.deleted', 'GameTemplate', second, removed?.name ?? '');
    return undefined;
  }

  if (root === 'games' && second && third === 'participants' && method === 'GET') {
    requireModerator();
    const participants = participantsByGame.get(second);
    if (!participants) throw notFound('Игра не найдена');
    return clone(participants);
  }

  if (root === 'games' && second && third === 'history' && method === 'GET') {
    requireModerator();
    return clone(gameHistory(second));
  }

  // --- Дальше только админка ---
  if (root !== 'admin') throw notFound('Эндпоинт не найден');

  // Dashboard / stats доступны модератору
  if (path === '/admin/dashboard' && method === 'GET') {
    requireModerator();
    return dashboard();
  }

  if (path === '/admin/stats' && method === 'GET') {
    requireModerator();
    return stats(query);
  }

  if (path === '/admin/users' && method === 'GET') {
    requireModerator();
    const search = firstQueryValue(query, 'search') ?? '';
    const role = firstQueryValue(query, 'role');
    const status = firstQueryValue(query, 'status');
    const filtered = sortByCreatedDesc(
      users.filter(
        (user) =>
          includesText([user.email, user.firstName, user.lastName, user.cityName], search) &&
          (!role || user.roles.includes(role as Role)) &&
          (!status || user.accountStatus === status),
      ),
    );
    return paginate(clone(filtered), query);
  }

  if (root === 'admin' && second === 'users' && third && segments.length === 3 && method === 'GET') {
    requireModerator();
    const user = findUser(third);
    if (!user) throw notFound('Пользователь не найден');
    return adminUserDetails(user);
  }

  if (root === 'admin' && second === 'users' && third && fourth === 'status' && method === 'PUT') {
    const actor = requireModerator();
    const user = findUser(third);
    if (!user) throw notFound('Пользователь не найден');
    const status = text(body, 'status') as AccountStatus;
    const reason = text(body, 'reason');
    if (!['Active', 'Suspended', 'Blocked'].includes(status)) throw validation('status', 'Некорректный статус');
    if (!reason) throw validation('reason', 'Укажите причину изменения статуса');
    if (user.id === actor.id) throw conflict('userId', 'Нельзя изменить статус собственного аккаунта');
    user.accountStatus = status;
    pushAudit('users.status.updated', 'User', user.id, `Статус: ${status}. Причина: ${reason}`);
    pushNotification({
      type: 'ModerationAction',
      title: 'Статус аккаунта изменён',
      message: `Ваш аккаунт получил статус ${status}.`,
      userId: user.id,
    });
    return clone(user);
  }

  if (root === 'admin' && second === 'users' && third && fourth === 'roles' && method === 'PUT') {
    requireAdministrator();
    const user = findUser(third);
    if (!user) throw notFound('Пользователь не найден');
    const rawRoles = Array.isArray(body.roles) ? body.roles : [];
    const nextRoles = rawRoles.filter((role): role is Role =>
      role === 'User' || role === 'Moderator' || role === 'Administrator',
    );
    if (nextRoles.length === 0) throw validation('roles', 'Нужна хотя бы одна роль');
    if (!nextRoles.includes('User')) nextRoles.unshift('User');
    user.roles = nextRoles;
    pushAudit('users.roles.updated', 'User', user.id, `Роли: ${nextRoles.join(', ')}`);
    return clone(user);
  }

  if (path === '/admin/games' && method === 'GET') {
    requireModerator();
    const search = firstQueryValue(query, 'search') ?? '';
    const status = firstQueryValue(query, 'status');
    const sportId = firstQueryValue(query, 'sportId');
    const cityId = firstQueryValue(query, 'cityId');
    const filtered = sortByCreatedDesc(
      games.filter(
        (game) =>
          includesText([game.name, game.organizer.displayName, game.cityName, game.venueName], search) &&
          (!status || game.status === status) &&
          (!sportId || game.sportId === sportId) &&
          (!cityId || game.cityId === cityId),
      ),
    );
    return paginate(clone(filtered), query);
  }

  if (root === 'admin' && second === 'games' && third && segments.length === 3 && method === 'GET') {
    requireModerator();
    const game = games.find((item) => item.id === third);
    if (!game) throw notFound('Игра не найдена');
    return clone(game);
  }

  if (root === 'admin' && second === 'games' && third && fourth === 'cancel' && method === 'POST') {
    requireModerator();
    const game = games.find((item) => item.id === third);
    if (!game) throw notFound('Игра не найдена');
    if (game.status === 'Cancelled' || game.status === 'Completed') {
      throw conflict('status', 'Игру нельзя отменить в текущем статусе');
    }
    const reason = text(body, 'reason');
    if (!reason) throw validation('reason', 'Укажите причину отмены');
    game.status = 'Cancelled';
    game.updatedAt = new Date().toISOString();
    pushAudit('games.cancelled', 'Game', game.id, `Причина: ${reason}`);
    for (const participant of participantsByGame.get(game.id)?.main ?? []) {
      pushNotification({
        type: 'GameCancelled',
        title: 'Игра отменена',
        message: `Игра «${game.name}» отменена. Причина: ${reason}`,
        userId: participant.userId,
      });
    }
    return clone(game);
  }

  if (path === '/admin/game-templates' && method === 'GET') {
    requireModerator();
    const search = firstQueryValue(query, 'search') ?? '';
    const status = firstQueryValue(query, 'status');
    const sportId = firstQueryValue(query, 'sportId');
    const filtered = templates.filter(
      (template) =>
        includesText([template.name, template.organizerName, template.venueName], search) &&
        (!status || template.status === status) &&
        (!sportId || template.sportId === sportId),
    );
    return paginate(clone(filtered), query);
  }

  if (path === '/admin/complaints' && method === 'GET') {
    requireModerator();
    const status = firstQueryValue(query, 'status');
    const category = firstQueryValue(query, 'category');
    const search = firstQueryValue(query, 'search') ?? '';
    const filtered = sortByCreatedDesc(
      complaints.filter(
        (item) =>
          (!status || item.status === status) &&
          (!category || item.category === category) &&
          includesText(
            [item.targetUserName, item.targetGameName, item.reporterUserName, item.description],
            search,
          ),
      ),
    );
    return paginate(clone(filtered), query);
  }

  if (root === 'admin' && second === 'complaints' && third && segments.length === 3 && method === 'GET') {
    requireModerator();
    const complaint = complaints.find((item) => item.id === third);
    if (!complaint) throw notFound('Жалоба не найдена');
    return clone(complaint);
  }

  if (root === 'admin' && second === 'complaints' && third && segments.length === 3 && method === 'PUT') {
    const moderator = requireModerator();
    const complaint = complaints.find((item) => item.id === third);
    if (!complaint) throw notFound('Жалоба не найдена');
    const status = text(body, 'status') as ComplaintStatus;
    const resolution = text(body, 'resolution') as ComplaintResolution;
    const resolutionNote = text(body, 'resolutionNote');
    if (!['InReview', 'Resolved', 'Rejected'].includes(status)) {
      throw validation('status', 'Недопустимый статус решения');
    }
    if (
      !['Warning', 'Restriction', 'TemporaryBlock', 'PermanentBlock', 'GameCancelled', 'None'].includes(resolution)
    ) {
      throw validation('resolution', 'Укажите решение по жалобе');
    }
    if (!resolutionNote) throw validation('resolutionNote', 'Добавьте комментарий к решению');
    complaint.status = status;
    complaint.resolution = resolution;
    complaint.resolutionNote = resolutionNote;
    complaint.moderatorId = moderator.id;
    complaint.moderatorName = displayName(moderator);
    complaint.updatedAt = new Date().toISOString();
    complaint.resolvedAt = status === 'Resolved' || status === 'Rejected' ? complaint.updatedAt : null;
    pushAudit('complaints.resolved', 'Complaint', complaint.id, `${status}: ${resolution}`);
    pushNotification({
      type: 'ComplaintResolved',
      title: 'Жалоба рассмотрена',
      message: `Статус: ${status}. ${resolutionNote}`,
      userId: complaint.reporterUserId,
    });
    return clone(complaint);
  }

  if (path === '/admin/blacklist' && method === 'GET') {
    requireModerator();
    const search = firstQueryValue(query, 'search') ?? '';
    const active = firstQueryValue(query, 'active');
    const filtered = sortByCreatedDesc(
      blacklist.filter(
        (entry) =>
          includesText([entry.blockedUserName, entry.blockedUserEmail, entry.reason], search) &&
          (active === undefined || String(entry.isActive) === active),
      ),
    );
    return paginate(clone(filtered), query);
  }

  if (root === 'admin' && second === 'blacklist' && third && segments.length === 3 && method === 'DELETE') {
    requireModerator();
    const index = blacklist.findIndex((entry) => entry.id === third);
    if (index === -1) throw notFound('Блокировка не найдена');
    const [removed] = blacklist.splice(index, 1);
    pushAudit('blacklist.removed', 'BlacklistEntry', third, removed?.blockedUserName ?? '');
    return undefined;
  }

  if (path === '/admin/subscriptions' && method === 'GET') {
    requireModerator();
    const status = firstQueryValue(query, 'status');
    const planId = firstQueryValue(query, 'planId');
    const userId = firstQueryValue(query, 'userId');
    const filtered = [...subscriptions]
      .filter(
        (item) =>
          (!status || item.status === status) &&
          (!planId || item.planId === planId) &&
          (!userId || item.userId === userId),
      )
      .sort((a, b) => b.createdAt.localeCompare(a.createdAt));
    return paginate(clone(filtered), query);
  }

  if (
    root === 'admin' &&
    second === 'subscriptions' &&
    third === 'users' &&
    fourth &&
    segments.length === 4 &&
    method === 'GET'
  ) {
    requireModerator();
    return clone(
      subscriptions
        .filter((item) => item.userId === fourth)
        .sort((a, b) => b.createdAt.localeCompare(a.createdAt)),
    );
  }

  if (path === '/admin/subscriptions/activate' && method === 'POST') {
    requireAdministrator();
    const targetUserId = text(body, 'userId');
    const planCode = text(body, 'planCode').toLowerCase();
    const durationMonths = numberValue(body, 'durationMonths');
    const reason = text(body, 'reason');
    const user = users.find((item) => item.id === targetUserId);
    if (!user) throw validation('userId', 'Пользователь не найден');
    const plan = plans.find((item) => item.code === planCode && item.isActive);
    if (!plan) throw validation('planCode', 'Тариф не найден или недоступен');
    if (durationMonths !== null && (durationMonths < 1 || durationMonths > 120)) {
      throw validation('durationMonths', 'Срок подписки: от 1 до 120 месяцев');
    }
    const nowDate = new Date();
    const periodEnd = new Date(nowDate);
    if (durationMonths !== null) periodEnd.setMonth(periodEnd.getMonth() + durationMonths);
    else if (plan.billingPeriod === 'Year') periodEnd.setFullYear(periodEnd.getFullYear() + 1);
    else periodEnd.setMonth(periodEnd.getMonth() + 1);
    for (const existing of subscriptions) {
      if (
        existing.userId === targetUserId &&
        (existing.status === 'Active' || existing.status === 'Pending')
      ) {
        existing.status = 'Cancelled';
        existing.cancelledAt = nowDate.toISOString();
      }
    }
    const subscription: AdminSubscriptionDto = {
      id: newId(),
      userId: targetUserId,
      userDisplayName: `${user.firstName} ${user.lastName}`,
      userEmail: user.email,
      planId: plan.id,
      planName: plan.name,
      status: 'Active',
      startedAt: nowDate.toISOString(),
      currentPeriodStart: nowDate.toISOString(),
      currentPeriodEnd: periodEnd.toISOString(),
      cancelledAt: null,
      autoRenew: true,
      provider: 'Manual',
      externalId: null,
      createdAt: nowDate.toISOString(),
      paidAt: null,
      confirmedAt: nowDate.toISOString(),
      confirmedByUserId: currentUser().id,
    };
    subscriptions.push(subscription);
    pushAudit(
      'subscription.admin_activate',
      'Subscription',
      subscription.id,
      `${user.email} → ${plan.code}${reason ? `; ${reason}` : ''}`,
    );
    pushNotification({
      type: 'SubscriptionChanged',
      title: 'Подписка активирована',
      message: `Администратор активировал тариф «${plan.name}».`,
      userId: targetUserId,
    });
    return clone(subscription);
  }

  if (root === 'admin' && second === 'subscriptions' && third && fourth === 'pause' && method === 'POST') {
    requireAdministrator();
    const subscription = subscriptions.find((item) => item.id === third);
    if (!subscription) throw notFound('Подписка не найдена');
    if (subscription.status === 'Cancelled' || subscription.status === 'Expired') {
      throw conflict('status', 'Нельзя приостановить отменённую или истёкшую подписку');
    }
    subscription.status = 'Suspended';
    pushAudit('subscription.admin_pause', 'Subscription', subscription.id, text(body, 'reason'));
    return clone(subscription);
  }

  if (root === 'admin' && second === 'subscriptions' && third && fourth === 'resume' && method === 'POST') {
    requireAdministrator();
    const subscription = subscriptions.find((item) => item.id === third);
    if (!subscription) throw notFound('Подписка не найдена');
    if (subscription.status !== 'Suspended') throw conflict('status', 'Подписка не приостановлена');
    subscription.status = 'Active';
    pushAudit('subscription.admin_resume', 'Subscription', subscription.id, '');
    return clone(subscription);
  }

  if (
    root === 'admin' &&
    second === 'subscriptions' &&
    third &&
    fourth === 'confirm-payment' &&
    method === 'POST'
  ) {
    const admin = requireAdministrator();
    const subscription = subscriptions.find((item) => item.id === third);
    if (!subscription) throw notFound('Подписка не найдена');
    if (subscription.status !== 'PendingApproval') {
      throw conflict('status', 'Оплата не ожидает подтверждения администратора');
    }
    const plan = plans.find((item) => item.id === subscription.planId);
    if (!plan) throw notFound('Тариф подписки не найден');
    const nowDate = new Date();
    for (const previous of subscriptions) {
      if (
        previous.userId === subscription.userId &&
        previous.id !== subscription.id &&
        previous.status === 'Active'
      ) {
        previous.status = 'Cancelled';
        previous.cancelledAt = previous.cancelledAt ?? nowDate.toISOString();
        previous.autoRenew = false;
      }
    }
    const periodEnd = new Date(nowDate);
    if (plan.billingPeriod === 'Year') periodEnd.setFullYear(periodEnd.getFullYear() + 1);
    else periodEnd.setMonth(periodEnd.getMonth() + 1);
    subscription.status = 'Active';
    subscription.startedAt = nowDate.toISOString();
    subscription.currentPeriodStart = nowDate.toISOString();
    subscription.currentPeriodEnd = periodEnd.toISOString();
    subscription.confirmedAt = nowDate.toISOString();
    subscription.confirmedByUserId = admin.id;
    subscription.autoRenew = true;
    pushAudit('subscription.payment_confirm', 'Subscription', subscription.id, subscription.userEmail);
    pushNotification({
      type: 'SubscriptionChanged',
      title: 'Подписка активирована',
      message: `Оплата подтверждена администратором: тариф «${plan.name}» активен.`,
      userId: subscription.userId,
    });
    return clone(subscription);
  }

  if (
    root === 'admin' &&
    second === 'subscriptions' &&
    third &&
    fourth === 'reject-payment' &&
    method === 'POST'
  ) {
    requireAdministrator();
    const subscription = subscriptions.find((item) => item.id === third);
    if (!subscription) throw notFound('Подписка не найдена');
    if (subscription.status !== 'Pending' && subscription.status !== 'PendingApproval') {
      throw conflict('status', 'Оплата по этой подписке не ожидает рассмотрения');
    }
    const reason = text(body, 'reason');
    subscription.status = 'Cancelled';
    subscription.cancelledAt = new Date().toISOString();
    subscription.autoRenew = false;
    pushAudit('subscription.payment_reject', 'Subscription', subscription.id, reason);
    pushNotification({
      type: 'SubscriptionChanged',
      title: 'Оплата отклонена',
      message: reason
        ? `Администратор отклонил оплату подписки: ${reason}`
        : 'Администратор отклонил оплату подписки.',
      userId: subscription.userId,
    });
    return clone(subscription);
  }
  if (root === 'admin' && second === 'subscriptions' && third && segments.length === 3 && method === 'DELETE') {
    requireAdministrator();
    const index = subscriptions.findIndex((item) => item.id === third);
    if (index === -1) throw notFound('Подписка не найдена');
    const [removed] = subscriptions.splice(index, 1);
    pushAudit('subscription.admin_delete', 'Subscription', third, removed?.userEmail ?? '');
    return undefined;
  }

  if (path === '/admin/plans' && method === 'GET') {
    requireAdministrator();
    return clone(plans);
  }

  if (path === '/admin/plans' && method === 'POST') {
    requireAdministrator();
    const code = text(body, 'code').toLowerCase();
    const name = text(body, 'name');
    if (!code || !/^[a-z0-9_-]+$/.test(code)) {
      throw validation('code', 'Код тарифа: латиница, цифры, дефис и подчёркивание');
    }
    if (!name) throw validation('name', 'Укажите название тарифа');
    if (plans.some((plan) => plan.code === code)) throw conflict('code', 'Тариф с таким кодом уже существует');
    const plan: SubscriptionPlanDto = {
      id: newId(),
      code,
      name,
      description: text(body, 'description') || null,
      priceAmount: numberValue(body, 'priceAmount', 0) ?? 0,
      currency: (text(body, 'currency') as SubscriptionPlanDto['currency']) || 'RUB',
      billingPeriod: text(body, 'billingPeriod') === 'Year' ? 'Year' : 'Month',
      isActive: boolValue(body, 'isActive', true),
      entitlements: [],
    };
    plans.push(plan);
    pushAudit('plans.created', 'SubscriptionPlan', plan.id, plan.name);
    return clone(plan);
  }

  if (root === 'admin' && second === 'plans' && third && fourth === 'entitlements' && method === 'PUT') {
    requireAdministrator();
    const plan = plans.find((item) => item.id === third);
    if (!plan) throw notFound('Тариф не найден');
    const raw = Array.isArray(body.entitlements) ? body.entitlements : [];
    const nextEntitlements: EntitlementDto[] = [];
    for (const item of raw) {
      const record = item && typeof item === 'object' ? (item as Record<string, unknown>) : {};
      const code = typeof record.code === 'string' ? record.code : '';
      const catalogItem = entitlementsCatalog.find((entry) => entry.code === code);
      if (!catalogItem) continue;
      const limitValue = typeof record.limitValue === 'number' ? record.limitValue : null;
      nextEntitlements.push({ ...catalogItem, limitValue });
    }
    plan.entitlements = nextEntitlements;
    pushAudit('plans.entitlements.updated', 'SubscriptionPlan', plan.id, plan.code);
    return clone(plan);
  }

  if (root === 'admin' && second === 'plans' && third && segments.length === 3) {
    requireAdministrator();
    const plan = plans.find((item) => item.id === third);
    if (!plan) throw notFound('Тариф не найден');
    if (method === 'PUT') {
      const code = text(body, 'code').toLowerCase();
      const name = text(body, 'name');
      if (code && plans.some((item) => item.code === code && item.id !== plan.id)) {
        throw conflict('code', 'Тариф с таким кодом уже существует');
      }
      plan.code = code || plan.code;
      plan.name = name || plan.name;
      plan.description = text(body, 'description') || null;
      plan.priceAmount = numberValue(body, 'priceAmount', plan.priceAmount) ?? plan.priceAmount;
      plan.currency = (text(body, 'currency') as SubscriptionPlanDto['currency']) || plan.currency;
      plan.billingPeriod = text(body, 'billingPeriod') === 'Year' ? 'Year' : 'Month';
      plan.isActive = boolValue(body, 'isActive', plan.isActive);
      pushAudit('plans.updated', 'SubscriptionPlan', plan.id, plan.name);
      return clone(plan);
    }
    if (method === 'DELETE') {
      const index = plans.findIndex((item) => item.id === third);
      if (index === -1) throw notFound('Тариф не найден');
      plans.splice(index, 1);
      pushAudit('plans.deleted', 'SubscriptionPlan', third, plan.name);
      return undefined;
    }
  }

  if (path === '/admin/sports' && method === 'GET') {
    requireModerator();
    return clone(sports);
  }

  if (path === '/admin/sports' && method === 'POST') {
    requireAdministrator();
    const code = text(body, 'code').toLowerCase();
    const name = text(body, 'name');
    if (!code) throw validation('code', 'Укажите код вида спорта');
    if (!name) throw validation('name', 'Укажите название вида спорта');
    if (sports.some((sport) => sport.code === code)) throw conflict('code', 'Вид спорта уже существует');
    const sport: SportDto = { id: newId(), code, name, isActive: boolValue(body, 'isActive', true), levelsCount: 0 };
    sports.push(sport);
    pushAudit('sports.created', 'Sport', sport.id, sport.name);
    return clone(sport);
  }

  if (root === 'admin' && second === 'sports' && third && segments.length === 3) {
    requireAdministrator();
    const sport = sports.find((item) => item.id === third);
    if (!sport) throw notFound('Вид спорта не найден');
    if (method === 'PUT') {
      const code = text(body, 'code').toLowerCase();
      if (code && sports.some((item) => item.code === code && item.id !== sport.id)) {
        throw conflict('code', 'Вид спорта с таким кодом уже существует');
      }
      sport.code = code || sport.code;
      sport.name = text(body, 'name') || sport.name;
      sport.isActive = boolValue(body, 'isActive', sport.isActive);
      pushAudit('sports.updated', 'Sport', sport.id, sport.name);
      return clone(sport);
    }
    if (method === 'DELETE') {
      if (games.some((game) => game.sportId === sport.id)) {
        throw conflict('id', 'Нельзя удалить вид спорта, у которого есть игры');
      }
      const index = sports.findIndex((item) => item.id === third);
      sports.splice(index, 1);
      for (let i = levels.length - 1; i >= 0; i -= 1) {
        if (levels[i]!.sportId === third) levels.splice(i, 1);
      }
      pushAudit('sports.deleted', 'Sport', third, sport.name);
      return undefined;
    }
  }

  if (root === 'admin' && second === 'sports' && third && fourth === 'levels' && segments.length === 4) {
    requireAdministrator();
    const sport = sports.find((item) => item.id === third);
    if (!sport) throw notFound('Вид спорта не найден');
    if (method === 'GET') {
      return clone(levels.filter((level) => level.sportId === third).sort((a, b) => a.sortOrder - b.sortOrder));
    }
    if (method === 'POST') {
      const code = text(body, 'code').toLowerCase();
      const name = text(body, 'name');
      if (!code) throw validation('code', 'Укажите код уровня');
      if (!name) throw validation('name', 'Укажите название уровня');
      if (levels.some((level) => level.sportId === third && level.code === code)) {
        throw conflict('code', 'Уровень с таким кодом уже существует');
      }
      const level: SportLevelDto = {
        id: newId(),
        sportId: third,
        code,
        name,
        sortOrder: numberValue(body, 'sortOrder', levels.filter((item) => item.sportId === third).length + 1) ?? 1,
        isActive: boolValue(body, 'isActive', true),
      };
      levels.push(level);
      sport.levelsCount = levels.filter((item) => item.sportId === third).length;
      pushAudit('sportLevels.created', 'SportLevel', level.id, `${sport.name}: ${level.name}`);
      return clone(level);
    }
  }

  if (
    root === 'admin' &&
    second === 'sports' &&
    third &&
    fourth === 'levels' &&
    fifth &&
    segments.length === 5
  ) {
    requireAdministrator();
    const level = levels.find((item) => item.id === fifth && item.sportId === third);
    if (!level) throw notFound('Уровень не найден');
    if (method === 'PUT') {
      level.code = text(body, 'code').toLowerCase() || level.code;
      level.name = text(body, 'name') || level.name;
      level.sortOrder = numberValue(body, 'sortOrder', level.sortOrder) ?? level.sortOrder;
      level.isActive = boolValue(body, 'isActive', level.isActive);
      pushAudit('sportLevels.updated', 'SportLevel', level.id, level.name);
      return clone(level);
    }
    if (method === 'DELETE') {
      const index = levels.findIndex((item) => item.id === fifth);
      levels.splice(index, 1);
      const sport = sports.find((item) => item.id === third);
      if (sport) sport.levelsCount = levels.filter((item) => item.sportId === third).length;
      pushAudit('sportLevels.deleted', 'SportLevel', fifth, level.name);
      return undefined;
    }
  }

  if (path === '/admin/cities' && method === 'GET') {
    requireModerator();
    return clone(cities);
  }

  if (path === '/admin/cities' && method === 'POST') {
    requireAdministrator();
    const name = text(body, 'name');
    if (!name) throw validation('name', 'Укажите название города');
    if (cities.some((city) => city.name.toLowerCase() === name.toLowerCase())) {
      throw conflict('name', 'Город уже существует');
    }
    const city: CityDto = {
      id: newId(),
      name,
      countryCode: text(body, 'countryCode') || 'RU',
      timeZoneId: text(body, 'timeZoneId') || 'Europe/Moscow',
      isActive: boolValue(body, 'isActive', true),
      venuesCount: 0,
    };
    cities.push(city);
    pushAudit('cities.created', 'City', city.id, city.name);
    return clone(city);
  }

  if (root === 'admin' && second === 'cities' && third && segments.length === 3) {
    requireAdministrator();
    const city = cities.find((item) => item.id === third);
    if (!city) throw notFound('Город не найден');
    if (method === 'PUT') {
      const name = text(body, 'name');
      if (name && cities.some((item) => item.name.toLowerCase() === name.toLowerCase() && item.id !== city.id)) {
        throw conflict('name', 'Город с таким названием уже существует');
      }
      city.name = name || city.name;
      city.countryCode = text(body, 'countryCode') || city.countryCode;
      city.timeZoneId = text(body, 'timeZoneId') || city.timeZoneId;
      city.isActive = boolValue(body, 'isActive', city.isActive);
      pushAudit('cities.updated', 'City', city.id, city.name);
      return clone(city);
    }
    if (method === 'DELETE') {
      if (venues.some((venue) => venue.cityId === city.id)) {
        throw conflict('id', 'Нельзя удалить город, у которого есть площадки');
      }
      const index = cities.findIndex((item) => item.id === third);
      cities.splice(index, 1);
      pushAudit('cities.deleted', 'City', third, city.name);
      return undefined;
    }
  }

  if (path === '/admin/venues' && method === 'GET') {
    requireModerator();
    const cityId = firstQueryValue(query, 'cityId');
    const search = firstQueryValue(query, 'search') ?? '';
    return clone(
      venues.filter(
        (venue) =>
          (!cityId || venue.cityId === cityId) && includesText([venue.name, venue.address, venue.cityName], search),
      ),
    );
  }

  if (path === '/admin/venues' && method === 'POST') {
    requireAdministrator();
    const cityId = text(body, 'cityId');
    const name = text(body, 'name');
    const address = text(body, 'address');
    const city = cities.find((item) => item.id === cityId);
    if (!city) throw validation('cityId', 'Выберите город');
    if (!name) throw validation('name', 'Укажите название площадки');
    if (!address) throw validation('address', 'Укажите адрес');
    const venue: VenueDto = {
      id: newId(),
      cityId,
      cityName: city.name,
      name,
      address,
      latitude: numberValue(body, 'latitude'),
      longitude: numberValue(body, 'longitude'),
      description: text(body, 'description') || null,
      isActive: boolValue(body, 'isActive', true),
    };
    venues.push(venue);
    city.venuesCount = venues.filter((item) => item.cityId === city.id).length;
    pushAudit('venues.created', 'Venue', venue.id, `${city.name}: ${venue.name}`);
    return clone(venue);
  }

  if (root === 'admin' && second === 'venues' && third && segments.length === 3) {
    requireAdministrator();
    const venue = venues.find((item) => item.id === third);
    if (!venue) throw notFound('Площадка не найдена');
    if (method === 'PUT') {
      const cityId = text(body, 'cityId') || venue.cityId;
      const city = cities.find((item) => item.id === cityId);
      if (!city) throw validation('cityId', 'Выберите город');
      venue.cityId = cityId;
      venue.cityName = city.name;
      venue.name = text(body, 'name') || venue.name;
      venue.address = text(body, 'address') || venue.address;
      venue.latitude = numberValue(body, 'latitude', venue.latitude);
      venue.longitude = numberValue(body, 'longitude', venue.longitude);
      venue.description = text(body, 'description') || null;
      venue.isActive = boolValue(body, 'isActive', venue.isActive);
      pushAudit('venues.updated', 'Venue', venue.id, venue.name);
      return clone(venue);
    }
    if (method === 'DELETE') {
      const index = venues.findIndex((item) => item.id === third);
      venues.splice(index, 1);
      const city = cities.find((item) => item.id === venue.cityId);
      if (city) city.venuesCount = venues.filter((item) => item.cityId === city.id).length;
      pushAudit('venues.deleted', 'Venue', third, venue.name);
      return undefined;
    }
  }

  if (path === '/admin/notifications' && method === 'GET') {
    requireModerator();
    const type = firstQueryValue(query, 'type');
    const search = firstQueryValue(query, 'search') ?? '';
    const filtered = notifications.filter(
      (item) => (!type || item.type === type) && includesText([item.title, item.message, item.userName], search),
    );
    return paginate(clone(filtered), query);
  }

  if (path === '/admin/notifications/broadcast' && method === 'POST') {
    requireModerator();
    const type = (text(body, 'type') || 'Broadcast') as NotificationType;
    const title = text(body, 'title');
    const message = text(body, 'message');
    const role = text(body, 'role') as Role | '';
    const userIds = Array.isArray(body.userIds) ? body.userIds.filter((id): id is string => typeof id === 'string') : [];
    if (!title) throw validation('title', 'Укажите заголовок рассылки');
    if (!message) throw validation('message', 'Укажите текст рассылки');
    if (!role && userIds.length === 0) throw validation('role', 'Выберите аудиторию рассылки');

    const targets = users.filter((user) => {
      if (userIds.length > 0) return userIds.includes(user.id);
      if (role) return user.roles.includes(role) || (role === 'User' && !user.roles.includes('Moderator') && !user.roles.includes('Administrator'));
      return true;
    });
    for (const target of targets) {
      pushNotification({ type, title, message, userId: target.id });
    }
    pushAudit('notifications.broadcast', 'Notification', null, `${title} — ${targets.length} получателей`);
    return { sentCount: targets.length };
  }

  if (path === '/admin/settings' && method === 'GET') {
    requireModerator();
    return clone(settings);
  }

  if (path === '/admin/system/info' && method === 'GET') {
    requireAdministrator();
    return {
      environment: 'Development',
      connectionString: 'Host=localhost;Database=GroupGame;Username=postgres;Password=***;Port=5432',
      serverIps: ['127.0.0.1'],
      clientIp: '127.0.0.1',
    };
  }

  if (path === '/admin/settings' && method === 'PUT') {
    const admin = requireAdministrator();
    const incoming = body.settings && typeof body.settings === 'object' ? (body.settings as Record<string, unknown>) : {};
    let updated = 0;
    for (const [key, value] of Object.entries(incoming)) {
      const setting = settings.find((item) => item.key === key);
      if (!setting) continue;
      setting.value = String(value);
      setting.updatedAt = new Date().toISOString();
      updated += 1;
    }
    if (updated === 0) throw validation('settings', 'Нет известных настроек для сохранения');
    pushAudit('settings.updated', 'SystemSetting', null, `Обновлено настроек: ${updated} (${admin.email})`);
    return clone(settings);
  }

  if (path === '/admin/audit' && method === 'GET') {
    requireModerator();
    const actorUserId = firstQueryValue(query, 'actorUserId');
    const entityType = firstQueryValue(query, 'entityType');
    const action = firstQueryValue(query, 'action');
    const search = firstQueryValue(query, 'search') ?? '';
    const filtered = auditLogs.filter(
      (item) =>
        (!actorUserId || item.actorUserId === actorUserId) &&
        (!entityType || item.entityType === entityType) &&
        (!action || item.action === action) &&
        includesText([item.actorEmail, item.action, item.entityType, item.details], search),
    );
    return paginate(clone(filtered), query);
  }

  throw notFound(`Эндпоинт ${method} ${path} не реализован в mock`);
}

/** Точка входа mock-транспорта (вызывается только при VITE_API_MOCK=true). */
export async function mockRequest<T>(request: MockRequest): Promise<T> {
  // Небольшая задержка делает состояния загрузки (skeleton) видимыми в демо.
  await new Promise((resolve) => setTimeout(resolve, 120));
  const result = route(request);
  // 204-ответы (delete/logout) не имеют тела — clone(undefined) невозможен.
  return (result === undefined ? undefined : clone(result)) as T;
}

/** Сброс состояния mock-базы (для тестов/повторной демонстрации). */
export function resetMockState(): void {
  sessionUserId = null;
}
