import { describe, expect, it } from 'vitest';

import { ru } from '../ru';
import { en } from './en';
import { ky } from './ky';

function flatten(value: unknown, prefix = '', out: Record<string, unknown> = {}): Record<string, unknown> {
  if (value && typeof value === 'object' && !Array.isArray(value)) {
    for (const [key, nested] of Object.entries(value)) {
      flatten(nested, prefix ? `${prefix}.${key}` : key, out);
    }
  } else {
    out[prefix] = value;
  }
  return out;
}

const ruStrings = flatten(ru) as Record<string, string>;
const ruKeys = Object.keys(ruStrings).sort();

function placeholders(value: string): string[] {
  return [...value.matchAll(/\{[a-zA-Z0-9_]+\}/g)].map((match) => match[0]).sort();
}

describe('локали веб-приложения', () => {
  it.each([
    ['en', en],
    ['ky', ky],
  ])('%s содержит ровно те же ключи, что ru', (_language, catalog) => {
    expect(Object.keys(catalog).sort()).toEqual(ruKeys);
  });

  it.each([
    ['en', en],
    ['ky', ky],
  ])('%s не содержит пустых значений и сохраняет плейсхолдеры', (language, catalog) => {
    for (const key of ruKeys) {
      const value = catalog[key];
      expect(value, `${language}:${key}`).toBeTypeOf('string');
      expect(value.trim().length, `${language}:${key}`).toBeGreaterThan(0);
      expect(placeholders(value), `${language}:${key}`).toEqual(placeholders(ruStrings[key] ?? ''));
    }
  });

  it('переводы действительно отличаются от русского', () => {
    const sameAsRussian = ruKeys.filter(
      (key) => en[key] === ruStrings[key] && ky[key] === ruStrings[key] && !/Group Game|RUB|USD|EUR/.test(ruStrings[key] ?? ''),
    );
    expect(sameAsRussian.length).toBeLessThan(ruKeys.length * 0.1);
  });
});
