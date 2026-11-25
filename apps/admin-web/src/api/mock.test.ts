import { describe, expect, it } from 'vitest';
import { mockRequest } from './mock';
import type { AuthResponse, DashboardDto, PagedResult, UserDto } from './types';

const query = (params: Record<string, string | string[]> = {}) => params;

async function loginAsAdmin(): Promise<AuthResponse> {
  return mockRequest<AuthResponse>({
    method: 'POST',
    path: '/auth/login',
    query: query(),
    body: { email: 'admin@groupgame.local', password: 'Admin123!' },
  });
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
});
