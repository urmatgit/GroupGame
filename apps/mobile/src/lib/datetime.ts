import { strings } from '@/i18n';

/**
 * Работа с датой/временем.
 *
 * Сервер отдаёт время в UTC (`startDateTimeUtc`) + IANA `timeZoneId`.
 * Пользователю время показывается в часовом поясе устройства
 * (AGENTS.md §5/ТЗ §9): это реализовано через `Intl.DateTimeFormat` с явным timeZone.
 */

export const MS_MINUTE = 60_000;
export const MS_HOUR = 3_600_000;
export const MS_DAY = 86_400_000;

export const RU_MONTHS_GENITIVE = [
  'января',
  'февраля',
  'марта',
  'апреля',
  'мая',
  'июня',
  'июля',
  'августа',
  'сентября',
  'октября',
  'ноября',
  'декабря',
] as const;

export const RU_MONTHS_NOMINATIVE = [
  'январь',
  'февраль',
  'март',
  'апрель',
  'май',
  'июнь',
  'июль',
  'август',
  'сентябрь',
  'октябрь',
  'ноябрь',
  'декабрь',
] as const;

/** Индекс 0 — воскресенье (как в Date.getDay()). */
export const RU_WEEKDAYS_SHORT = ['вс', 'пн', 'вт', 'ср', 'чт', 'пт', 'сб'] as const;
export const RU_WEEKDAYS_FULL = [
  'воскресенье',
  'понедельник',
  'вторник',
  'среда',
  'четверг',
  'пятница',
  'суббота',
] as const;
/** Индекс 0 — понедельник (для UI выбора дней недели). */
export const RU_WEEKDAYS_MON_FIRST = ['Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб', 'Вс'] as const;

const formatterCache = new Map<string, Intl.DateTimeFormat>();

function getNumericFormatter(timeZone: string): Intl.DateTimeFormat | null {
  const cached = formatterCache.get(timeZone);
  if (cached) return cached;
  try {
    const formatter = new Intl.DateTimeFormat('en-US', {
      timeZone,
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
      hourCycle: 'h23',
    });
    formatterCache.set(timeZone, formatter);
    return formatter;
  } catch {
    return null;
  }
}

export function getDeviceTimeZone(): string {
  try {
    const tz = Intl.DateTimeFormat().resolvedOptions().timeZone;
    return tz && tz.length > 0 ? tz : 'UTC';
  } catch {
    return 'UTC';
  }
}

export function pad2(value: number): string {
  return value < 10 ? `0${value}` : String(value);
}

export function toDate(value: string | number | Date | null | undefined): Date {
  if (value instanceof Date) return value;
  if (value === null || value === undefined || value === '') return new Date(NaN);
  return new Date(value);
}

export function isValidDate(date: Date | null | undefined): date is Date {
  return !!date && Number.isFinite(date.getTime());
}

export type ZonedParts = {
  year: number;
  month: number;
  day: number;
  hour: number;
  minute: number;
  second: number;
  /** 0 — воскресенье. */
  weekday: number;
};

/** Разбирает UTC-инстант в календарные части указанного часового пояса. */
export function getZonedParts(date: Date, timeZone: string = getDeviceTimeZone()): ZonedParts {
  const formatter = getNumericFormatter(timeZone);
  if (!formatter) {
    return {
      year: date.getFullYear(),
      month: date.getMonth() + 1,
      day: date.getDate(),
      hour: date.getHours(),
      minute: date.getMinutes(),
      second: date.getSeconds(),
      weekday: date.getDay(),
    };
  }
  const parts = formatter.formatToParts(date);
  const pick = (type: Intl.DateTimeFormatPartTypes): number => {
    const found = parts.find((part) => part.type === type);
    return found ? Number(found.value) : 0;
  };
  const year = pick('year');
  const month = pick('month');
  const day = pick('day');
  return {
    year,
    month,
    day,
    hour: pick('hour'),
    minute: pick('minute'),
    second: pick('second'),
    weekday: new Date(Date.UTC(year, month - 1, day)).getUTCDay(),
  };
}

/** Смещение часового пояса (в миллисекундах) относительно UTC для конкретного инстанта. */
export function getTimeZoneOffsetMs(date: Date, timeZone: string): number {
  const parts = getZonedParts(date, timeZone);
  const asUtc = Date.UTC(
    parts.year,
    parts.month - 1,
    parts.day,
    parts.hour,
    parts.minute,
    parts.second,
  );
  const floored = Math.floor(date.getTime() / 1000) * 1000;
  return asUtc - floored;
}

export type DateKeyParts = { year: number; month: number; day: number };
export type TimeParts = { hours: number; minutes: number };

export function parseDateKey(dateKey: string): DateKeyParts | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(dateKey.trim());
  if (!match) return null;
  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  if (!year || month < 1 || month > 12 || day < 1 || day > 31) return null;
  return { year, month, day };
}

export function parseTime(value: string): TimeParts | null {
  const match = /^(\d{1,2}):(\d{2})/.exec(value.trim());
  if (!match) return null;
  const hours = Number(match[1]);
  const minutes = Number(match[2]);
  if (hours > 23 || minutes > 59) return null;
  return { hours, minutes };
}

export function toDateKey(date: Date, timeZone: string = getDeviceTimeZone()): string {
  const parts = getZonedParts(date, timeZone);
  return `${parts.year}-${pad2(parts.month)}-${pad2(parts.day)}`;
}

export function addDaysToDateKey(dateKey: string, days: number): string {
  const parts = parseDateKey(dateKey);
  if (!parts) return dateKey;
  const date = new Date(Date.UTC(parts.year, parts.month - 1, parts.day));
  date.setUTCDate(date.getUTCDate() + days);
  return `${date.getUTCFullYear()}-${pad2(date.getUTCMonth() + 1)}-${pad2(date.getUTCDate())}`;
}

/** Локальные дата+время в указанном поясе -> UTC-инстант. */
export function zonedTimeToUtc(
  dateKey: string,
  time: string,
  timeZone: string = getDeviceTimeZone(),
): Date | null {
  const dateParts = parseDateKey(dateKey);
  const timeParts = parseTime(time);
  if (!dateParts || !timeParts) return null;
  const base = Date.UTC(
    dateParts.year,
    dateParts.month - 1,
    dateParts.day,
    timeParts.hours,
    timeParts.minutes,
    0,
    0,
  );
  const firstGuess = base - getTimeZoneOffsetMs(new Date(base), timeZone);
  const secondGuess = base - getTimeZoneOffsetMs(new Date(firstGuess), timeZone);
  return new Date(secondGuess);
}

export function utcIsoFromLocal(dateKey: string, time: string, timeZone?: string): string {
  const date = zonedTimeToUtc(dateKey, time, timeZone);
  return date ? date.toISOString() : '';
}

export function startOfLocalDayUtc(dateKey: string, timeZone: string = getDeviceTimeZone()): Date | null {
  return zonedTimeToUtc(dateKey, '00:00', timeZone);
}

export function endOfLocalDayUtc(dateKey: string, timeZone: string = getDeviceTimeZone()): Date | null {
  const nextDay = addDaysToDateKey(dateKey, 1);
  const start = zonedTimeToUtc(nextDay, '00:00', timeZone);
  return start ? new Date(start.getTime() - 1) : null;
}

export function todayDateKey(timeZone: string = getDeviceTimeZone(), now: Date = new Date()): string {
  return toDateKey(now, timeZone);
}

const monthGenitive = (month: number): string => RU_MONTHS_GENITIVE[month - 1] ?? '';
const monthNominative = (month: number): string => RU_MONTHS_NOMINATIVE[month - 1] ?? '';
const weekdayShort = (weekday: number): string => RU_WEEKDAYS_SHORT[weekday] ?? '';
const weekdayFull = (weekday: number): string => RU_WEEKDAYS_FULL[weekday] ?? '';

export function formatTime(date: Date, timeZone: string = getDeviceTimeZone()): string {
  if (!isValidDate(date)) return '—';
  const parts = getZonedParts(date, timeZone);
  return `${pad2(parts.hour)}:${pad2(parts.minute)}`;
}

/** «25 ноя» */
export function formatDateShort(date: Date, timeZone: string = getDeviceTimeZone()): string {
  if (!isValidDate(date)) return '—';
  const parts = getZonedParts(date, timeZone);
  return `${parts.day} ${monthGenitive(parts.month).slice(0, 3)}`;
}

/** «25 ноября» */
export function formatDayMonth(date: Date, timeZone: string = getDeviceTimeZone()): string {
  if (!isValidDate(date)) return '—';
  const parts = getZonedParts(date, timeZone);
  return `${parts.day} ${monthGenitive(parts.month)}`;
}

/** «25 ноября 2026» */
export function formatDateFull(date: Date, timeZone: string = getDeviceTimeZone()): string {
  if (!isValidDate(date)) return '—';
  const parts = getZonedParts(date, timeZone);
  return `${parts.day} ${monthGenitive(parts.month)} ${parts.year}`;
}

/** «ноябрь 2026» */
export function formatMonthYear(date: Date, timeZone: string = getDeviceTimeZone()): string {
  if (!isValidDate(date)) return '—';
  const parts = getZonedParts(date, timeZone);
  return `${monthNominative(parts.month)} ${parts.year}`;
}

export function formatWeekdayShort(date: Date, timeZone: string = getDeviceTimeZone()): string {
  if (!isValidDate(date)) return '—';
  return weekdayShort(getZonedParts(date, timeZone).weekday);
}

export function formatWeekdayFull(date: Date, timeZone: string = getDeviceTimeZone()): string {
  if (!isValidDate(date)) return '—';
  return weekdayFull(getZonedParts(date, timeZone).weekday);
}

/** «25 ноября, вт · 18:00» */
export function formatDateTime(date: Date, timeZone: string = getDeviceTimeZone()): string {
  if (!isValidDate(date)) return '—';
  return `${formatDayMonth(date, timeZone)}, ${formatWeekdayShort(date, timeZone)} · ${formatTime(date, timeZone)}`;
}

export function isSameLocalDay(a: Date, b: Date, timeZone: string): boolean {
  return toDateKey(a, timeZone) === toDateKey(b, timeZone);
}

function formatTimeRange(
  start: Date,
  end: Date | null,
  timeZone: string,
): string {
  if (!end || !isValidDate(end)) return formatTime(start, timeZone);
  if (isSameLocalDay(start, end, timeZone)) {
    return `${formatTime(start, timeZone)}–${formatTime(end, timeZone)}`;
  }
  return `${formatDateShort(start, timeZone)} ${formatTime(start, timeZone)} – ${formatDateShort(end, timeZone)} ${formatTime(end, timeZone)}`;
}

function relativeDayLabel(dateKey: string, nowKey: string): string | null {
  if (dateKey === nowKey) return strings.dateTime.today;
  if (dateKey === addDaysToDateKey(nowKey, 1)) return strings.dateTime.tomorrow;
  if (dateKey === addDaysToDateKey(nowKey, -1)) return strings.dateTime.yesterday;
  return null;
}

export type WhenOptions = {
  timeZone?: string;
  now?: Date | string;
};

/**
 * «Сегодня, 18:00–20:00» / «25 ноября, вт, 18:00–20:00».
 * Время всегда в часовом поясе устройства (или явно переданном).
 */
export function formatGameWhen(
  startUtc: string | Date | null | undefined,
  endUtc?: string | Date | null,
  options: WhenOptions = {},
): string {
  const timeZone = options.timeZone ?? getDeviceTimeZone();
  const start = toDate(startUtc);
  if (!isValidDate(start)) return '—';
  const end = endUtc ? toDate(endUtc) : null;
  const now = options.now ? toDate(options.now) : new Date();
  const startKey = toDateKey(start, timeZone);
  const nowKey = toDateKey(now, timeZone);
  const timeRange = formatTimeRange(start, end, timeZone);
  const label = relativeDayLabel(startKey, nowKey);
  if (label) return `${label}, ${timeRange}`;
  const startParts = getZonedParts(start, timeZone);
  const nowParts = getZonedParts(now, timeZone);
  const year = startParts.year === nowParts.year ? '' : ` ${startParts.year}`;
  return `${startParts.day} ${monthGenitive(startParts.month)}${year}, ${weekdayShort(startParts.weekday)}, ${timeRange}`;
}

/** «25 ноября, 18:00» (короткая подпись для списков) */
export function formatGameDayTime(
  startUtc: string | Date | null | undefined,
  options: WhenOptions = {},
): string {
  const timeZone = options.timeZone ?? getDeviceTimeZone();
  const start = toDate(startUtc);
  if (!isValidDate(start)) return '—';
  const now = options.now ? toDate(options.now) : new Date();
  const label = relativeDayLabel(toDateKey(start, timeZone), toDateKey(now, timeZone));
  const time = formatTime(start, timeZone);
  return label ? `${label}, ${time}` : `${formatDateShort(start, timeZone)}, ${time}`;
}

export function formatDuration(minutes: number | null | undefined): string {
  const total = Math.max(0, Math.round(Number(minutes ?? 0)));
  const hours = Math.floor(total / 60);
  const rest = total % 60;
  if (hours === 0) return `${rest} ${strings.common.minutesShort}`;
  if (rest === 0) return `${hours} ${strings.common.hoursShort}`;
  return `${hours} ${strings.common.hoursShort} ${rest} ${strings.common.minutesShort}`;
}

const CURRENCY_SYMBOLS: Record<string, string> = {
  RUB: '₽',
  USD: '$',
  EUR: '€',
  KZT: '₸',
  BYN: 'Br',
  UAH: '₴',
  GEL: '₾',
  AMD: '֏',
  KGS: 'сом',
};

function formatMoneyNumber(value: number): string {
  const rounded = Math.round(value * 100) / 100;
  const fixed = rounded.toFixed(2);
  const dot = fixed.indexOf('.');
  const intPart = dot >= 0 ? fixed.slice(0, dot) : fixed;
  const fracPart = dot >= 0 ? fixed.slice(dot + 1) : '00';
  const grouped = intPart.replace(/\B(?=(\d{3})+(?!\d))/g, ' ');
  return fracPart === '00' ? grouped : `${grouped},${fracPart}`;
}

export function formatMoney(
  amount: number | string | null | undefined,
  currency: string = 'RUB',
): string {
  const value = typeof amount === 'string' ? Number(amount) : Number(amount ?? 0);
  if (!Number.isFinite(value) || value <= 0) return strings.dateTime.free;
  const symbol = CURRENCY_SYMBOLS[currency.toUpperCase()] ?? currency.toUpperCase();
  return `${formatMoneyNumber(value)} ${symbol}`;
}

export function formatRating(score: number | null | undefined): string {
  const value = Number(score ?? 0);
  if (!Number.isFinite(value) || value <= 0) return '—';
  const rounded = Math.round(value * 10) / 10;
  return String(rounded).replace('.', ',');
}

export function formatPercent(rate: number | null | undefined): string {
  const value = Number(rate ?? 0);
  if (!Number.isFinite(value)) return '—';
  const normalized = value > 1 ? value / 100 : value;
  return `${Math.round(normalized * 100)}%`;
}

/** «5 минут назад», «2 часа назад», «3 дня назад» */
export function formatRelativeTime(
  value: string | Date | null | undefined,
  now: Date = new Date(),
): string {
  const date = toDate(value);
  if (!isValidDate(date)) return '—';
  const diff = now.getTime() - date.getTime();
  if (diff < 0) {
    const aheadMinutes = Math.round(Math.abs(diff) / MS_MINUTE);
    if (aheadMinutes < 1) return strings.dateTime.now;
    if (aheadMinutes < 60) return strings.dateTime.inMinutes(aheadMinutes);
    const aheadHours = Math.round(aheadMinutes / 60);
    if (aheadHours < 24) return strings.dateTime.inHours(aheadHours);
    return strings.dateTime.inDays(Math.round(aheadHours / 24));
  }
  const minutes = Math.floor(diff / MS_MINUTE);
  if (minutes < 1) return strings.dateTime.justNow;
  if (minutes < 60) return strings.dateTime.minutesAgo(minutes);
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return strings.dateTime.hoursAgo(hours);
  const days = Math.floor(hours / 24);
  if (days < 7) return strings.dateTime.daysAgo(days);
  return formatDayMonth(date);
}

export function hoursUntil(value: string | Date | null | undefined, now: Date = new Date()): number | null {
  const date = toDate(value);
  if (!isValidDate(date)) return null;
  return (date.getTime() - now.getTime()) / MS_HOUR;
}

export function minutesUntil(value: string | Date | null | undefined, now: Date = new Date()): number | null {
  const date = toDate(value);
  if (!isValidDate(date)) return null;
  return (date.getTime() - now.getTime()) / MS_MINUTE;
}

export function isPast(value: string | Date | null | undefined, now: Date = new Date()): boolean {
  const date = toDate(value);
  if (!isValidDate(date)) return false;
  return date.getTime() < now.getTime();
}

export function isFuture(value: string | Date | null | undefined, now: Date = new Date()): boolean {
  const date = toDate(value);
  if (!isValidDate(date)) return false;
  return date.getTime() > now.getTime();
}

/** «сегодня в 18:00» / «завтра в 18:00» / «25 ноября в 18:00» */
export function formatDayTimeWithPreposition(
  value: string | Date | null | undefined,
  options: WhenOptions = {},
): string {
  const timeZone = options.timeZone ?? getDeviceTimeZone();
  const date = toDate(value);
  if (!isValidDate(date)) return '—';
  const now = options.now ? toDate(options.now) : new Date();
  const key = toDateKey(date, timeZone);
  const nowKey = toDateKey(now, timeZone);
  const time = formatTime(date, timeZone);
  if (key === nowKey) return strings.dateTime.todayAt(time);
  if (key === addDaysToDateKey(nowKey, 1)) return strings.dateTime.tomorrowAt(time);
  return `${formatDayMonth(date, timeZone)} в ${time}`;
}
