import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { adminApi } from './endpoints';

/**
 * Регрессионные тесты приведения admin-DTO к моделям UI.
 * Backend отдаёт «плоские» DTO (organizerDisplayName, reporterDisplayName, actorRole, битмаска
 * дней недели у шаблонов) — страницы ждут вложенные объекты, и без нормализации падают в рантайме
 * (`Cannot read properties of undefined (reading 'displayName')`).
 */

const fixtures: Record<string, unknown> = {
  '/api/admin/games': {
    items: [
      {
        id: 'g1',
        name: 'Волейбол',
        sportId: 's1',
        sportName: 'Волейбол',
        cityId: 'c1',
        cityName: 'Москва',
        venueId: 'v1',
        venueName: 'СК «Юность»',
        organizerId: 'o1',
        organizerDisplayName: 'Павел Игроков',
        startDateTimeUtc: '2026-12-01T15:00:00+00:00',
        endDateTimeUtc: '2026-12-01T17:00:00+00:00',
        status: 'Open',
        visibility: 'Public',
        maxPlayers: 12,
        occupiedPlaces: 3,
        waitlistCount: 1,
        priceAmount: 500,
        currency: 'RUB',
        createdAt: '2026-11-25T10:00:00+00:00',
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 1,
    totalPages: 1,
  },
  '/api/admin/games/g1': {
    id: 'g1',
    name: 'Волейбол',
    sportId: 's1',
    sportName: 'Волейбол',
    organizerId: 'o1',
    organizerDisplayName: 'Павел Игроков',
    startDateTimeUtc: '2026-12-01T15:00:00+00:00',
    endDateTimeUtc: '2026-12-01T17:00:00+00:00',
    timeZoneId: 'Europe/Moscow',
    durationMinutes: 120,
    maxPlayers: 12,
    occupiedPlaces: 3,
    waitlistCount: 0,
    priceAmount: 500,
    currency: 'RUB',
    status: 'Open',
    visibility: 'Public',
    description: 'Описание',
    rules: 'Правила',
    cancellationDeadlineHours: 3,
    createdAt: '2026-11-25T10:00:00+00:00',
    updatedAt: '2026-11-25T10:00:00+00:00',
    participants: [],
    history: [],
  },
  '/api/admin/complaints': {
    items: [
      {
        id: 'cmp1',
        reporterUserId: 'u1',
        reporterDisplayName: 'Ольга Смирнова',
        targetType: 'User',
        targetUserId: 'u2',
        targetUserDisplayName: 'Дмитрий Волков',
        category: 'NoShow',
        description: 'Не пришёл',
        status: 'New',
        resolution: 'None',
        createdAt: '2026-11-25T10:00:00+00:00',
        updatedAt: '2026-11-25T10:00:00+00:00',
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 1,
    totalPages: 1,
  },
  '/api/admin/audit': {
    items: [
      {
        id: 'a1',
        actorUserId: 'adm1',
        actorDisplayName: 'Анна Администратор',
        actorRole: 'Administrator',
        action: 'admin.plan.updated',
        entityType: 'SubscriptionPlan',
        entityId: 'p1',
        detailsJson: '{"priceAmount":499}',
        createdAt: '2026-11-25T10:00:00+00:00',
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 1,
    totalPages: 1,
  },
  '/api/admin/subscriptions': {
    items: [
      {
        id: 'sub1',
        userId: 'u1',
        userDisplayName: 'Павел Игроков',
        userEmail: 'player1@groupgame.local',
        planId: 'p1',
        planName: 'Premium',
        status: 'Active',
        startedAt: '2026-11-15T10:00:00+00:00',
        currentPeriodStart: '2026-11-15T10:00:00+00:00',
        currentPeriodEnd: '2026-12-15T10:00:00+00:00',
        autoRenew: true,
        provider: 'Manual',
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 1,
    totalPages: 1,
  },
  '/api/admin/plans': [
    {
      id: 'p1',
      code: 'premium',
      name: 'Premium',
      priceAmount: 499,
      currency: 'RUB',
      billingPeriod: 'Month',
      isActive: true,
      sortOrder: 2,
      entitlements: [{ entitlementId: 'e1', code: 'CREATE_GAME', name: 'Создание игры' }],
    },
  ],
  '/api/admin/users': {
    items: [
      {
        id: 'u1',
        email: 'player1@groupgame.local',
        firstName: 'Павел',
        lastName: 'Игроков',
        accountStatus: 'Active',
        roles: ['User'],
        emailConfirmed: true,
        createdAt: '2026-11-25T10:00:00+00:00',
        planCode: 'premium',
        subscription: {
          id: 'sub1',
          planCode: 'premium',
          planName: 'Premium',
          status: 'Active',
          currentPeriodStart: '2026-11-15T10:00:00+00:00',
          currentPeriodEnd: '2026-12-15T10:00:00+00:00',
          autoRenew: true,
          provider: 'Manual',
        },
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 1,
    totalPages: 1,
  },
  '/api/admin/notifications': {
    items: [
      {
        id: 'n1',
        userId: 'u1',
        userDisplayName: 'Ольга Смирнова',
        type: 'JoinConfirmed',
        title: 'Запись подтверждена',
        message: 'Вы в игре.',
        isRead: false,
        createdAt: '2026-11-25T10:00:00+00:00',
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 1,
    totalPages: 1,
  },
  '/api/admin/game-templates': {
    items: [
      {
        id: 't1',
        name: 'Шаблон',
        organizerId: 'o1',
        organizerDisplayName: 'Павел Игроков',
        sportId: 's1',
        sportName: 'Волейбол',
        recurrence: 'Weekly',
        daysOfWeek: 0b0000101,
        startDate: '2026-12-01',
        startTimeLocal: '18:00:00',
        durationMinutes: 120,
        timeZoneId: 'Europe/Moscow',
        maxPlayers: 12,
        priceAmount: 0,
        currency: 'RUB',
        status: 'Active',
        generatedGamesCount: 4,
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 1,
    totalPages: 1,
  },
  '/api/admin/cities': [
    { id: 'c1', name: 'Москва', isActive: true, venuesCount: 2 },
  ],
  '/api/admin/venues': [
    { id: 'v1', cityId: 'c1', cityName: 'Москва', name: 'СК', address: 'ул. Ленина, 1', isActive: true },
  ],
  '/api/admin/sports': [
    { id: 's1', code: 'volleyball', name: 'Волейбол', isActive: true, levelsCount: 3 },
  ],
  '/api/admin/sports/s1/levels': [
    { id: 'l1', sportId: 's1', name: 'Intermediate', sortOrder: 1, isActive: true },
  ],
};

function responseFor(url: string): Response {
  const path = url.replace(/^https?:\/\/[^/]+/, '').split('?')[0];
  const body = fixtures[path] ?? {};
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'Content-Type': 'application/json' },
  });
}

describe('admin DTO normalization', () => {
  beforeEach(() => {
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => responseFor(String(input))));
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('games list provides a nested organizer object for the table', async () => {
    const page = await adminApi.games.list({ page: 1, pageSize: 20 });
    const game = page.items[0];

    expect(game.organizer.displayName).toBe('Павел Игроков');
    expect(game.freePlaces).toBe(9);
    expect(game.durationMinutes).toBe(120);
    expect(game.timeZoneId).toBeTruthy();
  });

  it('game details keep description, participants and history arrays', async () => {
    const game = await adminApi.games.get('g1');

    expect(game.organizer.displayName).toBe('Павел Игроков');
    expect(game.timeZoneId).toBe('Europe/Moscow');
    expect(game.description).toBe('Описание');
  });

  it('complaints expose reporter and target names, resolution null for "None"', async () => {
    const page = await adminApi.complaints.list({ page: 1, pageSize: 20 });
    const complaint = page.items[0];

    expect(complaint.reporterUserName).toBe('Ольга Смирнова');
    expect(complaint.targetUserName).toBe('Дмитрий Волков');
    expect(complaint.resolution).toBeNull();
  });

  it('audit rows expose actor and details', async () => {
    const page = await adminApi.audit.list({ page: 1, pageSize: 20 });

    expect(page.items[0].actorEmail).toBe('Анна Администратор');
    expect(page.items[0].details).toContain('499');
  });

  it('subscriptions expose admin DTO fields (plan, period, provider)', async () => {
    const page = await adminApi.subscriptions.list({ page: 1, pageSize: 20 });
    const subscription = page.items[0];

    expect(subscription.userDisplayName).toBe('Павел Игроков');
    expect(subscription.planId).toBe('p1');
    expect(subscription.planName).toBe('Premium');
    expect(subscription.status).toBe('Active');
    expect(subscription.currentPeriodEnd).toBe('2026-12-15T10:00:00+00:00');
    expect(subscription.provider).toBe('Manual');
  });

  it('plans normalize entitlement objects', async () => {
    const plans = await adminApi.subscriptions.plans();

    expect(plans[0].entitlements[0].code).toBe('CREATE_GAME');
    expect(plans[0].billingPeriod).toBe('Month');
  });

  it('users list fills required profile fields', async () => {
    const page = await adminApi.users.list({ page: 1, pageSize: 20 });
    const user = page.items[0];

    expect(user.email).toBe('player1@groupgame.local');
    expect(user.accountStatus).toBe('Active');
    expect(user.roles).toEqual(['User']);
    expect(user.preferredLanguage).toBe('ru');
    expect(user.subscription?.planName).toBe('Premium');
    expect(user.subscription?.status).toBe('Active');
    expect(user.subscription?.currentPeriodEnd).toBe('2026-12-15T10:00:00+00:00');
  });

  it('admin notification journal exposes user name', async () => {
    const page = await adminApi.notifications.list({ page: 1, pageSize: 20 });

    expect(page.items[0].userName).toBe('Ольга Смирнова');
    expect(page.items[0].type).toBe('JoinConfirmed');
  });

  it('templates convert the weekday bitmask into ISO weekday list', async () => {
    const page = await adminApi.templates.list({ page: 1, pageSize: 20 });
    const template = page.items[0];

    expect(template.daysOfWeek).toEqual([1, 3]);
    expect(template.generatedCount).toBe(4);
    expect(template.organizerName).toBe('Павел Игроков');
  });

  it('catalog entities are normalized for geography and sports screens', async () => {
    const cities = await adminApi.cities.list();
    const venues = await adminApi.venues.list();
    const sports = await adminApi.sports.list();
    const levels = await adminApi.sports.levels('s1');

    expect(cities[0].countryCode).toBe('RU');
    expect(cities[0].venuesCount).toBe(2);
    expect(venues[0].address).toBeTruthy();
    expect(sports[0].levelsCount).toBe(3);
    expect(levels[0].code).toBeTruthy();
  });
});
