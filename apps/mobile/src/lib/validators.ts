import type { ComplaintCategory, GameVisibility, TemplateRecurrence } from '@/api/types';
import { strings } from '@/i18n';
import { isValidDateKey, isValidTimeValue } from '@/lib/filters';
import {
  getDeviceTimeZone,
  todayDateKey,
  zonedTimeToUtc,
} from '@/lib/datetime';

export type ValidationErrors = Record<string, string>;

const v = strings.validation;

export function isValid(errors: ValidationErrors): boolean {
  return Object.keys(errors).length === 0;
}

export function firstError(errors: ValidationErrors): string | null {
  const keys = Object.keys(errors);
  const first = keys[0];
  return first ? errors[first] ?? null : null;
}

export const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/;
const PHONE_RE = /^\+?[\d\s()-]{10,20}$/;

export function validateEmail(value: string): string | null {
  const email = value.trim();
  if (email.length === 0) return v.required;
  if (!EMAIL_RE.test(email)) return v.email;
  return null;
}

export function validatePassword(value: string): string | null {
  if (value.length === 0) return v.required;
  if (value.length < 8) return v.passwordLength;
  if (!/[A-Za-zА-Яа-я]/.test(value) || !/\d/.test(value)) return v.passwordStrength;
  return null;
}

export function validatePasswordConfirm(password: string, confirm: string): string | null {
  if (confirm.length === 0) return v.required;
  if (password !== confirm) return v.passwordMismatch;
  return null;
}

export function validateName(value: string): string | null {
  const name = value.trim();
  if (name.length === 0) return v.required;
  if (name.length < 2) return v.nameLength;
  if (name.length > 60) return v.nameTooLong;
  return null;
}

export function validatePhone(value: string): string | null {
  const phone = value.trim();
  if (phone.length === 0) return null;
  if (!PHONE_RE.test(phone)) return v.phone;
  return null;
}

function put(errors: ValidationErrors, field: string, message: string | null): void {
  if (message) errors[field] = message;
}

// --- Auth ---------------------------------------------------------------------

export type LoginFormInput = { email: string; password: string };

export function validateLoginForm(input: LoginFormInput): ValidationErrors {
  const errors: ValidationErrors = {};
  put(errors, 'email', validateEmail(input.email));
  put(errors, 'password', input.password.length === 0 ? v.required : null);
  return errors;
}

export type RegisterFormInput = {
  firstName: string;
  lastName: string;
  email: string;
  password: string;
  confirmPassword: string;
  acceptTerms: boolean;
  cityId?: string | null;
};

export function validateRegisterForm(input: RegisterFormInput): ValidationErrors {
  const errors: ValidationErrors = {};
  put(errors, 'firstName', validateName(input.firstName));
  put(errors, 'lastName', validateName(input.lastName));
  put(errors, 'email', validateEmail(input.email));
  put(errors, 'password', validatePassword(input.password));
  put(errors, 'confirmPassword', validatePasswordConfirm(input.password, input.confirmPassword));
  if (!input.acceptTerms) errors.acceptTerms = v.termsRequired;
  return errors;
}

export type ResetPasswordFormInput = {
  email: string;
  token: string;
  newPassword: string;
  confirmPassword: string;
};

export function validateResetPasswordForm(input: ResetPasswordFormInput): ValidationErrors {
  const errors: ValidationErrors = {};
  put(errors, 'email', validateEmail(input.email));
  put(errors, 'token', input.token.trim().length === 0 ? v.tokenRequired : null);
  put(errors, 'newPassword', validatePassword(input.newPassword));
  put(errors, 'confirmPassword', validatePasswordConfirm(input.newPassword, input.confirmPassword));
  return errors;
}

export type ProfileFormInput = {
  firstName: string;
  lastName: string;
  phoneNumber: string;
  cityId?: string | null;
};

export function validateProfileForm(input: ProfileFormInput): ValidationErrors {
  const errors: ValidationErrors = {};
  put(errors, 'firstName', validateName(input.firstName));
  put(errors, 'lastName', validateName(input.lastName));
  put(errors, 'phoneNumber', validatePhone(input.phoneNumber));
  return errors;
}

// --- Игры ---------------------------------------------------------------------

export type GameFormValues = {
  sportId: string;
  name: string;
  levelId: string;
  venueMode: 'venue' | 'custom';
  venueId: string;
  customAddress: string;
  /** YYYY-MM-DD локальная дата */
  date: string;
  /** HH:mm локальное время */
  time: string;
  durationMinutes: number;
  maxPlayers: number;
  priceAmount: string;
  visibility: GameVisibility;
  cancellationDeadlineHours: number;
  description: string;
  rules: string;
};

export type GameFormValidationOptions = {
  now?: Date;
  timeZone?: string;
};

export function validateGameForm(
  values: GameFormValues,
  options: GameFormValidationOptions = {},
): ValidationErrors {
  const errors: ValidationErrors = {};
  if (!values.sportId) errors.sportId = v.sportRequired;
  const name = values.name.trim();
  if (name.length < 3 || name.length > 80) errors.name = v.gameName;
  if (values.venueMode === 'venue') {
    if (!values.venueId) errors.venueId = v.placeRequired;
  } else if (values.customAddress.trim().length < 3) {
    errors.customAddress = v.placeRequired;
  }
  if (!isValidDateKey(values.date)) errors.date = v.dateRequired;
  if (!isValidTimeValue(values.time)) errors.time = v.timeRequired;
  if (!errors.date && !errors.time) {
    const timeZone = options.timeZone ?? getDeviceTimeZone();
    const start = zonedTimeToUtc(values.date, values.time, timeZone);
    const now = options.now ?? new Date();
    if (!start || start.getTime() < now.getTime() + 5 * 60_000) {
      errors.date = v.dateInPast;
    }
  }
  if (!Number.isFinite(values.durationMinutes) || values.durationMinutes < 30 || values.durationMinutes > 480) {
    errors.durationMinutes = v.durationRange;
  }
  if (!Number.isFinite(values.maxPlayers) || values.maxPlayers < 2 || values.maxPlayers > 50) {
    errors.maxPlayers = v.maxPlayersRange;
  }
  const price = Number(values.priceAmount.replace(',', '.'));
  if (values.priceAmount.trim().length === 0) {
    errors.priceAmount = v.required;
  } else if (!Number.isFinite(price)) {
    errors.priceAmount = v.priceInvalid;
  } else if (price < 0 || price > 100_000) {
    errors.priceAmount = v.priceRange;
  }
  if (values.description.trim().length > 2000) errors.description = v.descriptionTooLong;
  if (values.rules.trim().length > 2000) errors.rules = v.rulesTooLong;
  return errors;
}

// --- Шаблоны ------------------------------------------------------------------

export type TemplateFormValues = {
  name: string;
  sportId: string;
  levelId: string;
  venueId: string;
  recurrence: TemplateRecurrence;
  /** 1..7, где 1 — понедельник */
  daysOfWeek: number[];
  startDate: string;
  endMode: 'date' | 'count';
  endDate: string;
  occurrences: number;
  startTime: string;
  durationMinutes: number;
  maxPlayers: number;
  priceAmount: string;
};

export function validateTemplateForm(
  values: TemplateFormValues,
  options: { now?: Date; timeZone?: string } = {},
): ValidationErrors {
  const errors: ValidationErrors = {};
  const name = values.name.trim();
  if (name.length < 3 || name.length > 80) errors.name = v.gameName;
  if (!values.sportId) errors.sportId = v.sportRequired;
  if (!isValidDateKey(values.startDate)) {
    errors.startDate = v.dateRequired;
  } else {
    const today = todayDateKey(options.timeZone ?? getDeviceTimeZone(), options.now ?? new Date());
    if (values.startDate < today) errors.startDate = v.dateInPast;
  }
  if (values.recurrence === 'SelectedDays') {
    const days = values.daysOfWeek.filter((day) => day >= 1 && day <= 7);
    if (days.length === 0) errors.daysOfWeek = v.daysRequired;
  }
  if (!isValidTimeValue(values.startTime)) errors.startTime = v.timeRequired;
  if (values.endMode === 'date') {
    if (!isValidDateKey(values.endDate)) {
      errors.endDate = v.endDateRequired;
    } else if (isValidDateKey(values.startDate) && values.endDate <= values.startDate) {
      errors.endDate = v.endDateBeforeStart;
    }
  } else if (!Number.isFinite(values.occurrences) || values.occurrences < 1 || values.occurrences > 52) {
    errors.occurrences = v.occurrencesRange;
  }
  if (!Number.isFinite(values.durationMinutes) || values.durationMinutes < 30 || values.durationMinutes > 480) {
    errors.durationMinutes = v.durationRange;
  }
  if (!Number.isFinite(values.maxPlayers) || values.maxPlayers < 2 || values.maxPlayers > 50) {
    errors.maxPlayers = v.maxPlayersRange;
  }
  const price = Number(values.priceAmount.replace(',', '.'));
  if (values.priceAmount.trim().length === 0) {
    errors.priceAmount = v.required;
  } else if (!Number.isFinite(price)) {
    errors.priceAmount = v.priceInvalid;
  } else if (price < 0 || price > 100_000) {
    errors.priceAmount = v.priceRange;
  }
  return errors;
}

// --- Жалоба и оценки ------------------------------------------------------------

export type ReportFormValues = {
  category: ComplaintCategory | '';
  description: string;
};

export function validateReportForm(values: ReportFormValues): ValidationErrors {
  const errors: ValidationErrors = {};
  if (!values.category) errors.category = v.categoryRequired;
  const description = values.description.trim();
  if (description.length < 10) errors.description = v.descriptionMin;
  if (description.length > 1000) errors.description = v.descriptionTooLongReport;
  return errors;
}

export type RatingsFormValues = {
  /** userId -> 1..5, 0 = не выбрано */
  scores: Record<string, number>;
  comment: string;
};

export function validateRatingsForm(values: RatingsFormValues): ValidationErrors {
  const errors: ValidationErrors = {};
  const chosen = Object.values(values.scores).filter((score) => score >= 1 && score <= 5);
  if (chosen.length === 0) errors.scores = v.ratingRequired;
  if (values.comment.trim().length > 500) errors.comment = v.descriptionTooLong;
  return errors;
}

export function validateForgotForm(input: { email: string }): ValidationErrors {
  const errors: ValidationErrors = {};
  put(errors, 'email', validateEmail(input.email));
  return errors;
}
