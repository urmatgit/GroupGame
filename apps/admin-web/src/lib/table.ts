/** Утилиты таблиц: сортировка, пагинация, определение диапазона строк. */

export type SortDirection = 'asc' | 'desc';

export interface SortState {
  key: string;
  direction: SortDirection;
}

function normalize(value: unknown): string | number | null {
  if (value === null || value === undefined) return null;
  if (typeof value === 'number') return value;
  if (typeof value === 'boolean') return value ? 1 : 0;
  if (value instanceof Date) return value.getTime();
  return String(value).toLocaleLowerCase('ru-RU');
}

/** Сравнение значений: null/undefined — всегда в конце; числа — численно; строки — localeCompare. */
export function compareValues(a: unknown, b: unknown): number {
  const left = normalize(a);
  const right = normalize(b);

  if (left === null && right === null) return 0;
  if (left === null) return 1;
  if (right === null) return -1;
  if (typeof left === 'number' && typeof right === 'number') return left - right;
  return String(left).localeCompare(String(right), 'ru-RU');
}

/** Стабильная сортировка (не мутирует исходный массив). null/undefined — всегда в конце. */
export function sortRows<T>(
  rows: readonly T[],
  getValue: (row: T) => unknown,
  direction: SortDirection,
): T[] {
  const factor = direction === 'asc' ? 1 : -1;
  return rows
    .map((row, index) => ({ row, index }))
    .sort((a, b) => {
      const left = getValue(a.row);
      const right = getValue(b.row);
      const leftEmpty = left === null || left === undefined;
      const rightEmpty = right === null || right === undefined;
      if (leftEmpty || rightEmpty) {
        if (leftEmpty && rightEmpty) return a.index - b.index;
        return leftEmpty ? 1 : -1;
      }
      const compared = compareValues(left, right);
      if (compared !== 0) return compared * factor;
      return a.index - b.index;
    })
    .map((item) => item.row);
}

/** Цикл клика по заголовку: нет сортировки → asc → desc → нет сортировки. */
export function nextSort(current: SortState | null, key: string): SortState | null {
  if (!current || current.key !== key) return { key, direction: 'asc' };
  if (current.direction === 'asc') return { key, direction: 'desc' };
  return null;
}

export function totalPages(totalCount: number, pageSize: number): number {
  if (pageSize <= 0) return 1;
  return Math.max(1, Math.ceil(totalCount / pageSize));
}

export function clampPage(page: number, pages: number): number {
  if (!Number.isFinite(page) || page < 1) return 1;
  return Math.min(Math.floor(page), Math.max(1, pages));
}

export function paginateRows<T>(rows: readonly T[], page: number, pageSize: number): T[] {
  if (pageSize <= 0) return [...rows];
  const safePage = clampPage(page, totalPages(rows.length, pageSize));
  const start = (safePage - 1) * pageSize;
  return rows.slice(start, start + pageSize);
}

export interface PageRange {
  from: number;
  to: number;
  total: number;
}

/** Диапазон отображаемых записей: «1–20 из 42». */
export function pageRange(page: number, pageSize: number, totalCount: number): PageRange {
  if (totalCount <= 0) return { from: 0, to: 0, total: 0 };
  const pages = totalPages(totalCount, pageSize);
  const safePage = clampPage(page, pages);
  const from = (safePage - 1) * pageSize + 1;
  const to = Math.min(safePage * pageSize, totalCount);
  return { from, to, total: totalCount };
}

/** Извлекает сортируемое значение по «пути» вида `user.lastName`. */
export function getByPath(row: unknown, path: string): unknown {
  return path.split('.').reduce<unknown>((accumulator, key) => {
    if (accumulator && typeof accumulator === 'object') {
      return (accumulator as Record<string, unknown>)[key];
    }
    return undefined;
  }, row);
}

/** Номера страниц для пагинатора: [1, 'ellipsis', 4, 5, 6, 'ellipsis', 20]. */
export function pageItems(current: number, pages: number): Array<number | 'ellipsis'> {
  if (pages <= 7) return Array.from({ length: pages }, (_, index) => index + 1);

  const safeCurrent = clampPage(current, pages);
  const items: Array<number | 'ellipsis'> = [1];
  const start = Math.max(2, safeCurrent - 1);
  const end = Math.min(pages - 1, safeCurrent + 1);

  if (start > 2) items.push('ellipsis');
  for (let page = start; page <= end; page += 1) items.push(page);
  if (end < pages - 1) items.push('ellipsis');
  items.push(pages);
  return items;
}
