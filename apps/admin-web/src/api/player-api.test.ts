import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { playerApi } from './endpoints';

/**
 * Регрессионные тесты API кабинета игрока: каталог, мои игры, запись/отмена,
 * настройки уведомлений и подписка используют реальные формы ответов backend.
 */

const fixtures: Record<string, unknown> = {
  '/api/games': {
    items: [
      {
        id: 'g1',
        name: 'Волейбол на закате',
        sportName: 'Волейбол',
        status: 'Open',
        maxPlayers: 12,
        occupiedPlaces: 3,
        freePlaces: 9,
        waitlistCount: 1,
        priceAmount: 500,
        currency: 'RUB',
        startDateTimeUtc: '2026-12-01T15:00:00+00:00',
        timeZoneId: 'Europe/Moscow',
        myParticipation: { status: 'Main' },
        canJoin: true,
      },
    ],
    page: 1,
    pageSize: 9,
    totalCount: 1,
    totalPages: 1,
  },
  '/api/users/me/games': {
    items: [
      {
        id: 'g1',
        name: 'Волейбол',
        sportName: 'Волейбол',
        cityName: 'Москва',
        venueName: 'СК «Юность»',
        startDateTimeUtc: '2026-12-01T15:00:00+00:00',
        endDateTimeUtc: '2026-12-01T17:00:00+00:00',
        status: 'Full',
        role: 'player',
        myParticipantStatus: 'Main',
        maxPlayers: 4,
        occupiedPlaces: 4,
        waitlistCount: 2,
        freePlaces: 0,
        priceAmount: 0,
        currency: 'RUB',
      },
    ],
    page: 1,
    pageSize: 10,
    totalCount: 1,
    totalPages: 1,
  },
  '/api/games/g1/join': {
    gameId: 'g1',
    userId: 'u1',
    status: 'Main',
    joinedAt: '2026-11-25T10:00:00+00:00',
    occupiedPlaces: 4,
    waitlistCount: 0,
    freePlaces: 8,
    gameStatus: 'Open',
    promotedFromWaitlist: false,
  },
  '/api/notification-preferences': {
    pushEnabled: false,
    emailEnabled: true,
    perType: { GameCancelled: { push: false, email: false, inApp: true } },
  },
  '/api/subscriptions/checkout': {
    id: 'sub-pending',
    planCode: 'premium',
    planName: 'Premium',
    status: 'Pending',
    startedAt: '2026-11-26T10:00:00+00:00',
    currentPeriodStart: '2026-11-26T10:00:00+00:00',
    currentPeriodEnd: '2026-12-26T10:00:00+00:00',
    autoRenew: true,
    cancelledAt: null,
    provider: 'Simulated',
    entitlements: [],
  },
  '/api/subscriptions/sub-pending/simulate-payment': {
    id: 'sub-pending',
    planCode: 'premium',
    planName: 'Premium',
    status: 'PendingApproval',
    startedAt: '2026-11-26T10:00:00+00:00',
    currentPeriodStart: '2026-11-26T10:00:00+00:00',
    currentPeriodEnd: '2026-12-26T10:00:00+00:00',
    autoRenew: true,
    cancelledAt: null,
    provider: 'Simulated',
    entitlements: [],
  },
  '/api/subscriptions/me': {
    subscription: {
      id: 'sub-1',
      planCode: 'premium',
      planName: 'Premium',
      status: 'Active',
      startedAt: '2026-11-15T10:00:00+00:00',
      currentPeriodStart: '2026-11-15T10:00:00+00:00',
      currentPeriodEnd: '2026-12-15T10:00:00+00:00',
      autoRenew: true,
      provider: 'Manual',
      entitlements: [{ code: 'CREATE_GAME', name: 'Создание игры', usedCount: 0 }],
    },
    entitlements: [{ code: 'CREATE_GAME', name: 'Создание игры', usedCount: 0 }],
  },
  '/api/subscriptions/plans': [
    {
      id: 'p-free',
      code: 'free',
      name: 'Free',
      priceAmount: 0,
      currency: 'RUB',
      billingPeriod: 'Month',
      isActive: true,
      entitlements: [],
    },
  ],
  '/api/games/g1/ratings': [
    {
      id: 'r1',
      gameId: 'g1',
      fromUserId: 'u2',
      fromDisplayName: 'Ольга Смирнова',
      toUserId: 'u1',
      toDisplayName: 'Павел Игроков',
      score: 5,
      comment: 'Отличная игра!',
      createdAt: '2026-11-22T13:00:00+00:00',
    },
  ],
  '/api/users/me/attendance-summary': {
    played: 3,
    attended: 2,
    noShow: 1,
    excused: 0,
    attendanceRate: 0.67,
  },
};

function responseFor(url: string): Response {
  const path = url.replace(/^https?:\/\/[^/]+/, '').split('?')[0];
  const body = fixtures[path] ?? {};
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'Content-Type': 'application/json' },
  });
}

describe('player API', () => {
  let fetchMock: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    fetchMock = vi.fn(async (input: RequestInfo | URL) => responseFor(String(input)));
    vi.stubGlobal('fetch', fetchMock);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('loads the game catalog with server-side pagination', async () => {
    const page = await playerApi.catalog({ page: 1, pageSize: 9, sort: 'startAt' });

    expect(page.totalCount).toBe(1);
    expect(page.items[0].name).toBe('Волейбол на закате');
    expect(page.items[0].myParticipation?.status).toBe('Main');
    const url = String(fetchMock.mock.calls[0][0]);
    expect(url).toContain('/api/games?');
    expect(url).toContain('pageSize=9');
  });

  it('maps the my-games list including the participant role', async () => {
    const page = await playerApi.myGames({ scope: 'upcoming', pageSize: 10 });

    expect(page.items[0].role).toBe('player');
    expect(page.items[0].myParticipantStatus).toBe('Main');
    expect(page.items[0].freePlaces).toBe(0);
  });

  it('joins a game and returns the participation result', async () => {
    const result = await playerApi.join('g1');

    expect(result.status).toBe('Main');
    expect(result.occupiedPlaces).toBe(4);
    expect(result.promotedFromWaitlist).toBe(false);
    const init = fetchMock.mock.calls[0][1] as RequestInit;
    expect(init.method).toBe('POST');
  });

  it('normalizes notification preferences (PascalCase type keys)', async () => {
    const preferences = await playerApi.preferences.get();

    expect(preferences.pushEnabled).toBe(false);
    expect(preferences.perType.GameCancelled).toEqual({ push: false, email: false, inApp: true });
  });

  it('normalizes the current subscription and entitlements', async () => {
    const subscription = await playerApi.subscriptions.me();

    expect(subscription.subscription?.planCode).toBe('premium');
    expect(subscription.entitlements[0].code).toBe('CREATE_GAME');
  });

  it('creates a Pending subscription on checkout and passes the plan code', async () => {
    const subscription = await playerApi.subscriptions.checkout('premium', true);

    expect(subscription.id).toBe('sub-pending');
    expect(subscription.status).toBe('Pending');
    expect(subscription.provider).toBe('Simulated');
    expect(subscription.entitlements).toEqual([]);
    const [url, init] = fetchMock.mock.calls[0] as [RequestInfo | URL, RequestInit];
    expect(String(url)).toBe('/api/subscriptions/checkout');
    expect(init.method).toBe('POST');
    expect(JSON.parse(String(init.body))).toEqual({
      planCode: 'premium',
      acceptOrganizerAgreement: true,
    });
  });

  it('simulates payment and returns PendingApproval with paid state', async () => {
    const subscription = await playerApi.subscriptions.simulatePayment('sub-pending');

    expect(subscription.status).toBe('PendingApproval');
    expect(subscription.provider).toBe('Simulated');
    const [url, init] = fetchMock.mock.calls[0] as [RequestInfo | URL, RequestInit];
    expect(String(url)).toBe('/api/subscriptions/sub-pending/simulate-payment');
    expect(init.method).toBe('POST');
  });

  it('normalizes ratings and attendance summary', async () => {
    const ratings = await playerApi.ratings('g1');
    const summary = await playerApi.attendanceSummary();

    expect(ratings[0].fromDisplayName).toBe('Ольга Смирнова');
    expect(ratings[0].score).toBe(5);
    expect(summary.attendanceRate).toBeCloseTo(0.67);
  });
});
