/** Единый тип ошибки API (RFC 7807 ProblemDetails + сетевые сбои). */
export interface ApiErrorInit {
  status: number;
  code: string;
  message: string;
  errors?: Record<string, string[]>;
  traceId?: string;
  cause?: unknown;
}

export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly errors?: Record<string, string[]>;
  readonly traceId?: string;

  constructor(init: ApiErrorInit) {
    super(init.message, init.cause !== undefined ? { cause: init.cause } : undefined);
    this.name = 'ApiError';
    this.status = init.status;
    this.code = init.code;
    this.errors = init.errors;
    this.traceId = init.traceId;
  }

  get isNetworkError(): boolean {
    return this.status === 0;
  }

  get isUnauthorized(): boolean {
    return this.status === 401;
  }

  get isForbidden(): boolean {
    return this.status === 403;
  }

  get isNotFound(): boolean {
    return this.status === 404;
  }

  /** Плоский список сообщений валидации полей. */
  get fieldMessages(): string[] {
    if (!this.errors) return [];
    return Object.values(this.errors).flat().filter((message) => message.trim() !== '');
  }
}

export function isApiError(value: unknown): value is ApiError {
  return value instanceof ApiError;
}

/** Достаёт человекочитаемое сообщение из любой ошибки (ApiError, Error, unknown). */
export function getErrorMessage(error: unknown, fallback = 'Произошла непредвиденная ошибка'): string {
  if (isApiError(error)) {
    if (error.fieldMessages.length > 0) return error.fieldMessages.join('; ');
    return error.message || fallback;
  }
  if (error instanceof Error && error.message) return error.message;
  return fallback;
}

const STATUS_MESSAGES: Record<number, string> = {
  400: 'Некорректный запрос',
  401: 'Требуется авторизация',
  403: 'Недостаточно прав',
  404: 'Запись не найдена',
  409: 'Конфликт данных',
  422: 'Операция невозможна',
  429: 'Слишком много запросов',
  500: 'Внутренняя ошибка сервера',
  502: 'Сервер недоступен',
  503: 'Сервис временно недоступен',
};

export function statusMessage(status: number): string {
  return STATUS_MESSAGES[status] ?? `Ошибка HTTP ${status}`;
}
