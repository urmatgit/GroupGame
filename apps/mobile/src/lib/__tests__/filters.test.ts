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

const MSK = 'Europe/Moscow';

describe('фильтры каталога игр', () => {
  it('по умолчанию отправляет только пагинацию и сортировку', () => {
    expect(buildGamesQuery(createDefaultFilters(), 1, 20, MSK)).toEqual({
      page: '1',
      pageSize: '20',
      sort: 'startAt',
    });
  });

  it('переводит локальные даты фильтра в UTC-инстанты', () => {
    const query = buildGamesQuery(
      { ...createDefaultFilters(), dateFrom: '2026-11-25', dateTo: '2026-11-25' },
      2,
      10,
      MSK,
    );
    expect(query.dateFrom).toBe('2026-11-24T21:00:00.000Z');
    expect(query.dateTo).toBe('2026-11-25T20:59:59.999Z');
    expect(query.page).toBe('2');
    expect(query.pageSize).toBe('10');
  });

  it('пробрасывает спортивные, ценовые и прочие фильтры', () => {
    const query = buildGamesQuery(
      {
        ...createDefaultFilters(),
        query: '  волей  ',
        sportId: 'sport-1',
        levelId: 'level-2',
        cityId: 'city-1',
        freeOnly: true,
        maxPrice: '1000',
        status: 'Open',
        timeFrom: '18:00',
        timeTo: '21:30',
        sort: 'popularity',
      },
      1,
      20,
      MSK,
    );
    expect(query.search).toBe('волей');
    expect(query.sportId).toBe('sport-1');
    expect(query.levelId).toBe('level-2');
    expect(query.cityId).toBe('city-1');
    expect(query.freeOnly).toBe('true');
    expect(query.maxPrice).toBe('1000');
    expect(query.status).toBe('Open');
    expect(query.timeFrom).toBe('18:00');
    expect(query.timeTo).toBe('21:30');
    expect(query.sort).toBe('popularity');
  });

  it('игнорирует некорректные значения цены, дат и времени', () => {
    const query = buildGamesQuery(
      {
        ...createDefaultFilters(),
        maxPrice: 'abc',
        dateFrom: '25.11.2026',
        dateTo: 'не дата',
        timeFrom: '25:00',
        timeTo: '99:99',
      },
      1,
      20,
      MSK,
    );
    expect(query.maxPrice).toBeUndefined();
    expect(query.dateFrom).toBeUndefined();
    expect(query.dateTo).toBeUndefined();
    expect(query.timeFrom).toBeUndefined();
    expect(query.timeTo).toBeUndefined();
  });

  it('считает количество активных фильтров', () => {
    expect(countActiveFilters(createDefaultFilters())).toBe(0);
    const filters = {
      ...createDefaultFilters(),
      query: 'игра',
      sportId: 'sport-1',
      freeOnly: true,
      maxPrice: '500',
      status: 'Open' as const,
    };
    expect(countActiveFilters(filters)).toBe(5);
    expect(hasActiveFilters(filters)).toBe(true);
    expect(hasActiveFilters(createDefaultFilters())).toBe(false);
  });

  it('сериализует и восстанавливает фильтры для навигации', () => {
    const filters = {
      ...createDefaultFilters(),
      query: 'волейбол',
      sportId: 'sport-1',
      dateFrom: '2026-11-25',
      freeOnly: true,
      sort: 'distance' as const,
    };
    const params = serializeFilters(filters);
    expect(params).toMatchObject({
      query: 'волейбол',
      sportId: 'sport-1',
      dateFrom: '2026-11-25',
      freeOnly: 'true',
      sort: 'distance',
    });
    expect(deserializeFilters(params)).toEqual(
      expect.objectContaining({
        query: 'волейбол',
        sportId: 'sport-1',
        dateFrom: '2026-11-25',
        freeOnly: true,
        sort: 'distance',
      }),
    );
    expect(deserializeFilters({ sportId: ['a', 'b'], freeOnly: 'false' })).toMatchObject({
      sportId: 'a',
      freeOnly: false,
    });
  });

  it('строит диапазон «Сегодня» и «Выходные»', () => {
    const now = new Date('2026-11-25T10:00:00Z');
    expect(getQuickDateRange('today', now, MSK)).toEqual({
      dateFrom: '2026-11-25',
      dateTo: '2026-11-25',
    });
    expect(getQuickDateRange('weekend', now, MSK)).toEqual({
      dateFrom: '2026-11-28',
      dateTo: '2026-11-29',
    });
  });

  it('валидирует формат даты и времени', () => {
    expect(isValidDateKey('2026-11-25')).toBe(true);
    expect(isValidDateKey('2026-13-40')).toBe(true);
    expect(isValidDateKey('25.11.2026')).toBe(false);
    expect(isValidDateKey(null)).toBe(false);
    expect(isValidTimeValue('18:00')).toBe(true);
    expect(isValidTimeValue('24:00')).toBe(false);
    expect(isValidTimeValue('18:5')).toBe(false);
  });
});
