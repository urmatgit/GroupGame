import { useSyncExternalStore } from 'react';
import AsyncStorage from '@react-native-async-storage/async-storage';

import { ru, type Strings } from './ru';
import { en, enFunctions } from './locales/en';
import { ky, kyFunctions } from './locales/ky';

export type Language = 'ru' | 'ky' | 'en';

export const LANGUAGES: readonly Language[] = ['ru', 'ky', 'en'];

/** Названия языков показываем всегда на самом языке — так их узнаёт любой пользователь. */
export const LANGUAGE_LABELS: Record<Language, string> = {
  ru: 'Русский',
  ky: 'Кыргызча',
  en: 'English',
};

const LANGUAGE_TAGS: Record<Language, string> = {
  ru: 'ru-RU',
  ky: 'ky-KG',
  en: 'en-US',
};

const STORAGE_KEY = 'groupgame.mobile.language';

const FLAT_BY_LANGUAGE: Record<Exclude<Language, 'ru'>, Record<string, any>> = { en, ky };
const FUNCTIONS_BY_LANGUAGE: Record<Exclude<Language, 'ru'>, Record<string, (...args: any[]) => string>> = {
  en: enFunctions,
  ky: kyFunctions,
};

function isLanguage(value: unknown): value is Language {
  return value === 'ru' || value === 'ky' || value === 'en';
}

function hydrate(flat: Record<string, any>): Record<string, any> {
  const nested: Record<string, any> = {};
  for (const [path, value] of Object.entries(flat)) {
    const segments = path.split('.');
    let current: Record<string, any> = nested;
    for (let index = 0; index < segments.length - 1; index += 1) {
      const segment = segments[index]!;
      if (!current[segment] || typeof current[segment] !== 'object') current[segment] = {};
      current = current[segment] as Record<string, any>;
    }
    current[segments[segments.length - 1]!] = value;
  }
  return nested;
}

function attachFunctions(dictionary: Record<string, any>, functions: Record<string, (...args: any[]) => string>) {
  for (const [path, fn] of Object.entries(functions)) {
    const segments = path.split('.');
    let current: Record<string, any> = dictionary;
    for (let index = 0; index < segments.length - 1; index += 1) {
      const segment = segments[index]!;
      if (!current[segment] || typeof current[segment] !== 'object') current[segment] = {};
      current = current[segment] as Record<string, any>;
    }
    current[segments[segments.length - 1]!] = fn;
  }
  return dictionary;
}

function buildDictionary(language: Exclude<Language, 'ru'>): Record<string, any> {
  return attachFunctions(hydrate(FLAT_BY_LANGUAGE[language]), FUNCTIONS_BY_LANGUAGE[language]);
}

const HYDRATED: Record<Exclude<Language, 'ru'>, Record<string, any>> = {
  en: buildDictionary('en'),
  ky: buildDictionary('ky'),
};

let activeLanguage: Language = 'ru';
let activeDictionary: Record<string, any> | null = null;
const listeners = new Set<() => void>();

/**
 * Активный словарь. Историческое имя `strings` сохранено: Proxy подставляет строки
 * выбранного языка, а недостающие ключи падают в русский словарь.
 */
export const strings: Strings = new Proxy(ru as unknown as Strings, {
  get(target, property, receiver) {
    if (activeDictionary && typeof property === 'string') {
      const localized = activeDictionary[property];
      if (localized !== undefined) return localized;
    }
    return Reflect.get(target as object, property, receiver);
  },
}) as Strings;

export function getLanguage(): Language {
  return activeLanguage;
}

export function languageTag(): string {
  return LANGUAGE_TAGS[activeLanguage];
}

export function setLanguage(language: Language): void {
  if (!isLanguage(language)) return;
  if (activeLanguage === language && activeDictionary !== null) return;
  activeLanguage = language;
  activeDictionary = language === 'ru' ? null : HYDRATED[language];
  void AsyncStorage.setItem(STORAGE_KEY, language).catch(() => undefined);
  listeners.forEach((listener) => listener());
}

function subscribeLanguage(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

/** Применяет сохранённый язык при старте приложения. */
export async function loadStoredLanguage(): Promise<Language> {
  try {
    const stored = await AsyncStorage.getItem(STORAGE_KEY);
    if (isLanguage(stored)) {
      activeLanguage = stored;
      activeDictionary = stored === 'ru' ? null : HYDRATED[stored];
      listeners.forEach((listener) => listener());
    }
  } catch {
    // AsyncStorage недоступен — остаёмся на русском.
  }
  return activeLanguage;
}

/** React-хук: язык + перерисовка при смене. */
export function useLanguage(): Language {
  return useSyncExternalStore(subscribeLanguage, getLanguage, getLanguage);
}

export function getStrings(language: Language = activeLanguage): Strings {
  return language === 'ru' ? (ru as unknown as Strings) : (HYDRATED[language] as unknown as Strings);
}

/** Русские формы множественного числа: plural(3, ['игрок','игрока','игроков']) */
export function plural(count: number, forms: readonly [string, string, string]): string {
  const n = Math.abs(Math.round(count));
  const n10 = n % 10;
  const n100 = n % 100;
  if (n10 === 1 && n100 !== 11) return forms[0];
  if (n10 >= 2 && n10 <= 4 && (n100 < 12 || n100 > 14)) return forms[1];
  return forms[2];
}

/** plural для ключей из словаря: plural(2, strings.plural.players) */
export function pluralByKey(count: number, key: keyof Strings['plural']): string {
  return plural(count, strings.plural[key]);
}

export * from './ru';
