import {
  addDaysToDateKey,
  endOfLocalDayUtc,
  formatDuration,
  formatMoney,
  formatPercent,
  formatRating,
  formatTime,
  parseDateKey,
  parseTime,
  startOfLocalDayUtc,
  utcIsoFromLocal,
  zonedTimeToUtc,
} from '@/lib/datetime';

/**
 * Local time <-> UTC conversion is the riskiest mobile logic (ТЗ §23: часовые пояса и переход
 * летнего/зимнего времени), so it is covered with fixed zones independent of the device.
 */
describe('datetime conversion', () => {
  it('converts Moscow local time to UTC (fixed offset +03:00)', () => {
    const date = zonedTimeToUtc('2026-11-25', '18:00', 'Europe/Moscow');

    expect(date).not.toBeNull();
    expect(date!.toISOString()).toBe('2026-11-25T15:00:00.000Z');
  });

  it('handles European summer time (+02:00) in July', () => {
    expect(utcIsoFromLocal('2026-07-01', '12:30', 'Europe/Berlin'))
      .toBe('2026-07-01T10:30:00.000Z');
  });

  it('handles European winter time (+01:00) in January', () => {
    expect(utcIsoFromLocal('2027-01-15', '12:30', 'Europe/Berlin'))
      .toBe('2027-01-15T11:30:00.000Z');
  });

  it('returns an empty string for malformed date or time input', () => {
    expect(utcIsoFromLocal('2026-13-45', '18:00', 'UTC')).toBe('');
    expect(utcIsoFromLocal('2026-11-25', '25:99', 'UTC')).toBe('');
  });

  it('builds local day boundaries as half-open UTC range', () => {
    const start = startOfLocalDayUtc('2026-11-25', 'Europe/Moscow');
    const end = endOfLocalDayUtc('2026-11-25', 'Europe/Moscow');

    expect(start!.toISOString()).toBe('2026-11-24T21:00:00.000Z');
    expect(end!.toISOString()).toBe('2026-11-25T20:59:59.999Z');
    expect(end!.getTime()).toBeGreaterThan(start!.getTime());
  });

  it('adds days across month and year boundaries', () => {
    expect(addDaysToDateKey('2026-12-31', 1)).toBe('2027-01-01');
    expect(addDaysToDateKey('2026-03-01', -1)).toBe('2026-02-28');
  });

  it('parses valid keys and rejects invalid ones', () => {
    expect(parseDateKey('2026-11-25')).not.toBeNull();
    expect(parseDateKey('25.11.2026')).toBeNull();
    expect(parseTime('18:45')).toEqual(expect.objectContaining({ hours: 18, minutes: 45 }));
    expect(parseTime('18-45')).toBeNull();
  });

  it('formats time in the requested zone, not the device zone', () => {
    const instant = new Date('2026-11-25T15:00:00.000Z');

    expect(formatTime(instant, 'Europe/Moscow')).toBe('18:00');
    expect(formatTime(instant, 'UTC')).toBe('15:00');
  });
});

describe('display formatting', () => {
  it('formats durations with hours and minutes', () => {
    for (const [minutes, expected] of [
      [90, '1 ч 30 мин'],
      [120, '2 ч'],
      [45, '45 мин'],
      [0, '0 мин'],
    ] as const) {
      expect(formatDuration(minutes)).toBe(expected);
    }
  });

  it('formats money in roubles and shows "free" for zero', () => {
    expect(formatMoney(500, 'RUB')).toBe('500 ₽');
    expect(formatMoney(1500, 'RUB')).toBe('1 500 ₽');
    expect(formatMoney(1250.5, 'RUB')).toBe('1 250,50 ₽');
    expect(formatMoney(0, 'RUB')).toBe('Бесплатно');
  });

  it('formats ratings and percentages', () => {
    expect(formatRating(4.85)).toBe('4,9');
    expect(formatRating(null)).toBe('—');
    expect(formatPercent(0.95)).toBe('95%');
    expect(formatPercent(95)).toBe('95%');
    expect(formatPercent(null)).toBe('0%');
  });
});
