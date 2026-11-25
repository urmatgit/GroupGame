import { getLocaleTag } from '@/i18n';
/** Форматирование дат, денег, чисел и длительностей. Локаль — выбранный язык интерфейса. */

function dateLocale(): string {
  return getLocaleTag();
}

function toDate(value: string | number | Date | null | undefined): Date | null {
  if (value === null || value === undefined || value === '') return null;
  const date = value instanceof Date ? value : new Date(value);
  return Number.isNaN(date.getTime()) ? null : date;
}

export function formatDate(value: string | Date | null | undefined): string {
  const date = toDate(value);
  if (!date) return '—';
  return new Intl.DateTimeFormat(dateLocale(), {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
  }).format(date);
}

export function formatDateTime(
  value: string | Date | null | undefined,
  timeZoneId?: string | null,
): string {
  const date = toDate(value);
  if (!date) return '—';
  const options: Intl.DateTimeFormatOptions = {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  };
  if (timeZoneId) {
    try {
      return new Intl.DateTimeFormat(dateLocale(), { ...options, timeZone: timeZoneId }).format(date);
    } catch {
      // некорректный IANA-идентификатор — форматируем в часовом поясе браузера
    }
  }
  return new Intl.DateTimeFormat(dateLocale(), options).format(date);
}

export function formatDateShort(value: string | Date | null | undefined): string {
  const date = toDate(value);
  if (!date) return '—';
  return new Intl.DateTimeFormat(dateLocale(), { day: '2-digit', month: '2-digit' }).format(date);
}

export function formatTime(value: string | Date | null | undefined, timeZoneId?: string | null): string {
  const date = toDate(value);
  if (!date) return '—';
  const options: Intl.DateTimeFormatOptions = { hour: '2-digit', minute: '2-digit' };
  if (timeZoneId) {
    try {
      return new Intl.DateTimeFormat(dateLocale(), { ...options, timeZone: timeZoneId }).format(date);
    } catch {
      // fallback ниже
    }
  }
  return new Intl.DateTimeFormat(dateLocale(), options).format(date);
}

export function formatDayLabel(value: string | Date | null | undefined): string {
  const date = toDate(value);
  if (!date) return '—';
  return new Intl.DateTimeFormat(dateLocale(), { day: '2-digit', month: 'short' }).format(date);
}

export function formatRelative(value: string | Date | null | undefined, base: Date = new Date()): string {
  const date = toDate(value);
  if (!date) return '—';
  const diffMs = date.getTime() - base.getTime();
  const past = diffMs <= 0;
  const abs = Math.abs(diffMs);
  const minute = 60_000;
  const hour = 60 * minute;
  const day = 24 * hour;

  if (abs < minute) return 'только что';

  let amount: number;
  let unitPlural: [string, string, string];
  if (abs < hour) {
    amount = Math.round(abs / minute);
    unitPlural = ['минуту', 'минуты', 'минут'];
  } else if (abs < day) {
    amount = Math.round(abs / hour);
    unitPlural = ['час', 'часа', 'часов'];
  } else if (abs < 7 * day) {
    amount = Math.round(abs / day);
    unitPlural = ['день', 'дня', 'дней'];
  } else {
    return formatDate(date);
  }

  const word = pluralRu(amount, unitPlural);
  return past ? `${amount} ${word} назад` : `через ${amount} ${word}`;
}

export function formatNumber(value: number | null | undefined, fractionDigits = 0): string {
  if (value === null || value === undefined || Number.isNaN(value)) return '—';
  return new Intl.NumberFormat(dateLocale(), {
    minimumFractionDigits: fractionDigits,
    maximumFractionDigits: fractionDigits,
  }).format(value);
}

export function formatMoney(
  amount: number | null | undefined,
  currency: string = 'RUB',
  fractionDigits?: number,
): string {
  if (amount === null || amount === undefined || Number.isNaN(amount)) return '—';
  const digits = fractionDigits ?? (Number.isInteger(amount) ? 0 : 2);
  try {
    return new Intl.NumberFormat(dateLocale(), {
      style: 'currency',
      currency,
      minimumFractionDigits: digits,
      maximumFractionDigits: digits,
    }).format(amount);
  } catch {
    return `${formatNumber(amount, digits)} ${currency}`;
  }
}

export function formatPercent(rate: number | null | undefined, fractionDigits = 0): string {
  if (rate === null || rate === undefined || Number.isNaN(rate)) return '—';
  return `${formatNumber(rate * 100, fractionDigits)}%`;
}

export function formatDuration(minutes: number | null | undefined): string {
  if (minutes === null || minutes === undefined || Number.isNaN(minutes) || minutes <= 0) return '—';
  const hours = Math.floor(minutes / 60);
  const rest = minutes % 60;
  if (hours === 0) return `${rest} мин`;
  if (rest === 0) return `${hours} ч`;
  return `${hours} ч ${rest} мин`;
}

export function formatDateRange(
  from: string | Date | null | undefined,
  to: string | Date | null | undefined,
): string {
  return `${formatDate(from)} — ${formatDate(to)}`;
}

/** Русские формы множественного числа: pluralRu(2, ['игра','игры','игр']) === 'игры'. */
export function pluralRu(count: number, forms: [string, string, string]): string {
  const abs = Math.abs(count) % 100;
  const lastDigit = abs % 10;
  if (abs > 10 && abs < 20) return forms[2];
  if (lastDigit === 1) return forms[0];
  if (lastDigit >= 2 && lastDigit <= 4) return forms[1];
  return forms[2];
}

/** «12 игр» — число с правильной формой слова. */
export function formatCount(count: number, forms: [string, string, string]): string {
  return `${formatNumber(count)} ${pluralRu(count, forms)}`;
}

/** ISO-дата для input[type=date] (YYYY-MM-DD). */
export function toDateInputValue(value: string | Date | null | undefined): string {
  const date = toDate(value);
  if (!date) return '';
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

/** Текущая дата (YYYY-MM-DD) со сдвигом в днях — для быстрых периодов статистики. */
export function isoDateOffset(days: number, base: Date = new Date()): string {
  const date = new Date(base);
  date.setDate(date.getDate() + days);
  return toDateInputValue(date);
}

/** Инициалы для аватара: «Иван Петров» → «ИП». */
export function initials(firstName?: string | null, lastName?: string | null): string {
  const first = (firstName ?? '').trim();
  const last = (lastName ?? '').trim();
  const value = `${first.charAt(0)}${last.charAt(0)}`.toUpperCase();
  return value || '??';
}

/** Безопасное склонение слова «год/года/лет» и т.п. */
export function pluralizeYears(value: number): string {
  return `${value} ${pluralRu(value, ['год', 'года', 'лет'])}`;
}
