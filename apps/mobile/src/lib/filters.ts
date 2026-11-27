import type { GameFormat, GameSort, GameStatus } from '@/api/types';
import { strings } from '@/i18n';
import {
  addDaysToDateKey,
  endOfLocalDayUtc,
  getDeviceTimeZone,
  getZonedParts,
  startOfLocalDayUtc,
  todayDateKey,
  utcIsoFromLocal,
} from '@/lib/datetime';

export type GameFilters = {
  query: string;
  sportId: string | null;
  levelId: string | null;
  cityId: string | null;
  /** Локальная дата YYYY-MM-DD. */
  dateFrom: string | null;
  /** Локальная дата YYYY-MM-DD. */
  dateTo: string | null;
  /** HH:mm локальное время. */
  timeFrom: string;
  timeTo: string;
  freeOnly: boolean;
  /** Цена как строка для input; пустая строка = без фильтра. */
  maxPrice: string;
  sort: GameSort;
  status: GameStatus | '';
  format: GameFormat | '';
};

export const defaultFilters: GameFilters = {
  query: '',
  sportId: null,
  levelId: null,
  cityId: null,
  dateFrom: null,
  dateTo: null,
  timeFrom: '',
  timeTo: '',
  freeOnly: false,
  maxPrice: '',
  sort: 'startAt',
  status: '',
  format: '',
};

export function createDefaultFilters(): GameFilters {
  return { ...defaultFilters };
}

const SORT_VALUES: GameSort[] = ['startAt', 'distance', 'createdAt', 'popularity'];

export const SORT_OPTIONS: Array<{ value: GameSort; label: string }> = [
  { value: 'startAt', label: strings.filters.sortStartAt },
  { value: 'distance', label: strings.filters.sortDistance },
  { value: 'createdAt', label: strings.filters.sortCreatedAt },
  { value: 'popularity', label: strings.filters.sortPopularity },
];

export function isGameSort(value: unknown): value is GameSort {
  return typeof value === 'string' && (SORT_VALUES as string[]).includes(value);
}

export function countActiveFilters(filters: GameFilters): number {
  let count = 0;
  if (filters.query.trim().length > 0) count += 1;
  if (filters.sportId) count += 1;
  if (filters.levelId) count += 1;
  if (filters.cityId) count += 1;
  if (filters.dateFrom) count += 1;
  if (filters.dateTo) count += 1;
  if (filters.timeFrom) count += 1;
  if (filters.timeTo) count += 1;
  if (filters.freeOnly) count += 1;
  if (filters.maxPrice.trim().length > 0 && Number.isFinite(Number(filters.maxPrice))) count += 1;
  if (filters.status) count += 1;
  if (filters.format) count += 1;
  return count;
}

export function hasActiveFilters(filters: GameFilters): boolean {
  return countActiveFilters(filters) > 0;
}

const DATE_KEY_RE = /^\d{4}-\d{2}-\d{2}$/;
const TIME_RE = /^([01]\d|2[0-3]):[0-5]\d$/;

export function isValidDateKey(value: string | null | undefined): boolean {
  return !!value && DATE_KEY_RE.test(value);
}

export function isValidTimeValue(value: string | null | undefined): boolean {
  return !!value && TIME_RE.test(value);
}

function parsePrice(value: string): number | null {
  const normalized = value.trim().replace(',', '.');
  if (normalized.length === 0) return null;
  const parsed = Number(normalized);
  if (!Number.isFinite(parsed) || parsed < 0) return null;
  return parsed;
}

/**
 * Параметры запроса каталога (`GET /api/games`) по фильтрам.
 * Даты переводятся из локальных суток устройства в UTC-инстанты.
 */
export function buildGamesQuery(
  filters: GameFilters,
  page: number = 1,
  pageSize: number = 20,
  timeZone: string = getDeviceTimeZone(),
): Record<string, string> {
  const query: Record<string, string> = {
    page: String(Math.max(1, page)),
    pageSize: String(Math.max(1, pageSize)),
  };
  const search = filters.query.trim();
  if (search.length > 0) query.search = search;
  if (filters.sportId) query.sportId = filters.sportId;
  if (filters.levelId) query.levelId = filters.levelId;
  if (filters.cityId) query.cityId = filters.cityId;
  if (isValidDateKey(filters.dateFrom) && filters.dateFrom) {
    const from = startOfLocalDayUtc(filters.dateFrom, timeZone);
    if (from) query.dateFrom = from.toISOString();
  }
  if (isValidDateKey(filters.dateTo) && filters.dateTo) {
    const to = endOfLocalDayUtc(filters.dateTo, timeZone);
    if (to) query.dateTo = to.toISOString();
  }
  if (isValidTimeValue(filters.timeFrom)) query.timeFrom = filters.timeFrom;
  if (isValidTimeValue(filters.timeTo)) query.timeTo = filters.timeTo;
  if (filters.freeOnly) query.freeOnly = 'true';
  const maxPrice = parsePrice(filters.maxPrice);
  if (maxPrice !== null) query.maxPrice = String(maxPrice);
  if (filters.status) query.status = filters.status;
  if (filters.format) query.format = filters.format;
  query.sort = filters.sort;
  return query;
}

/** Сериализация фильтров для навигации (только непустые значения). */
export function serializeFilters(filters: GameFilters): Record<string, string> {
  const params: Record<string, string> = {};
  if (filters.query.trim()) params.query = filters.query.trim();
  if (filters.sportId) params.sportId = filters.sportId;
  if (filters.levelId) params.levelId = filters.levelId;
  if (filters.cityId) params.cityId = filters.cityId;
  if (filters.dateFrom) params.dateFrom = filters.dateFrom;
  if (filters.dateTo) params.dateTo = filters.dateTo;
  if (filters.timeFrom) params.timeFrom = filters.timeFrom;
  if (filters.timeTo) params.timeTo = filters.timeTo;
  if (filters.freeOnly) params.freeOnly = 'true';
  if (filters.maxPrice) params.maxPrice = filters.maxPrice;
  if (filters.sort !== defaultFilters.sort) params.sort = filters.sort;
  if (filters.status) params.status = filters.status;
  if (filters.format) params.format = filters.format;
  return params;
}

type RouteParams = Record<string, string | string[] | undefined>;

function paramValue(params: RouteParams, key: string): string | null {
  const value = params[key];
  if (Array.isArray(value)) return value[0] ?? null;
  return value ?? null;
}

export function deserializeFilters(params: RouteParams): GameFilters {
  const base = createDefaultFilters();
  const sort = paramValue(params, 'sort');
  const status = paramValue(params, 'status');
  return {
    ...base,
    query: paramValue(params, 'query') ?? '',
    sportId: paramValue(params, 'sportId'),
    levelId: paramValue(params, 'levelId'),
    cityId: paramValue(params, 'cityId'),
    dateFrom: paramValue(params, 'dateFrom'),
    dateTo: paramValue(params, 'dateTo'),
    timeFrom: paramValue(params, 'timeFrom') ?? '',
    timeTo: paramValue(params, 'timeTo') ?? '',
    freeOnly: paramValue(params, 'freeOnly') === 'true',
    maxPrice: paramValue(params, 'maxPrice') ?? '',
    sort: isGameSort(sort) ? sort : base.sort,
    status: status === 'Open' || status === 'Full' ? status : '',
    format: (['Game','Training','Leisure','Meetup'] as string[]).includes(paramValue(params, 'format') ?? '')
      ? (paramValue(params, 'format') as GameFormat)
      : '',
  };
}

/** «Сегодня» / «Выходные» — быстрые фильтры ленты. */
export function getQuickDateRange(
  kind: 'today' | 'weekend',
  now: Date = new Date(),
  timeZone: string = getDeviceTimeZone(),
): { dateFrom: string; dateTo: string } {
  const today = todayDateKey(timeZone, now);
  if (kind === 'today') return { dateFrom: today, dateTo: today };
  const weekday = getZonedParts(now, timeZone).weekday;
  const daysToSaturday = (6 - weekday + 7) % 7;
  const saturday = addDaysToDateKey(today, daysToSaturday);
  return { dateFrom: saturday, dateTo: addDaysToDateKey(saturday, 1) };
}

/** Утилита для тестов/форм: локальная дата+время -> UTC ISO. */
export function localDateTimeToUtcIso(
  dateKey: string,
  time: string,
  timeZone?: string,
): string {
  return utcIsoFromLocal(dateKey, time, timeZone);
}
