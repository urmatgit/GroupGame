import { ru } from '@/i18n/ru';

/**
 * Утилиты для плоских каталогов локалей (en/ky).
 *
 * Мобильный i18n по AGENTS.md §5: `ru.ts` — вложенный источник,
 * `locales/{en,ky}.ts` — плоские каталоги 1:1 по ключам + отдельные карты функций
 * для параметризованных строк. Непереведённые строки наследуют русский текст.
 */

export type FlatStrings = Record<string, string>;
export type FlatFunctions = Record<string, (...args: never[]) => string>;

function isFunctionString(value: unknown): value is (...args: never[]) => string {
  return typeof value === 'function';
}

export function flattenStrings(source: unknown, prefix = ''): FlatStrings {
  const result: FlatStrings = {};
  if (!source || typeof source !== 'object') return result;
  for (const [key, value] of Object.entries(source as Record<string, unknown>)) {
    const path = prefix ? `${prefix}.${key}` : key;
    if (typeof value === 'string') {
      result[path] = value;
    } else if (Array.isArray(value)) {
      if (value.every((item) => typeof item === 'string')) {
        value.forEach((item, index) => {
          result[`${path}.${index}`] = item as string;
        });
      }
    } else if (value && typeof value === 'object') {
      Object.assign(result, flattenStrings(value, path));
    }
  }
  return result;
}

export function flattenFunctions(source: unknown, prefix = ''): FlatFunctions {
  const result: FlatFunctions = {};
  if (!source || typeof source !== 'object') return result;
  for (const [key, value] of Object.entries(source as Record<string, unknown>)) {
    const path = prefix ? `${prefix}.${key}` : key;
    if (isFunctionString(value)) {
      result[path] = value;
    } else if (value && typeof value === 'object' && !Array.isArray(value)) {
      Object.assign(result, flattenFunctions(value, path));
    }
  }
  return result;
}

/** Русские строки-каталог для en/ky + fallback непереведённых ключей. */
export const ruStrings: FlatStrings = flattenStrings(ru);
export const ruFunctions: FlatFunctions = flattenFunctions(ru);

/** Базовый каталог: русский текст как fallback для ещё не переведённых строк. */
export function buildCatalog(translations: FlatStrings): FlatStrings {
  return { ...ruStrings, ...translations };
}

/** Карты функций: переведённые функции + русские fallback. */
export function buildFunctionCatalog(
  translations: Record<string, (...args: never[]) => string>,
): FlatFunctions {
  return { ...ruFunctions, ...translations };
}
