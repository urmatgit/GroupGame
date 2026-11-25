import { ApiError } from '@/api/client';
import { strings } from '@/i18n';

export type DescribedError = {
  code: string;
  message: string;
  fieldErrors: string[];
  canRetry: boolean;
  isNetworkError: boolean;
};

const CODE_MESSAGES: Record<string, string> = {
  UNAUTHORIZED: strings.errors.UNAUTHORIZED,
  FORBIDDEN: strings.errors.FORBIDDEN,
  NOT_FOUND: strings.errors.NOT_FOUND,
  VALIDATION_ERROR: strings.errors.VALIDATION_ERROR,
  CONFLICT: strings.errors.CONFLICT,
  SLOT_UNAVAILABLE: strings.errors.SLOT_UNAVAILABLE,
  ALREADY_JOINED: strings.errors.ALREADY_JOINED,
  BLACKLISTED: strings.errors.BLACKLISTED,
  CANCELLATION_DEADLINE_PASSED: strings.errors.CANCELLATION_DEADLINE_PASSED,
  ENTITLEMENT_REQUIRED: strings.errors.ENTITLEMENT_REQUIRED,
  GAME_NOT_JOINABLE: strings.errors.GAME_NOT_JOINABLE,
  RATE_LIMITED: strings.errors.RATE_LIMITED,
  INTERNAL: strings.errors.INTERNAL,
  NETWORK: strings.errors.NETWORK,
  UNKNOWN: strings.errors.UNKNOWN,
};

export function getApiErrorCode(error: unknown): string | null {
  return error instanceof ApiError ? error.code : null;
}

export function getFieldErrors(error: unknown): Record<string, string[]> {
  return error instanceof ApiError ? error.fieldErrors : {};
}

export function flattenFieldErrors(fieldErrors: Record<string, string[]>): string[] {
  return Object.values(fieldErrors).flat().filter((message) => message.length > 0);
}

/** Человекочитаемое описание ошибки для error-state и уведомлений. */
export function describeError(error: unknown): DescribedError {
  if (error instanceof ApiError) {
    const known = CODE_MESSAGES[error.code];
    const detail = error.detail?.trim();
    const message = detail && detail.length > 0 ? detail : known ?? strings.errors.UNKNOWN;
    return {
      code: error.code,
      message,
      fieldErrors: flattenFieldErrors(error.fieldErrors),
      canRetry: error.isNetworkError || error.status >= 500,
      isNetworkError: error.isNetworkError,
    };
  }
  if (error instanceof Error) {
    return {
      code: 'UNKNOWN',
      message: strings.errors.UNKNOWN,
      fieldErrors: [],
      canRetry: true,
      isNetworkError: false,
    };
  }
  return {
    code: 'UNKNOWN',
    message: strings.errors.UNKNOWN,
    fieldErrors: [],
    canRetry: true,
    isNetworkError: false,
  };
}

export function describeErrorTitle(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.isNetworkError) return strings.errors.NETWORK;
    const known = CODE_MESSAGES[error.code];
    if (known) return known;
  }
  return strings.common.error;
}

/** Ошибка формы из ответа сервера (VALIDATION_ERROR с errors). */
export function serverFieldErrors(error: unknown): Record<string, string> {
  const raw = getFieldErrors(error);
  const result: Record<string, string> = {};
  for (const [field, messages] of Object.entries(raw)) {
    const first = messages.find((message) => message.length > 0);
    if (first) result[field] = first;
  }
  return result;
}

export function isEntitlementError(error: unknown): boolean {
  return getApiErrorCode(error) === 'ENTITLEMENT_REQUIRED';
}
