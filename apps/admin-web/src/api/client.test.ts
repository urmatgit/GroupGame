import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from './errors';
import {
  clearTokens,
  getAccessToken,
  getRefreshToken,
  request,
  setTokens,
} from './client';
import type { AuthResponse, UserDto } from './types';

const user: UserDto = {
  id: '00000000-0000-4000-8000-000000000001',
  email: 'admin@groupgame.local',
  firstName: 'Алексей',
  lastName: 'Админов',
  photoUrl: null,
  cityId: null,
  cityName: 'Москва',
  accountStatus: 'Active',
  roles: ['User', 'Administrator'],
  preferredLanguage: 'ru',
  emailConfirmed: true,
  createdAt: '2026-01-01T00:00:00Z',
  attendanceRate: 1,
  noShowCount: 0,
  gamesPlayed: 0,
};

function makeTokens(accessToken = 'access-1', refreshToken = 'refresh-1'): AuthResponse {
  return { accessToken, refreshToken, expiresIn: 900, user };
}

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  });
}

function problemResponse(status: number, body: Record<string, unknown>): Response {
  return jsonResponse(body, status);
}

type FetchCall = [RequestInfo | URL, RequestInit | undefined];

beforeEach(() => {
  clearTokens();
  window.localStorage.clear();
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('api client: авторизация и refresh', () => {
  it('добавляет Bearer access-токен и вызывает /api-префикс', async () => {
    const fetchMock = vi.fn(async () => jsonResponse({ ok: true }));
    vi.stubGlobal('fetch', fetchMock);
    setTokens(makeTokens('access-1'));

    const result = await request<{ ok: boolean }>('/admin/dashboard');

    expect(result).toEqual({ ok: true });
    expect(fetchMock).toHaveBeenCalledTimes(1);
    const [url, init] = fetchMock.mock.calls[0] as unknown as FetchCall;
    expect(url).toBe('/api/admin/dashboard');
    expect((init?.headers as Record<string, string>).Authorization).toBe('Bearer access-1');
  });

  it('на 401 обновляет сессию и повторяет исходный запрос один раз', async () => {
    let adminCalls = 0;
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/auth/refresh') {
        const body = JSON.parse(String(init?.body)) as { refreshToken: string };
        expect(body.refreshToken).toBe('refresh-1');
        return jsonResponse(makeTokens('access-2', 'refresh-2'));
      }
      adminCalls += 1;
      const headers = (init?.headers ?? {}) as Record<string, string>;
      if (headers.Authorization === 'Bearer access-2') return jsonResponse({ ok: true });
      return problemResponse(401, { title: 'UNAUTHORIZED', detail: 'Истёк access-токен' });
    });
    vi.stubGlobal('fetch', fetchMock);
    setTokens(makeTokens('access-1', 'refresh-1'));

    const result = await request<{ ok: boolean }>('/admin/dashboard');

    expect(result).toEqual({ ok: true });
    expect(adminCalls).toBe(2);
    expect(getAccessToken()).toBe('access-2');
    expect(getRefreshToken()).toBe('refresh-2');
  });

  it('параллельные запросы с 401 используют один refresh (single-flight)', async () => {
    let refreshCalls = 0;
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/auth/refresh') {
        refreshCalls += 1;
        return jsonResponse(makeTokens('access-2', 'refresh-2'));
      }
      const headers = (init?.headers ?? {}) as Record<string, string>;
      if (headers.Authorization === 'Bearer access-2') return jsonResponse({ ok: true });
      return problemResponse(401, { title: 'UNAUTHORIZED', detail: 'Истёк access-токен' });
    });
    vi.stubGlobal('fetch', fetchMock);
    setTokens(makeTokens('access-1', 'refresh-1'));

    const [users, games] = await Promise.all([
      request<{ ok: boolean }>('/admin/users'),
      request<{ ok: boolean }>('/admin/games'),
    ]);

    expect(users).toEqual({ ok: true });
    expect(games).toEqual({ ok: true });
    expect(refreshCalls).toBe(1);
  });

  it('если refresh не удался — очищает токены и пробрасывает 401', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      if (String(input) === '/api/auth/refresh') {
        return problemResponse(401, { title: 'INVALID_REFRESH_TOKEN', detail: 'Сессия истекла' });
      }
      return problemResponse(401, { title: 'UNAUTHORIZED' });
    });
    vi.stubGlobal('fetch', fetchMock);
    setTokens(makeTokens('access-1', 'refresh-1'));

    const error: unknown = await request('/admin/dashboard').catch((reason: unknown) => reason);

    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(401);
    expect(getAccessToken()).toBeNull();
    expect(getRefreshToken()).toBeNull();
  });
});

describe('api client: разбор ошибок', () => {
  it('преобразует ProblemDetails в ApiError с errors и traceId', async () => {
    const fetchMock = vi.fn(async () =>
      problemResponse(422, {
        type: 'https://httpstatuses.io/422',
        title: 'VALIDATION_ERROR',
        status: 422,
        detail: 'Проверьте поля формы',
        errors: { email: ['Некорректный email'] },
        traceId: 'trace-123',
      }),
    );
    vi.stubGlobal('fetch', fetchMock);

    const error: unknown = await request('/admin/users', { method: 'POST', body: {} }).catch(
      (reason: unknown) => reason,
    );

    expect(error).toBeInstanceOf(ApiError);
    const apiError = error as ApiError;
    expect(apiError.status).toBe(422);
    expect(apiError.code).toBe('VALIDATION_ERROR');
    expect(apiError.message).toBe('Проверьте поля формы');
    expect(apiError.traceId).toBe('trace-123');
    expect(apiError.fieldMessages).toEqual(['Некорректный email']);
  });

  it('сетевой сбой превращается в ApiError со статусом 0', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => {
        throw new TypeError('Failed to fetch');
      }),
    );

    const error: unknown = await request('/admin/dashboard').catch((reason: unknown) => reason);

    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(0);
    expect((error as ApiError).code).toBe('NETWORK_ERROR');
    expect((error as ApiError).isNetworkError).toBe(true);
  });

  it('ответ 204 возвращает undefined', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(null, { status: 204 })));
    setTokens(makeTokens());

    await expect(request<void>('/auth/logout', { method: 'POST' })).resolves.toBeUndefined();
  });
});
