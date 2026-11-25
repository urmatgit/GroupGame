export type QueryValue = string | number | boolean | null | undefined;
export type QueryParams = Record<string, QueryValue | QueryValue[]>;
export type QueryRecord = Record<string, string | string[]>;

/**
 * Нормализует значения query-параметров: убирает пустые (undefined/null/'') значения,
 * приводит числа и булевы к строкам, массивы оставляет массивами строк.
 */
export function normalizeQuery(params?: object): QueryRecord {
  const result: QueryRecord = {};
  if (!params) return result;
  const entries = Object.entries(params) as Array<[string, QueryValue | QueryValue[]]>;

  for (const [key, raw] of entries) {
    if (raw === undefined || raw === null) continue;

    if (Array.isArray(raw)) {
      const values = raw
        .filter((value): value is string | number | boolean => value !== undefined && value !== null)
        .map(String)
        .filter((value) => value !== '');
      if (values.length > 0) result[key] = values;
      continue;
    }

    if (typeof raw === 'boolean') {
      result[key] = String(raw);
      continue;
    }

    const value = String(raw);
    if (value !== '') result[key] = value;
  }

  return result;
}

/**
 * Сериализует query-объект в строку, начинающуюся с `?`, либо в пустую строку.
 * Массивы передаются повторяющимися параметрами: `status=New&status=InReview`.
 */
export function buildQueryString(params?: object): string {
  const normalized = normalizeQuery(params);
  const search = new URLSearchParams();

  for (const [key, value] of Object.entries(normalized)) {
    if (Array.isArray(value)) {
      for (const item of value) search.append(key, item);
    } else {
      search.append(key, value);
    }
  }

  const serialized = search.toString();
  return serialized ? `?${serialized}` : '';
}

/** Возвращает первое значение параметра (удобно для мок-роутера). */
export function firstQueryValue(record: QueryRecord, key: string): string | undefined {
  const value = record[key];
  return Array.isArray(value) ? value[0] : value;
}
