import { getLocaleTag } from '@/i18n';
import { ApiError, statusMessage } from './errors';
import type { AuthResponse, LoginRequest, ProblemDetails, RegisterRequest } from './types';
import { buildQueryString, normalizeQuery } from '@/lib/query';

export const MOCK_MODE: boolean = import.meta.env.VITE_API_MOCK === 'true';

/** Событие: refresh-токен недействителен, сессия истекла. */
export const AUTH_EXPIRED_EVENT = 'groupgame:auth-expired';

const REFRESH_TOKEN_KEY = 'groupgame.admin.refreshToken';
/**
 * Base URL of the REST API. The default `/api` is proxied by Vite in dev and served by the same
 * origin in production. An absolute host without the `/api` suffix is completed automatically:
 * `VITE_API_BASE_URL=http://127.0.0.1:5080` becomes `http://127.0.0.1:5080/api`.
 */
function normalizeApiBase(raw: string | undefined): string {
  const value = (raw ?? '/api').trim().replace(/\/+$/, '');
  if (value.length === 0) return '/api';
  if (/^https?:\/\//i.test(value) && !/\/api$/i.test(value)) return `${value}/api`;
  return value;
}

const API_BASE = normalizeApiBase(import.meta.env.VITE_API_BASE_URL as string | undefined);

export type HttpMethod = 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';

export interface RequestOptions {
  method?: HttpMethod;
  body?: unknown;
  query?: object;
  signal?: AbortSignal;
  /** false — не добавлять Authorization (login/refresh). */
  auth?: boolean;
}

// Access-токен живёт только в памяти вкладки. Refresh — в localStorage (переживает перезагрузку).
let accessToken: string | null = null;
let refreshInFlight: Promise<AuthResponse> | null = null;

function readRefreshToken(): string | null {
  try {
    return window.localStorage.getItem(REFRESH_TOKEN_KEY);
  } catch {
    return null;
  }
}

export function getAccessToken(): string | null {
  return accessToken;
}

export function getRefreshToken(): string | null {
  return readRefreshToken();
}

export function hasStoredSession(): boolean {
  return readRefreshToken() !== null;
}

/** Сохраняет пару токенов после login/refresh. */
export function setTokens(tokens: AuthResponse | null): void {
  if (!tokens) {
    clearTokens();
    return;
  }
  accessToken = tokens.accessToken;
  try {
    window.localStorage.setItem(REFRESH_TOKEN_KEY, tokens.refreshToken);
  } catch {
    // localStorage может быть недоступен (приватный режим) — сессия будет жить до перезагрузки.
  }
}

export function clearTokens(): void {
  accessToken = null;
  try {
    window.localStorage.removeItem(REFRESH_TOKEN_KEY);
  } catch {
    // ignore
  }
}

function dispatchAuthExpired(): void {
  if (typeof window !== 'undefined' && typeof window.dispatchEvent === 'function') {
    window.dispatchEvent(new CustomEvent(AUTH_EXPIRED_EVENT));
  }
}

interface TransportOptions {
  method: HttpMethod;
  path: string;
  query?: object;
  body?: unknown;
  auth: boolean;
  signal?: AbortSignal;
}

function toTransportBody(body: unknown): BodyInit | undefined {
  if (body === undefined) return undefined;
  return JSON.stringify(body);
}

async function parseResponseBody<T>(response: Response): Promise<T> {
  if (response.status === 204 || response.status === 205) return undefined as T;

  const contentType = response.headers.get('content-type') ?? '';
  if (contentType.includes('application/json') || contentType.includes('+json')) {
    return (await response.json()) as T;
  }

  const text = await response.text();
  if (text === '') return undefined as T;
  try {
    return JSON.parse(text) as T;
  } catch {
    return text as unknown as T;
  }
}

async function parseErrorResponse(response: Response): Promise<ApiError> {
  let problem: ProblemDetails | null = null;
  try {
    const text = await response.text();
    if (text) problem = JSON.parse(text) as ProblemDetails;
  } catch {
    // тело не JSON — используем статус
  }

  const code = problem?.title?.trim() || `HTTP_${response.status}`;
  return new ApiError({
    status: response.status,
    code,
    message: problem?.detail?.trim() || problem?.title?.trim() || statusMessage(response.status),
    errors: problem?.errors,
    traceId: problem?.traceId,
  });
}

/**
 * Multipart-загрузка файла (фото площадки/профиля). Использует тот же access-token и разбор
 * ProblemDetails, что и JSON-запросы, и, как request(), обновляет сессию при 401.
 */
export async function uploadFile<T>(path: string, file: File, field = 'file'): Promise<T> {
  const url = `${API_BASE}${path}`;

  const send = async (): Promise<Response> => {
    const headers: Record<string, string> = {
      Accept: 'application/json',
      'Accept-Language': getLocaleTag(),
    };
    if (accessToken) headers.Authorization = `Bearer ${accessToken}`;
    const form = new FormData();
    form.append(field, file, file.name);
    try {
      return await fetch(url, { method: 'POST', headers, body: form, credentials: 'same-origin' });
    } catch (error) {
      throw new ApiError({
        status: 0,
        code: 'NETWORK_ERROR',
        message: 'Нет связи с API. Проверьте, что backend запущен и адрес API доступен.',
        cause: error,
      });
    }
  };

  let response = await send();
  if (response.status === 401 && readRefreshToken()) {
    await refreshSession();
    response = await send();
  }
  if (!response.ok) throw await parseErrorResponse(response);
  return parseResponseBody<T>(response);
}

async function transport<T>(options: TransportOptions): Promise<T> {
  if (MOCK_MODE) {
    // Mock-API подгружается лениво: в production-сборке (VITE_API_MOCK != true) этот код
    // вырезается, а демо-логины/пароли не попадают в основной JS-бандл.
    const { mockRequest } = await import('./mock');
    return mockRequest<T>({
      method: options.method,
      path: options.path,
      query: normalizeQuery(options.query),
      body: options.body,
    });
  }

  const url = `${API_BASE}${options.path}${buildQueryString(options.query)}`;
  const headers: Record<string, string> = { Accept: 'application/json', 'Accept-Language': getLocaleTag() };
  if (options.body !== undefined) headers['Content-Type'] = 'application/json';
  if (options.auth && accessToken) headers.Authorization = `Bearer ${accessToken}`;

  let response: Response;
  try {
    response = await fetch(url, {
      method: options.method,
      headers,
      body: toTransportBody(options.body),
      signal: options.signal,
      credentials: 'same-origin',
    });
  } catch (error) {
    if (error instanceof Error && error.name === 'AbortError') throw error;
    throw new ApiError({
      status: 0,
      code: 'NETWORK_ERROR',
      message: 'Нет связи с API. Проверьте, что backend запущен и адрес API доступен.',
      cause: error,
    });
  }

  if (!response.ok) throw await parseErrorResponse(response);
  return parseResponseBody<T>(response);
}

/**
 * Полное обновление сессии по refresh-токену.
 * Одновременные вызовы (в т.ч. из параллельных запросов) переиспользуют один запрос.
 */
export async function refreshSession(): Promise<AuthResponse> {
  if (refreshInFlight) return refreshInFlight;

  const refreshToken = readRefreshToken();
  if (!refreshToken) {
    throw new ApiError({ status: 401, code: 'UNAUTHORIZED', message: 'Сессия не найдена, войдите снова.' });
  }

  refreshInFlight = (async () => {
    try {
      const tokens = await transport<AuthResponse>({
        method: 'POST',
        path: '/auth/refresh',
        body: { refreshToken },
        auth: false,
      });
      if (!tokens?.accessToken || !tokens?.refreshToken) {
        throw new ApiError({
          status: 401,
          code: 'UNAUTHORIZED',
          message: 'Сервер вернул некорректный ответ обновления сессии.',
        });
      }
      setTokens(tokens);
      return tokens;
    } catch (error) {
      clearTokens();
      dispatchAuthExpired();
      throw error;
    } finally {
      refreshInFlight = null;
    }
  })();

  return refreshInFlight;
}

/** Основной метод API-слоя: Bearer + автоматический refresh при 401 (одна повторная попытка). */
export async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const auth = options.auth !== false;
  const transportOptions: TransportOptions = {
    method: options.method ?? 'GET',
    path,
    query: options.query,
    body: options.body,
    auth,
    signal: options.signal,
  };

  try {
    return await transport<T>(transportOptions);
  } catch (error) {
    const unauthorized = error instanceof ApiError && error.status === 401;
    const isAuthEndpoint = path.startsWith('/auth/login') || path.startsWith('/auth/refresh');
    if (unauthorized && auth && !isAuthEndpoint && readRefreshToken()) {
      await refreshSession();
      return transport<T>(transportOptions);
    }
    throw error;
  }
}

/** Аутентификация: login/logout/refresh через тот же транспорт. */
export const authApi = {
  login(payload: LoginRequest): Promise<AuthResponse> {
    return request<AuthResponse>('/auth/login', { method: 'POST', body: payload, auth: false });
  },
  register(payload: RegisterRequest): Promise<AuthResponse> {
    return request<AuthResponse>('/auth/register', { method: 'POST', body: payload, auth: false });
  },
  async logout(): Promise<void> {
    const refreshToken = readRefreshToken();
    try {
      if (refreshToken) {
        await request<void>('/auth/logout', { method: 'POST', body: { refreshToken }, auth: false });
      }
    } finally {
      clearTokens();
    }
  },
  refresh(): Promise<AuthResponse> {
    return refreshSession();
  },
  confirmEmail(payload: { userId: string; token: string }): Promise<void> {
    return request<void>('/auth/confirm-email', { method: 'POST', body: payload, auth: false });
  },
  resendConfirmation(email: string): Promise<void> {
    return request<void>('/auth/resend-confirmation', { method: 'POST', body: { email }, auth: false });
  },
};

