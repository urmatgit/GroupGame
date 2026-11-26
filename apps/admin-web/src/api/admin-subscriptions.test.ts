import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { adminApi } from './endpoints';

/**
 * Контракт ручного управления подписками (backend §15, admin endpoints).
 * Проверяем URL/методы/тела запросов и приведение AdminSubscriptionDto к модели UI.
 */

interface Call {
  url: string;
  init: RequestInit;
}

const calls: Call[] = [];

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function subscription(overrides: Record<string, unknown> = {}): Record<string, unknown> {
  return {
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
    cancelledAt: null,
    autoRenew: true,
    provider: 'Simulated',
    externalId: 'ext-1',
    createdAt: '2026-11-15T10:00:00+00:00',
    paidAt: null,
    confirmedAt: null,
    confirmedByUserId: null,
    ...overrides,
  };
}

function respond(url: string, init: RequestInit): Response {
  const method = (init.method ?? 'GET').toUpperCase();
  const path = url.replace(/^https?:\/\/[^/]+/, '').split('?')[0];

  if (path === '/api/admin/subscriptions' && method === 'GET') {
    return jsonResponse({
      items: [subscription()],
      page: 2,
      pageSize: 10,
      totalCount: 1,
      totalPages: 1,
    });
  }
  if (path.startsWith('/api/admin/subscriptions/users/') && method === 'GET') {
    return jsonResponse([subscription(), subscription({ id: 'sub2', status: 'Suspended' })]);
  }
  if (path === '/api/admin/subscriptions/activate' && method === 'POST') {
    return jsonResponse(subscription({ id: 'sub-new', status: 'Active', provider: 'Manual' }));
  }
  if (/^\/api\/admin\/subscriptions\/[^/]+\/pause$/.test(path) && method === 'POST') {
    return jsonResponse(subscription({ status: 'Suspended' }));
  }
  if (/^\/api\/admin\/subscriptions\/[^/]+\/resume$/.test(path) && method === 'POST') {
    return jsonResponse(subscription({ status: 'Active' }));
  }
  if (/^\/api\/admin\/subscriptions\/[^/]+\/confirm-payment$/.test(path) && method === 'POST') {
    return jsonResponse(
      subscription({
        status: 'Active',
        paidAt: '2026-11-26T10:00:00+00:00',
        confirmedAt: '2026-11-26T10:05:00+00:00',
        confirmedByUserId: 'admin-1',
      }),
    );
  }
  if (/^\/api\/admin\/subscriptions\/[^/]+\/reject-payment$/.test(path) && method === 'POST') {
    return jsonResponse(
      subscription({
        status: 'Cancelled',
        paidAt: '2026-11-26T10:00:00+00:00',
        cancelledAt: '2026-11-26T10:06:00+00:00',
      }),
    );
  }
  if (/^\/api\/admin\/subscriptions\/[^/]+$/.test(path) && method === 'DELETE') {
    return new Response(null, { status: 204 });
  }
  return jsonResponse({ title: 'NOT_FOUND', detail: `unexpected ${method} ${path}` }, 404);
}

describe('admin subscriptions API', () => {
  beforeEach(() => {
    calls.length = 0;
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = String(input);
        const requestInit = init ?? {};
        calls.push({ url, init: requestInit });
        return respond(url, requestInit);
      }),
    );
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('передаёт фильтры списка и нормализует AdminSubscriptionDto', async () => {
    const page = await adminApi.subscriptions.list({
      page: 2,
      pageSize: 10,
      status: 'Active',
      planId: 'p1',
      userId: 'u1',
    });

    expect(calls[0]?.url).toBe(
      '/api/admin/subscriptions?page=2&pageSize=10&status=Active&planId=p1&userId=u1',
    );
    const item = page.items[0];
    expect(item.userDisplayName).toBe('Павел Игроков');
    expect(item.planId).toBe('p1');
    expect(item.status).toBe('Active');
    expect(item.provider).toBe('Simulated');
    expect(item.currentPeriodEnd).toBe('2026-12-15T10:00:00+00:00');
  });

  it('загружает все подписки пользователя (getForUser)', async () => {
    const result = await adminApi.subscriptions.getForUser('u1');

    expect(calls[0]?.url).toBe('/api/admin/subscriptions/users/u1');
    expect(result).toHaveLength(2);
    expect(result[1]?.status).toBe('Suspended');
  });

  it('активирует подписку с телом userId/planCode/durationMonths/reason', async () => {
    const created = await adminApi.subscriptions.activate({
      userId: 'u1',
      planCode: 'premium',
      durationMonths: 2,
      reason: 'ручная оплата',
    });

    expect(created.status).toBe('Active');
    expect(created.provider).toBe('Manual');

    const call = calls[0];
    expect(call?.init.method).toBe('POST');
    const body = JSON.parse(String(call?.init.body)) as Record<string, unknown>;
    expect(body).toEqual({
      userId: 'u1',
      planCode: 'premium',
      durationMonths: 2,
      reason: 'ручная оплата',
    });
  });

  it('приостанавливает с причиной и возобновляет подписку', async () => {
    const paused = await adminApi.subscriptions.pause('sub1', { reason: 'обращение в поддержку' });
    expect(paused.status).toBe('Suspended');
    const pauseCall = calls[0];
    expect(pauseCall?.url).toBe('/api/admin/subscriptions/sub1/pause');
    expect(pauseCall?.init.method).toBe('POST');
    expect(JSON.parse(String(pauseCall?.init.body))).toEqual({ reason: 'обращение в поддержку' });

    const resumed = await adminApi.subscriptions.resume('sub1');
    expect(resumed.status).toBe('Active');
    expect(calls[1]?.url).toBe('/api/admin/subscriptions/sub1/resume');
    expect(calls[1]?.init.method).toBe('POST');
  });

  it('подтверждает оплату и нормализует paidAt/confirmedAt', async () => {
    const confirmed = await adminApi.subscriptions.confirmPayment('sub-awaits');

    expect(confirmed.status).toBe('Active');
    expect(confirmed.paidAt).toBe('2026-11-26T10:00:00+00:00');
    expect(confirmed.confirmedAt).toBe('2026-11-26T10:05:00+00:00');
    expect(confirmed.confirmedByUserId).toBe('admin-1');
    expect(calls[0]?.url).toBe('/api/admin/subscriptions/sub-awaits/confirm-payment');
    expect(calls[0]?.init.method).toBe('POST');
  });

  it('отклоняет оплату с причиной и возвращает Cancelled', async () => {
    const rejected = await adminApi.subscriptions.rejectPayment('sub-awaits', 'оплата не поступила');

    expect(rejected.status).toBe('Cancelled');
    expect(rejected.cancelledAt).toBe('2026-11-26T10:06:00+00:00');
    expect(calls[0]?.url).toBe('/api/admin/subscriptions/sub-awaits/reject-payment');
    const body = JSON.parse(String(calls[0]?.init.body)) as Record<string, unknown>;
    expect(body).toEqual({ reason: 'оплата не поступила' });
  });

  it('удаляет подписку (204)', async () => {
    await expect(adminApi.subscriptions.delete('sub1')).resolves.toBeUndefined();
    expect(calls[0]?.url).toBe('/api/admin/subscriptions/sub1');
    expect(calls[0]?.init.method).toBe('DELETE');
  });

  it('устойчиво нормализует enum-значения в другом регистре', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async () =>
        jsonResponse({
          items: [
            subscription({ status: 'suspended', provider: 'simulated' }),
            subscription({ id: 'sub2', status: 'pendingApproval', provider: 'googlePlay' }),
          ],
          page: 1,
          pageSize: 20,
          totalCount: 2,
          totalPages: 1,
        }),
      ),
    );

    const page = await adminApi.subscriptions.list({ page: 1, pageSize: 20 });

    expect(page.items[0]?.status).toBe('Suspended');
    expect(page.items[0]?.provider).toBe('Simulated');
    expect(page.items[1]?.status).toBe('PendingApproval');
    expect(page.items[1]?.provider).toBe('GooglePlay');
  });
});
