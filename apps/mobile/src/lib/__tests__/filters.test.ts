import {
  buildGamesQuery,
  countActiveFilters,
  createDefaultFilters,
  deserializeFilters,
  getQuickDateRange,
  hasActiveFilters,
  isValidDateKey,
  isValidTimeValue,
  serializeFilters,
} from '@/lib/filters';

describe('filter defaults', () => {
  it('starts with no active filters', () => {
    const filters = createDefaultFilters();

    expect(countActiveFilters(filters)).toBe(0);
    expect(hasActiveFilters(filters)).toBe(false);
    expect(filters.sort).toBeTruthy();
  });

  it('counts every meaningful filter', () => {
    const filters = {
      ...createDefaultFilters(),
      query: 'волейбол',
      sportId: 'sport-1',
      freeOnly: true,
      dateFrom: '2026-11-25',
    };

    expect(countActiveFilters(filters)).toBe(4);
    expect(hasActiveFilters(filters)).toBe(true);
  });
});

describe('value validation helpers', () => {
  it('accepts only ISO date keys', () => {
    expect(isValidDateKey('2026-11-25')).toBe(true);
    expect(isValidDateKey('25.11.2026')).toBe(false);
    expect(isValidDateKey('')).toBe(false);
  });

  it('accepts only HH:mm time values', () => {
    expect(isValidTimeValue('18:30')).toBe(true);
    expect(isValidTimeValue('09:05')).toBe(true);
    expect(isValidTimeValue('9:5')).toBe(false);
    expect(isValidTimeValue('25:00')).toBe(false);
  });
});

describe('query builders', () => {
  it('builds a paged query with filters and converts local dates to UTC', () => {
    const filters = {
      ...createDefaultFilters(),
      query: '  волейбол  ',
      sportId: 'sport-1',
      dateFrom: '2026-11-25',
      timeFrom: '18:00',
      freeOnly: true,
      maxPrice: '700',
    };

    const query = buildGamesQuery(filters, 2, 10, 'Europe/Moscow');

    expect(query.page).toBe('2');
    expect(query.pageSize).toBe('10');
    expect(query.search).toBe('волейбол');
    expect(query.sportId).toBe('sport-1');
    expect(query.timeFrom).toBe('18:00');
    expect(query.freeOnly).toBe('true');
    expect(query.maxPrice).toBe('700');
    expect(query.dateFrom).toBe('2026-11-24T21:00:00.000Z');
    expect(query.dateTo).toBeUndefined();
    expect(query.sort).toBeTruthy();
  });

  it('omits empty optional parameters', () => {
    const query = buildGamesQuery(createDefaultFilters(), 1, 20, 'UTC');

    expect(query.search).toBeUndefined();
    expect(query.sportId).toBeUndefined();
    expect(query.freeOnly).toBeUndefined();
    expect(query.maxPrice).toBeUndefined();
    expect(query.dateFrom).toBeUndefined();
  });

  it('serialises and deserialises filters for route navigation', () => {
    const filters = {
      ...createDefaultFilters(),
      query: 'мяч',
      cityId: 'city-1',
      freeOnly: true,
      dateTo: '2026-12-01',
    };

    const params = serializeFilters(filters);
    expect(params.query).toBe('мяч');
    expect(params.cityId).toBe('city-1');
    expect(params.freeOnly).toBe('true');

    const restored = deserializeFilters(params);
    expect(restored.query).toBe('мяч');
    expect(restored.cityId).toBe('city-1');
    expect(restored.freeOnly).toBe(true);
    expect(restored.dateTo).toBe('2026-12-01');
  });

  it('parses array route params and ignores unknown values', () => {
    const restored = deserializeFilters({ query: ['мяч'], sportId: 'unknown-sort', sort: 'hacked' });

    expect(restored.query).toBe('мяч');
    expect(restored.sort).toBe(createDefaultFilters().sort);
  });
});

describe('quick date ranges', () => {
  const now = new Date('2026-11-25T09:00:00Z'); // среда, 12:00 МСК
  const timeZone = 'Europe/Moscow';

  it('returns the local today range', () => {
    expect(getQuickDateRange('today', now, timeZone))
      .toEqual({ dateFrom: '2026-11-25', dateTo: '2026-11-25' });
  });

  it('returns the upcoming weekend range (Saturday–Sunday)', () => {
    expect(getQuickDateRange('weekend', now, timeZone))
      .toEqual({ dateFrom: '2026-11-28', dateTo: '2026-11-29' });
  });

  it('uses the time zone when deciding which day is "today"', () => {
    // 23:30 UTC 25 ноября = 02:30 26 ноября по Москве
    const lateUtc = new Date('2026-11-25T23:30:00Z');
    expect(getQuickDateRange('today', lateUtc, timeZone).dateFrom).toBe('2026-11-26');
  });
});
