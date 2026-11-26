import {
  formatDateFull,
  formatDuration,
  formatGameWhen,
  formatMoney,
  formatPercent,
  formatRating,
  formatRelativeTime,
  formatTime,
  getDeviceTimeZone,
  getTimeZoneOffsetMs,
  getZonedParts,
  hoursUntil,
  isPast,
  startOfLocalDayUtc,
  endOfLocalDayUtc,
  toDateKey,
  utcIsoFromLocal,
  zonedTimeToUtc,
} from '@/lib/datetime';

const MSK = 'Europe/Moscow';
const TOKYO = 'Asia/Tokyo';
const BERLIN = 'Europe/Berlin';

describe('форматирование времени в часовом поясе устройства (UTC -> IANA)', () => {
  it('переводит UTC-инстант в локальное время выбранного пояса', () => {
    const instant = new Date('2026-11-25T15:00:00Z');
    expect(formatTime(instant, MSK)).toBe('18:00');
    expect(formatTime(instant, TOKYO)).toBe('00:00');
    expect(formatTime(instant, 'UTC')).toBe('15:00');
  });

  it('учитывает переход через полночь при смене пояса', () => {
    const instant = new Date('2026-11-25T15:00:00Z');
    expect(toDateKey(instant, MSK)).toBe('2026-11-25');
    expect(toDateKey(instant, TOKYO)).toBe('2026-11-26');
    const parts = getZonedParts(instant, TOKYO);
    expect(parts.day).toBe(26);
    expect(parts.hour).toBe(0);
  });

  it('корректно форматирует «Сегодня»/«Завтра» относительно now', () => {
    const start = '2026-11-25T15:00:00Z';
    const end = '2026-11-25T17:00:00Z';
    expect(
      formatGameWhen(start, end, {
        timeZone: MSK,
        now: new Date('2026-11-24T10:00:00Z'),
      }),
    ).toBe('Завтра, 18:00–20:00');
    expect(
      formatGameWhen(start, end, {
        timeZone: MSK,
        now: new Date('2026-11-25T10:00:00Z'),
      }),
    ).toBe('Сегодня, 18:00–20:00');
  });

  it('показывает дату и день недели для дальних игр', () => {
    expect(
      formatGameWhen('2026-11-25T15:00:00Z', '2026-11-25T17:00:00Z', {
        timeZone: TOKYO,
        now: new Date('2026-11-24T10:00:00Z'),
      }),
    ).toBe('26 ноября, чт, 00:00–02:00');
  });

  it('корректно обрабатывает DST при переводе локальных суток в UTC', () => {
    expect(startOfLocalDayUtc('2026-03-29', BERLIN)?.toISOString()).toBe(
      '2026-03-28T23:00:00.000Z',
    );
    expect(startOfLocalDayUtc('2026-10-25', BERLIN)?.toISOString()).toBe(
      '2026-10-24T22:00:00.000Z',
    );
    expect(getTimeZoneOffsetMs(new Date('2026-07-01T00:00:00Z'), BERLIN)).toBe(2 * 3_600_000);
    expect(getTimeZoneOffsetMs(new Date('2026-01-15T00:00:00Z'), BERLIN)).toBe(1 * 3_600_000);
  });

  it('собирает UTC-инстант из локальных даты и времени', () => {
    expect(utcIsoFromLocal('2026-11-25', '18:00', MSK)).toBe('2026-11-25T15:00:00.000Z');
    expect(zonedTimeToUtc('2026-11-25', '18:00', MSK)?.toISOString()).toBe(
      '2026-11-25T15:00:00.000Z',
    );
    expect(endOfLocalDayUtc('2026-11-25', MSK)?.toISOString()).toBe('2026-11-25T20:59:59.999Z');
  });

  it('fallback на устройство, если пояс не передан', () => {
    expect(typeof getDeviceTimeZone()).toBe('string');
    expect(getDeviceTimeZone().length).toBeGreaterThan(0);
  });
});

describe('человекочитаемые форматы', () => {
  it('форматирует длительность', () => {
    expect(formatDuration(120)).toBe('2 ч');
    expect(formatDuration(90)).toBe('1 ч 30 мин');
    expect(formatDuration(45)).toBe('45 мин');
    expect(formatDuration(0)).toBe('0 мин');
  });

  it('форматирует деньги и бесплатные игры', () => {
    expect(formatMoney(500)).toBe('500 ₽');
    expect(formatMoney(0)).toBe('Бесплатно');
    expect(formatMoney(1250.5)).toBe('1 250,50 ₽');
    expect(formatMoney(10, 'USD')).toBe('10 $');
  });

  it('форматирует рейтинг и проценты', () => {
    expect(formatRating(4.75)).toBe('4,8');
    expect(formatRating(null)).toBe('—');
    expect(formatPercent(0.856)).toBe('86%');
  });

  it('форматирует относительное время', () => {
    const now = new Date('2026-11-25T12:00:00Z');
    expect(formatRelativeTime(new Date('2026-11-25T11:55:00Z'), now)).toBe('5 мин назад');
    expect(formatRelativeTime(new Date('2026-11-25T09:00:00Z'), now)).toBe('3 ч назад');
    expect(formatRelativeTime(new Date('2026-11-23T12:00:00Z'), now)).toBe('2 дн назад');
    expect(formatRelativeTime(new Date('2026-11-25T11:59:40Z'), now)).toBe('только что');
  });

  it('считает часы до начала и завершённость', () => {
    const now = new Date('2026-11-25T12:00:00Z');
    expect(hoursUntil('2026-11-25T15:00:00Z', now)).toBe(3);
    expect(hoursUntil('2026-11-25T09:00:00Z', now)).toBe(-3);
    expect(isPast('2026-11-25T09:00:00Z', now)).toBe(true);
    expect(isPast('2026-11-25T15:00:00Z', now)).toBe(false);
    expect(formatDateFull(new Date('2026-11-25T15:00:00Z'), MSK)).toBe('25 ноября 2026');
  });
});
