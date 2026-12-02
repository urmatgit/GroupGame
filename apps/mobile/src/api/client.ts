import Constants from 'expo-constants';
import { Platform } from 'react-native';

import { tokenStorage } from '@/api/tokenStorage';
import type { AuthResponse, ProblemDetails } from '@/api/types';
import { languageTag } from '@/i18n';

/**
 * Единый слой работы с сетью: fetch + Bearer, авто-refresh на 401,
 * разбор RFC 7807 ProblemDetails. UI никогда не вызывает fetch напрямую.
 */

export type QueryValue = string | number | boolean | null | undefined;
export type HttpMethod = 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';

export type ApiRequestOptions = {
  method?: HttpMethod;
  body?: unknown;
  query?: Record<string, QueryValue>;
  /** По умолчанию true. */
  auth?: boolean;
  /** По умолчанию true: один раз пробует refresh + повторный запрос. */
  retryOnUnauthorized?: boolean;
  signal?: AbortSignal;
};

const REQUEST_TIMEOUT_MS = 20_000;

function stripTrailingSlash(value: string): string {
  return value.replace(/\/+$/, '');
}

function readExpoPublicEnv(name: string): string | undefined {
  const env = (globalThis as { process?: { env?: Record<string, string | undefined> } }).process?.env;
  const value = env?.[name];
  return typeof value === 'string' && value.length > 0 ? value : undefined;
}

/**
 * Базовый URL API:
 * 1) EXPO_PUBLIC_API_URL (см. .env.example);
 * 2) expo.extra.apiUrl из app.json;
 * 3) Android-эмулятор — 10.0.2.2, остальное — 127.0.0.1.
 */
export function resolveApiBaseUrl(): string {
  const explicit = readExpoPublicEnv('EXPO_PUBLIC_API_URL');
  if (explicit) return stripTrailingSlash(explicit);
  const extra = Constants.expoConfig?.extra as Record<string, unknown> | undefined;
  const configured = extra?.apiUrl;
  if (typeof configured === 'string' && configured.length > 0) {
    return stripTrailingSlash(configured);
  }
  if (Platform.OS === 'android') return 'https://10.0.2.2:5443';
  return 'https://127.0.0.1:5443';
}

export const API_BASE_URL = resolveApiBaseUrl();

export function buildUrl(path: string, query?: Record<string, QueryValue>): string {
  const base = /^https?:\/\//i.test(path)
    ? path
    : `${API_BASE_URL}${path.startsWith('/') ? path : `/${path}`}`;
  if (!query) return base;
  const params = Object.entries(query)
    .filter((entry): entry is [string, string | number | boolean] => {
      const value = entry[1];
      return value !== null && value !== undefined && value !== '';
    })
    .map(([key, value]) => `${encodeURIComponent(key)}=${encodeURIComponent(String(value))}`)
    .join('&');
  return params.length > 0 ? `${base}?${params}` : base;
}

export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly detail: string;
  readonly fieldErrors: Record<string, string[]>;
  readonly traceId?: string;

  constructor(params: {
    status: number;
    code?: string;
    detail?: string;
    fieldErrors?: Record<string, string[]>;
    traceId?: string;
  }) {
    super(params.detail || params.code || 'Request failed');
    this.name = 'ApiError';
    this.status = params.status;
    this.code = params.code ?? defaultErrorCode(params.status);
    this.detail = params.detail ?? '';
    this.fieldErrors = params.fieldErrors ?? {};
    this.traceId = params.traceId;
  }

  get isNetworkError(): boolean {
    return this.status === 0;
  }
}

export function defaultErrorCode(status: number): string {
  switch (status) {
    case 0:
      return 'NETWORK';
    case 400:
      return 'VALIDATION_ERROR';
    case 401:
      return 'UNAUTHORIZED';
    case 403:
      return 'FORBIDDEN';
    case 404:
      return 'NOT_FOUND';
    case 409:
      return 'CONFLICT';
    case 422:
      return 'VALIDATION_ERROR';
    case 429:
      return 'RATE_LIMITED';
    default:
      return status >= 500 ? 'INTERNAL' : 'UNKNOWN';
  }
}

async function parseProblem(response: Response): Promise<ProblemDetails> {
  try {
    const text = await response.text();
    if (!text) return {};
    const parsed: unknown = JSON.parse(text);
    return parsed && typeof parsed === 'object' ? (parsed as ProblemDetails) : {};
  } catch {
    return {};
  }
}

function toApiError(status: number, problem: ProblemDetails): ApiError {
  const code = typeof problem.title === 'string' && problem.title.trim().length > 0
    ? problem.title.trim()
    : defaultErrorCode(status);
  return new ApiError({
    status,
    code,
    detail: problem.detail ?? problem.title ?? '',
    fieldErrors: problem.errors ?? {},
    traceId: problem.traceId,
  });
}

let sessionExpiredHandler: (() => void) | null = null;

/** AuthProvider подписывается на истёкшую сессию, чтобы разлогинить и вернуть на вход. */
export function setSessionExpiredHandler(handler: (() => void) | null): void {
  sessionExpiredHandler = handler;
}

function notifySessionExpired(): void {
  if (sessionExpiredHandler) sessionExpiredHandler();
}

let refreshInFlight: Promise<boolean> | null = null;

/**
 * Одиночный refresh: параллельные 401-ответы ждут один и тот же запрос
 * (single-flight), чтобы не плодить ротации refresh-токена.
 */
export function refreshSession(): Promise<boolean> {
  if (!refreshInFlight) {
    refreshInFlight = performRefresh().finally(() => {
      refreshInFlight = null;
    });
  }
  return refreshInFlight;
}

async function performRefresh(): Promise<boolean> {
  const refreshToken = await tokenStorage.getRefreshToken();
  if (!refreshToken) return false;
  try {
    const response = await fetchWithTimeout(buildUrl('/api/auth/refresh'), {
      method: 'POST',
headers: { 'Content-Type': 'application/json', Accept: 'application/json', 'Accept-Language': languageTag() },
      body: JSON.stringify({ refreshToken }),
    });
    if (!response.ok) {
      if (response.status === 400 || response.status === 401 || response.status === 403) {
        await tokenStorage.clearTokens();
      }
      return false;
    }
    const data = (await response.json()) as Partial<AuthResponse>;
    if (typeof data.accessToken !== 'string' || typeof data.refreshToken !== 'string') {
      await tokenStorage.clearTokens();
      return false;
    }
    await tokenStorage.saveTokens(data.accessToken, data.refreshToken);
    return true;
  } catch {
    // Сетевая ошибка: токены не трогаем, попробуем позже.
    return false;
  }
}

async function fetchWithTimeout(
  url: string,
  init: RequestInit,
  externalSignal?: AbortSignal,
): Promise<Response> {
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), REQUEST_TIMEOUT_MS);
  const onExternalAbort = (): void => controller.abort();
  if (externalSignal) {
    if (externalSignal.aborted) controller.abort();
    else externalSignal.addEventListener('abort', onExternalAbort);
  }
  try {
    return await fetch(url, { ...init, signal: controller.signal });
  } finally {
    clearTimeout(timeout);
    if (externalSignal) externalSignal.removeEventListener('abort', onExternalAbort);
  }
}

async function sendRequest(
  url: string,
  init: RequestInit,
  signal?: AbortSignal,
): Promise<Response> {
  try {
    return await fetchWithTimeout(url, init, signal);
  } catch (error) {
    throw new ApiError({
      status: 0,
      code: 'NETWORK',
      detail: error instanceof Error ? error.message : 'Network error',
    });
  }
}

function authHeaders(token: string | null, hasBody: boolean): Record<string, string> {
const headers: Record<string, string> = { Accept: 'application/json', 'Accept-Language': languageTag() };
  if (hasBody) headers['Content-Type'] = 'application/json';
  if (token) headers.Authorization = `Bearer ${token}`;
  return headers;
}

async function handleResponse<T>(response: Response): Promise<T> {
  if (!response.ok) {
    const problem = await parseProblem(response);
    throw toApiError(response.status, problem);
  }
  if (response.status === 204) return undefined as T;
  const text = await response.text();
  if (!text) return undefined as T;
  try {
    return JSON.parse(text) as T;
  } catch {
    throw new ApiError({
      status: response.status,
      code: 'INVALID_RESPONSE',
      detail: 'Сервер вернул некорректный JSON',
    });
  }
}

export async function apiRequest<T>(path: string, options: ApiRequestOptions = {}): Promise<T> {
  const {
    method = 'GET',
    body,
    query,
    auth = true,
    retryOnUnauthorized = true,
    signal,
  } = options;
  const url = buildUrl(path, query);
  const init = (token: string | null): RequestInit => ({
    method,
    headers: authHeaders(token, body !== undefined),
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  const initialToken = auth ? await tokenStorage.getAccessToken() : null;
  let response = await sendRequest(url, init(initialToken), signal);

  let sessionNotified = false;
  if (response.status === 401 && auth && retryOnUnauthorized) {
    const refreshed = await refreshSession();
    if (refreshed) {
      const token = await tokenStorage.getAccessToken();
      response = await sendRequest(url, init(token), signal);
    } else {
      await tokenStorage.clearTokens();
      notifySessionExpired();
      sessionNotified = true;
    }
  }

  if (response.status === 401 && auth && !sessionNotified) {
    await tokenStorage.clearTokens();
    notifySessionExpired();
  }

  return handleResponse<T>(response);
}

/** Результат multipart-запроса, одинаковый для XHR и fetch. */
type UploadResult = { status: number; text: string };

/**
 * React Native (Expo Winter fetch) не поддерживает FormData-части вида
 * `{ uri, name, type }` и падает с "Unsupported FormDataPart implementation".
 * На нативных платформах отправляем multipart через классический XMLHttpRequest:
 * RN-сеть умеет читать файл по content:// или file:// URI.
 */
function uploadWithXhr(
  url: string,
  formData: FormData,
  method: HttpMethod,
  token: string | null,
): Promise<UploadResult> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open(method, url);
    xhr.timeout = 60_000;
    const headers = authHeaders(token, false);
    for (const [name, value] of Object.entries(headers)) {
      xhr.setRequestHeader(name, value);
    }
    xhr.onload = () => resolve({ status: xhr.status, text: xhr.responseText ?? '' });
    xhr.onerror = () =>
      reject(new ApiError({
        status: 0,
        code: 'NETWORK_ERROR',
        detail: 'Нет связи с API. Проверьте, что backend запущен и адрес API доступен.',
      }));
    xhr.ontimeout = () =>
      reject(new ApiError({
        status: 0,
        code: 'NETWORK_ERROR',
        detail: 'Сервер не ответил вовремя. Попробуйте ещё раз.',
      }));
    xhr.send(formData);
  });
}

async function uploadWithFetch(
  url: string,
  formData: FormData,
  method: HttpMethod,
  token: string | null,
): Promise<UploadResult> {
  const response = await sendRequest(url, {
    method,
    headers: authHeaders(token, false),
    body: formData,
  });
  return { status: response.status, text: await response.text() };
}

function parseUploadResult<T>(result: UploadResult): T {
  if (result.status < 200 || result.status >= 300) {
    let problem: ProblemDetails = {};
    try {
      const parsed: unknown = result.text ? JSON.parse(result.text) : {};
      problem = parsed && typeof parsed === 'object' ? (parsed as ProblemDetails) : {};
    } catch {
      // ignore
    }
    throw toApiError(result.status, problem);
  }
  if (result.status === 204 || !result.text) return undefined as T;
  try {
    return JSON.parse(result.text) as T;
  } catch {
    throw new ApiError({
      status: result.status,
      code: 'INVALID_RESPONSE',
      detail: 'Сервер вернул некорректный JSON',
    });
  }
}

/** Загрузка файлов (multipart/form-data) — например, фото профиля. */
export async function apiUpload<T>(
  path: string,
  formData: FormData,
  options: { method?: HttpMethod; retryOnUnauthorized?: boolean } = {},
): Promise<T> {
  const { method = 'POST', retryOnUnauthorized = true } = options;
  const url = buildUrl(path);
  const send = (token: string | null): Promise<UploadResult> =>
    Platform.OS === 'web'
      ? uploadWithFetch(url, formData, method, token)
      : uploadWithXhr(url, formData, method, token);

  const initialToken = await tokenStorage.getAccessToken();
  let result = await send(initialToken);
  let sessionNotified = false;
  if (result.status === 401 && retryOnUnauthorized) {
    const refreshed = await refreshSession();
    if (refreshed) {
      result = await send(await tokenStorage.getAccessToken());
    } else {
      await tokenStorage.clearTokens();
      notifySessionExpired();
      sessionNotified = true;
    }
  }
  if (result.status === 401 && !sessionNotified) {
    await tokenStorage.clearTokens();
    notifySessionExpired();
  }
  return parseUploadResult<T>(result);
}

/** Только для тестов: сброс single-flight состояния. */
export function __resetRefreshStateForTests(): void {
  refreshInFlight = null;
}
