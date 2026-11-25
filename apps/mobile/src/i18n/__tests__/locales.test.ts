import { ru } from '../ru';
import { en, enFunctions } from '../locales/en';
import { ky, kyFunctions } from '../locales/ky';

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

const ruFlat = flatten(ru);
const ruStringKeys = Object.keys(ruFlat)
  .filter((key) => typeof ruFlat[key] !== 'function')
  .sort();
const ruFunctionKeys = Object.keys(ruFlat)
  .filter((key) => typeof ruFlat[key] === 'function')
  .sort();

const catalogues: Array<[string, Record<string, unknown>, Record<string, (...args: any[]) => string>]> = [
  ['en', en, enFunctions],
  ['ky', ky, kyFunctions],
];

describe('локали мобильного приложения', () => {
  it.each(catalogues)('%s содержит те же ключи и функции, что ru', (_language, catalog, functions) => {
    expect(Object.keys(catalog).sort()).toEqual(ruStringKeys);
    expect(Object.keys(functions).sort()).toEqual(ruFunctionKeys);
  });

  it.each(catalogues)('%s не содержит пустых строк', (language, catalog) => {
    for (const key of ruStringKeys) {
      const value = catalog[key];
      if (typeof value === 'string') {
        expect(`${language}:${key}:${value.trim().length > 0}`).toBe(`${language}:${key}:true`);
      }
    }
  });

  it('функции переводятся и сохраняют вид аргументов', () => {
    expect(enFunctions['dateTime.minutesAgo']!(3)).toContain('3');
    expect(kyFunctions['dateTime.minutesAgo']!(3)).toContain('3');
    expect(enFunctions['notifications.countBadge']!(150)).toBe('99+');
  });
});
