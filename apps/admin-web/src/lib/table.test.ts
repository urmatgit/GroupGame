import { describe, expect, it } from 'vitest';
import {
  clampPage,
  compareValues,
  nextSort,
  pageItems,
  pageRange,
  paginateRows,
  sortRows,
  totalPages,
} from '@/lib/table';

interface Row {
  id: string;
  name: string;
  score: number | null;
}

const rows: Row[] = [
  { id: 'a', name: 'Иван', score: 10 },
  { id: 'b', name: 'Анна', score: 30 },
  { id: 'c', name: 'Пётр', score: null },
  { id: 'd', name: 'Ольга', score: 20 },
];

describe('сортировка таблиц', () => {
  it('сортирует по возрастанию и убыванию, не мутируя исходный массив', () => {
    const asc = sortRows(rows, (row) => row.score, 'asc');
    expect(asc.map((row) => row.id)).toEqual(['a', 'd', 'b', 'c']);
    const desc = sortRows(rows, (row) => row.score, 'desc');
    expect(desc.map((row) => row.id)).toEqual(['b', 'd', 'a', 'c']);
    expect(rows.map((row) => row.id)).toEqual(['a', 'b', 'c', 'd']);
  });

  it('строки сортируются через localeCompare (русский алфавит)', () => {
    const sorted = sortRows(rows, (row) => row.name, 'asc');
    expect(sorted.map((row) => row.name)).toEqual(['Анна', 'Иван', 'Ольга', 'Пётр']);
  });

  it('null-значения уходят в конец при любом направлении', () => {
    expect(compareValues(null, 10)).toBe(1);
    expect(compareValues(10, null)).toBe(-1);
    expect(compareValues(null, null)).toBe(0);
    const desc = sortRows(rows, (row) => row.score, 'desc');
    expect(desc[desc.length - 1]?.id).toBe('c');
  });

  it('сортировка стабильна для равных значений', () => {
    const equal: Row[] = [
      { id: 'x', name: 'A', score: 5 },
      { id: 'y', name: 'B', score: 5 },
      { id: 'z', name: 'C', score: 5 },
    ];
    expect(sortRows(equal, (row) => row.score, 'asc').map((row) => row.id)).toEqual(['x', 'y', 'z']);
  });
});

describe('цикл сортировки', () => {
  it('нет сортировки → asc → desc → нет сортировки', () => {
    const first = nextSort(null, 'name');
    expect(first).toEqual({ key: 'name', direction: 'asc' });
    const second = nextSort(first, 'name');
    expect(second).toEqual({ key: 'name', direction: 'desc' });
    expect(nextSort(second, 'name')).toBeNull();
  });

  it('смена колонки начинает с asc', () => {
    expect(nextSort({ key: 'name', direction: 'desc' }, 'score')).toEqual({
      key: 'score',
      direction: 'asc',
    });
  });
});

describe('пагинация', () => {
  it('считает количество страниц и диапазон строк', () => {
    expect(totalPages(42, 20)).toBe(3);
    expect(totalPages(0, 20)).toBe(1);
    expect(pageRange(1, 20, 42)).toEqual({ from: 1, to: 20, total: 42 });
    expect(pageRange(2, 20, 42)).toEqual({ from: 21, to: 40, total: 42 });
    expect(pageRange(3, 20, 42)).toEqual({ from: 41, to: 42, total: 42 });
    expect(pageRange(1, 20, 0)).toEqual({ from: 0, to: 0, total: 0 });
  });

  it('ограничивает номер страницы допустимым диапазоном', () => {
    expect(clampPage(0, 3)).toBe(1);
    expect(clampPage(-5, 3)).toBe(1);
    expect(clampPage(2.7, 3)).toBe(2);
    expect(clampPage(9, 3)).toBe(3);
  });

  it('нарезает строки текущей страницы', () => {
    const items = Array.from({ length: 45 }, (_, index) => index + 1);
    expect(paginateRows(items, 1, 20)).toHaveLength(20);
    expect(paginateRows(items, 3, 20)).toEqual([41, 42, 43, 44, 45]);
    expect(paginateRows(items, 99, 20)).toEqual([41, 42, 43, 44, 45]);
  });

  it('строит номера страниц с многоточиями', () => {
    expect(pageItems(1, 5)).toEqual([1, 2, 3, 4, 5]);
    expect(pageItems(1, 20)).toEqual([1, 2, 'ellipsis', 20]);
    expect(pageItems(10, 20)).toEqual([1, 'ellipsis', 9, 10, 11, 'ellipsis', 20]);
    expect(pageItems(20, 20)).toEqual([1, 'ellipsis', 19, 20]);
  });
});
