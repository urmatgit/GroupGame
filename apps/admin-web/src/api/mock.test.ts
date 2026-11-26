import { describe, expect, it } from 'vitest';
import { mockRequest } from './mock';
import type { AuthResponse, DashboardDto, PagedResult, PlayerSubscriptionDto, UserDto } from './types';

const query = (params: Record<string, string | string[]> = {}) => params;

async function loginAs(email: string, password: string): Promise<AuthResponse> {
  return mockRequest<AuthResponse>({
    method: 'POST',
    path: '/auth/login',
    query: query(),
    body: { email, password },
  });
}

async function loginAsAdmin(): Promise<AuthResponse> {
  return loginAs('admin@groupgame.local', 'Admin123!');
}

describe('встроенный mock API (демо-режим)', () => {
  it('логинит администратора по демо-учётке и отдаёт список пользователей', async () => {
    await expect(loginAsAdmin()).resolves.toMatchObject({
      user: { email: 'admin@groupgame.local', roles: ['User', 'Administrator'] },
    });

    const auth = await loginAsAdmin();
    expect(auth.refreshToken).toContain('mock-refresh:');

    const users = await mockRequest<PagedResult<UserDto>>({
      method: 'GET',
      path: '/admin/users',
      query: query({ page: '1', pageSize: '5' }),
      body: undefined,
    });
    expect(users.items.length).toBe(5);
    expect(users.totalCount).toBeGreaterThan(5);
    expect(users.page).toBe(1);
  });

  it('восстанавливает сессию по refresh-токену', async () => {
    const auth = await mockRequest<AuthResponse>({
      method: 'POST',
      path: '/auth/refresh',
      query: query(),
      body: { refreshToken: 'mock-refresh:00000000-0000-4000-8000-000000000001' },
    });
    expect(auth.user.email).toBe('admin@groupgame.local');
  });

  it('отдаёт дашборд, статистику и журнал аудита', async () => {
    await loginAsAdmin();

    const dashboard = await mockRequest<DashboardDto>({
      method: 'GET',
      path: '/admin/dashboard',
      query: query(),
      body: undefined,
    });
    expect(dashboard.users.total).toBeGreaterThan(0);
    expect(dashboard.trends).toHaveLength(30);

    const stats = await mockRequest<{ series: unknown[] }>({
      method: 'GET',
      path: '/admin/stats',
      query: query({ from: '2026-11-01', to: '2026-11-10', groupBy: 'day' }),
      body: undefined,
    });
    expect(stats.series.length).toBe(10);

    const audit = await mockRequest<PagedResult<{ action: string }>>({
      method: 'GET',
      path: '/admin/audit',
      query: query({ page: '1', pageSize: '10' }),
      body: undefined,
    });
    expect(audit.items[0]?.action).toBeTruthy();
  });

  it('выполняет модераторские мутации: отмена игры и решение по жалобе', async () => {
    await loginAsAdmin();

    const games = await mockRequest<PagedResult<{ id: string; status: string }>>({
      method: 'GET',
      path: '/admin/games',
      query: query({ status: 'Open', page: '1', pageSize: '10' }),
      body: undefined,
    });
    const game = games.items[0];
    expect(game).toBeDefined();

    const cancelled = await mockRequest<{ status: string }>({
      method: 'POST',
      path: `/admin/games/${game!.id}/cancel`,
      query: query(),
      body: { reason: 'Тестовая отмена из smoke-проверки' },
    });
    expect(cancelled.status).toBe('Cancelled');

    const complaints = await mockRequest<PagedResult<{ id: string }>>({
      method: 'GET',
      path: '/admin/complaints',
      query: query({ status: 'New', page: '1', pageSize: '10' }),
      body: undefined,
    });
    const complaint = complaints.items[0];
    expect(complaint).toBeDefined();

    const resolved = await mockRequest<{ status: string; resolutionNote: string | null }>({
      method: 'PUT',
      path: `/admin/complaints/${complaint!.id}`,
      query: query(),
      body: {
        status: 'Resolved',
        resolution: 'Warning',
        resolutionNote: 'Предупреждение вынесено (smoke-проверка)',
      },
    });
    expect(resolved.status).toBe('Resolved');
    expect(resolved.resolutionNote).toContain('smoke');
  });

  it('сохраняет системные настройки и отправляет рассылку', async () => {
    await loginAsAdmin();

    const settings = await mockRequest<Array<{ key: string; value: string }>>({
      method: 'GET',
      path: '/admin/settings',
      query: query(),
      body: undefined,
    });
    expect(settings.length).toBeGreaterThan(0);

    const updated = await mockRequest<Array<{ key: string; value: string }>>({
      method: 'PUT',
      path: '/admin/settings',
      query: query(),
      body: { settings: { 'games.maxPlayersLimit': '32' } },
    });
    expect(updated.find((item) => item.key === 'games.maxPlayersLimit')?.value).toBe('32');

    const broadcast = await mockRequest<{ sentCount: number }>({
      method: 'POST',
      path: '/admin/notifications/broadcast',
      query: query(),
      body: { type: 'Broadcast', title: 'Smoke', message: 'Проверка рассылки', role: 'User' },
    });
    expect(broadcast.sentCount).toBeGreaterThan(0);
  });

  it('поддерживает ручное управление подписками: список, активация, пауза, resume, удаление', async () => {
    await loginAsAdmin();

    const list = await mockRequest<{
      items: Array<{ id: string; status: string; provider: string }>;
      totalCount: number;
    }>({
      method: 'GET',
      path: '/admin/subscriptions',
      query: query({ page: '1', pageSize: '10' }),
      body: undefined,
    });
    expect(list.totalCount).toBeGreaterThan(0);

    const users = await mockRequest<{ items: Array<{ id: string; email: string }> }>({
      method: 'GET',
      path: '/admin/users',
      query: query({ search: 'player4', page: '1', pageSize: '5' }),
      body: undefined,
    });
    const target = users.items[0];
    expect(target).toBeDefined();

    const created = await mockRequest<{ id: string; status: string; provider: string }>({
      method: 'POST',
      path: '/admin/subscriptions/activate',
      query: query(),
      body: { userId: target!.id, planCode: 'premium', durationMonths: 2, reason: 'smoke' },
    });
    expect(created.status).toBe('Active');
    expect(created.provider).toBe('Manual');

    const userSubscriptions = await mockRequest<Array<{ id: string; status: string }>>({
      method: 'GET',
      path: `/admin/subscriptions/users/${target!.id}`,
      query: query(),
      body: undefined,
    });
    expect(userSubscriptions.some((item) => item.id === created.id)).toBe(true);

    const paused = await mockRequest<{ status: string }>({
      method: 'POST',
      path: `/admin/subscriptions/${created.id}/pause`,
      query: query(),
      body: { reason: 'smoke pause' },
    });
    expect(paused.status).toBe('Suspended');

    const resumed = await mockRequest<{ status: string }>({
      method: 'POST',
      path: `/admin/subscriptions/${created.id}/resume`,
      query: query(),
      body: undefined,
    });
    expect(resumed.status).toBe('Active');

    await mockRequest<undefined>({
      method: 'DELETE',
      path: `/admin/subscriptions/${created.id}`,
      query: query(),
      body: undefined,
    });

    const afterDelete = await mockRequest<Array<{ id: string }>>({
      method: 'GET',
      path: `/admin/subscriptions/users/${target!.id}`,
      query: query(),
      body: undefined,
    });
    expect(afterDelete.some((item) => item.id === created.id)).toBe(false);
  });

  it('проводит оплату через симулятор и активирует подписку подтверждением администратора', async () => {
    await loginAs('player2@groupgame.local', 'Player123!');

    const checkout = await mockRequest<PlayerSubscriptionDto>({
      method: 'POST',
      path: '/subscriptions/checkout',
      query: query(),
      body: { planCode: 'premium' },
    });
    expect(checkout.status).toBe('Pending');
    expect(checkout.provider).toBe('Simulated');

    const paid = await mockRequest<PlayerSubscriptionDto>({
      method: 'POST',
      path: `/subscriptions/${checkout.id}/simulate-payment`,
      query: query(),
      body: undefined,
    });
    expect(paid.status).toBe('PendingApproval');

    const me = await mockRequest<{ subscription: { id: string; status: string } | null }>({
      method: 'GET',
      path: '/subscriptions/me',
      query: query(),
      body: undefined,
    });
    expect(me.subscription?.id).toBe(checkout.id);
    expect(me.subscription?.status).toBe('PendingApproval');

    await loginAsAdmin();
    const confirmed = await mockRequest<{ id: string; status: string; confirmedAt: string | null }>({
      method: 'POST',
      path: `/admin/subscriptions/${checkout.id}/confirm-payment`,
      query: query(),
      body: undefined,
    });
    expect(confirmed.status).toBe('Active');
    expect(confirmed.confirmedAt).toBeTruthy();

    await mockRequest<undefined>({
      method: 'DELETE',
      path: `/admin/subscriptions/${checkout.id}`,
      query: query(),
      body: undefined,
    });
  });

  it('отклоняет оплату с причиной — подписка становится Cancelled', async () => {
    await loginAs('player3@groupgame.local', 'Player123!');

    const checkout = await mockRequest<PlayerSubscriptionDto>({
      method: 'POST',
      path: '/subscriptions/checkout',
      query: query(),
      body: { planCode: 'premium' },
    });
    expect(checkout.status).toBe('Pending');

    const paid = await mockRequest<PlayerSubscriptionDto>({
      method: 'POST',
      path: `/subscriptions/${checkout.id}/simulate-payment`,
      query: query(),
      body: undefined,
    });
    expect(paid.status).toBe('PendingApproval');

    await loginAsAdmin();
    const rejected = await mockRequest<{ status: string; cancelledAt: string | null }>({
      method: 'POST',
      path: `/admin/subscriptions/${checkout.id}/reject-payment`,
      query: query(),
      body: { reason: 'smoke reject' },
    });
    expect(rejected.status).toBe('Cancelled');
    expect(rejected.cancelledAt).toBeTruthy();
  });
});
