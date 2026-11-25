import { ru, type Strings } from './ru';

export type Language = 'ru';

export const defaultLanguage: Language = 'ru';

const dictionaries: Record<Language, Strings> = { ru };

/** Текущий словарь. При добавлении языков достаточно расширить `dictionaries`. */
export const strings: Strings = dictionaries[defaultLanguage];

export function getStrings(language: Language = defaultLanguage): Strings {
  return dictionaries[language] ?? ru;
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
export function pluralByKey(
  count: number,
  key: keyof Strings['plural'],
): string {
  return plural(count, strings.plural[key]);
}

export * from './ru';
