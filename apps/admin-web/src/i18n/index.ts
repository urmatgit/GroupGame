import { ru as ruSource, type Dictionary } from './ru';
import { en } from './locales/en';
import { ky } from './locales/ky';

export type AppLocale = 'ru' | 'en' | 'ky';

const STORAGE_KEY = 'groupgame.web.locale';


const LOCALE_TAGS: Record<AppLocale, string> = {
  ru: 'ru-RU',
  ky: 'ky-KG',
  en: 'en-US',
};

export const LOCALE_LABELS: Record<AppLocale, string> = {
  ru: 'Русский',
  ky: 'Кыргызча',
  en: 'English',
};

function isLocale(value: unknown): value is AppLocale {
  return value === 'ru' || value === 'ky' || value === 'en';
}

export function hasStoredLocale(): boolean {
  try {
    return isLocale(window.localStorage.getItem(STORAGE_KEY));
  } catch {
    return false;
  }
}

export function readStoredLocale(): AppLocale {
  try {
    const stored = window.localStorage.getItem(STORAGE_KEY);
    if (isLocale(stored)) return stored;
  } catch {
    // localStorage недоступен — используем русский.
  }
  return 'ru';
}

function hydrate(flat: Record<string, string>): Record<string, unknown> {
  const nested: Record<string, unknown> = {};
  for (const [path, value] of Object.entries(flat)) {
    const segments = path.split('.');
    let current: Record<string, unknown> = nested;
    for (let index = 0; index < segments.length - 1; index += 1) {
      const segment = segments[index];
      const next = current[segment];
      if (!next || typeof next !== 'object') current[segment] = {};
      current = current[segment] as Record<string, unknown>;
    }
    current[segments[segments.length - 1]] = value;
  }
  return nested;
}

const HYDRATED: Record<Exclude<AppLocale, 'ru'>, Record<string, unknown>> = {
  en: hydrate(en),
  ky: hydrate(ky),
};

let activeLocale: AppLocale = readStoredLocale();
let activeDictionary: Record<string, unknown> | null =
  activeLocale === 'ru' ? null : HYDRATED[activeLocale];

/**
 * Активный словарь. Компоненты по-прежнему импортируют `ru` (историческое имя),
 * а Proxy подставляет строки выбранного языка; недостающие ключи падают в русский.
 */
export const ru = new Proxy(ruSource as Dictionary, {
  get(target, property, receiver) {
    if (activeDictionary && typeof property === 'string') {
      const localized = activeDictionary[property];
      if (localized !== undefined) return localized;
    }
    return Reflect.get(target, property, receiver);
  },
}) as Dictionary;

export const t = ru;

export function getLocale(): AppLocale {
  return activeLocale;
}

export function getLocaleTag(): string {
  return LOCALE_TAGS[activeLocale];
}

export function setLocale(locale: AppLocale): void {
  activeLocale = locale;
  activeDictionary = locale === 'ru' ? null : HYDRATED[locale];
  try {
    window.localStorage.setItem(STORAGE_KEY, locale);
  } catch {
    // игнорируем недоступный localStorage
  }
  document.documentElement.lang = locale;
}

/** Применяет сохранённый язык к <html lang> при старте приложения. */
export function applyStoredLocale(): void {
  setLocale(activeLocale);
}

export type { Dictionary };
