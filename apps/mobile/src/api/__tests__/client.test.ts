jest.mock('@/api/tokenStorage', () => ({
  tokenStorage: {
    getAccessToken: jest.fn(),
    getRefreshToken: jest.fn(),
    saveTokens: jest.fn(),
    clearTokens: jest.fn(),
    hasSession: jest.fn(),
  },
}));

import { tokenStorage } from '@/api/tokenStorage';
import {
  __resetRefreshStateForTests,
  ApiError,
  apiRequest,
  buildUrl,
  setSessionExpiredHandler,
} from '@/api/client';

const storage = tokenStorage as jest.Mocked<typeof tokenStorage>;

function jsonResponse(status: number, body: unknown): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    text: async () => JSON.stringify(body),
    json: async () => body,
  } as unknown as Response;
}

function authorizationOf(init?: RequestInit): string | undefined {
  const headers = (init?.headers ?? {}) as Record<string, string>;
  return headers.Authorization;
}

let fetchMock: jest.Mock;

beforeEach(() => {
  jest.clearAllMocks();
  __resetRefreshStateForTests();
  storage.getAccessToken.mockResolvedValue('old-access');
  storage.getRefreshToken.mockResolvedValue('old-refresh');
  storage.saveTokens.mockImplementation(async () => {
    storage.getAccessToken.mockResolvedValue('new-access');
    storage.getRefreshToken.mockResolvedValue('new-refresh');
  });
  storage.clearTokens.mockResolvedValue(undefined);
  storage.hasSession.mockResolvedValue(true);
  setSessionExpiredHandler(null);
  fetchMock = jest.fn();
  (globalThis as { fetch: unknown }).fetch = fetchMock;
});

describe('API-клиент: Bearer + авто-refresh + ProblemDetails', () => {
  it('подставляет Bearer-токен и возвращает JSON', async () => {
    fetchMock.mockResolvedValue(jsonResponse(200, { items: [{ id: 'g1' }] }));
    const result = await apiRequest<{ items: Array<{ id: string }> }>('/api/games');
    expect(result.items[0]?.id).toBe('g1');
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toContain('/api/games');
    expect(authorizationOf(init)).toBe('Bearer old-access');
  });

  it('на 401 делает ровно один refresh и повторяет запрос с новым токеном', async () => {
    fetchMock.mockImplementation(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.includes('/api/auth/refresh')) {
        return jsonResponse(200, {
          accessToken: 'new-access',
          refreshToken: 'new-refresh',
          user: {},
        });
      }
      return authorizationOf(init) === 'Bearer old-access'
        ? jsonResponse(401, { title: 'UNAUTHORIZED' })
        : jsonResponse(200, { items: [] });
    });

    const result = await apiRequest<{ items: unknown[] }>('/api/games');
    expect(result.items).toEqual([]);
    expect(fetchMock).toHaveBeenCalledTimes(3);
    const urls = fetchMock.mock.calls.map((call) => String(call[0]));
    expect(urls[1]).toContain('/api/auth/refresh');
    expect(storage.saveTokens).toHaveBeenCalledWith('new-access', 'new-refresh');
    expect(authorizationOf(fetchMock.mock.calls[2]?.[1] as RequestInit)).toBe('Bearer new-access');
  });

  it('параллельные 401 используют один single-flight refresh', async () => {
    let refreshCalls = 0;
    fetchMock.mockImplementation(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.includes('/api/auth/refresh')) {
        refreshCalls += 1;
        return jsonResponse(200, {
          accessToken: 'new-access',
          refreshToken: 'new-refresh',
          user: {},
        });
      }
      return authorizationOf(init) === 'Bearer old-access'
        ? jsonResponse(401, { title: 'UNAUTHORIZED' })
        : jsonResponse(200, { ok: true });
    });

    await Promise.all([apiRequest('/api/games'), apiRequest('/api/notifications')]);
    expect(refreshCalls).toBe(1);
  });

  it('при неудачном refresh очищает токены и сообщает об истёкшей сессии', async () => {
    const onSessionExpired = jest.fn();
    setSessionExpiredHandler(onSessionExpired);
    fetchMock.mockImplementation(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url.includes('/api/auth/refresh')) return jsonResponse(401, { title: 'UNAUTHORIZED' });
      return jsonResponse(401, { title: 'UNAUTHORIZED' });
    });

    await expect(apiRequest('/api/games')).rejects.toMatchObject({ status: 401 });
    expect(storage.clearTokens).toHaveBeenCalled();
    expect(onSessionExpired).toHaveBeenCalledTimes(1);
  });

  it('разбирает RFC 7807 ProblemDetails в ApiError', async () => {
    fetchMock.mockResolvedValue(
      jsonResponse(409, {
        type: 'https://httpstatuses.io/409',
        title: 'SLOT_UNAVAILABLE',
        status: 409,
        detail: 'Место уже занято',
        errors: { userId: ['Вы уже записаны'] },
        traceId: 'trace-1',
      }),
    );

    const error = await apiRequest('/api/games/g1/join', { method: 'POST' }).catch(
      (caught: unknown) => caught,
    );
    expect(error).toBeInstanceOf(ApiError);
    const apiError = error as ApiError;
    expect(apiError.status).toBe(409);
    expect(apiError.code).toBe('SLOT_UNAVAILABLE');
    expect(apiError.detail).toBe('Место уже занято');
    expect(apiError.traceId).toBe('trace-1');
    expect(apiError.fieldErrors.userId).toEqual(['Вы уже записаны']);
    expect(apiError.isNetworkError).toBe(false);
  });

  it('сетевую ошибку отдаёт как ApiError со статусом 0', async () => {
    fetchMock.mockRejectedValue(new Error('offline'));
    await expect(apiRequest('/api/games')).rejects.toMatchObject({
      status: 0,
      code: 'NETWORK',
    });
  });

  it('строит query-string, пропуская пустые значения', () => {
    const url = buildUrl('/api/games', {
      page: 1,
      search: 'волей бол',
      freeOnly: true,
      empty: '',
      missing: undefined,
      none: null,
    });
    expect(url).toContain('page=1');
    expect(url).toContain('search=%D0%B2%D0%BE%D0%BB%D0%B5%D0%B9%20%D0%B1%D0%BE%D0%BB');
    expect(url).toContain('freeOnly=true');
    expect(url).not.toContain('empty=');
    expect(url).not.toContain('missing=');
    expect(url).not.toContain('none=');
  });
});
