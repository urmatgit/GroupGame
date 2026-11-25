import { describe, expect, it } from 'vitest';
import { buildQueryString, normalizeQuery } from '@/lib/query';

describe('сериализация query-параметров', () => {
  it('пропускает пустые значения и сериализует числа/булевы', () => {
    expect(
      buildQueryString({
        page: 2,
        pageSize: 20,
        search: '',
        status: undefined,
        role: null,
        freeOnly: true,
        archived: false,
      }),
    ).toBe('?page=2&pageSize=20&freeOnly=true&archived=false');
  });

  it('пустой query даёт пустую строку', () => {
    expect(buildQueryString(undefined)).toBe('');
    expect(buildQueryString({ search: '', page: undefined })).toBe('');
  });

  it('массивы передаются повторяющимися параметрами', () => {
    expect(buildQueryString({ status: ['New', 'InReview'] })).toBe(
      '?status=New&status=InReview',
    );
    expect(buildQueryString({ status: [] })).toBe('');
  });

  it('нормализация убирает null/undefined, но сохраняет 0 и false', () => {
    expect(normalizeQuery({ a: undefined, b: null, c: '', d: 0, e: false })).toEqual({
      d: '0',
      e: 'false',
    });
  });

  it('кодирует спецсимволы в значениях', () => {
    expect(buildQueryString({ search: 'Иван Петров' })).toBe(
      '?search=%D0%98%D0%B2%D0%B0%D0%BD+%D0%9F%D0%B5%D1%82%D1%80%D0%BE%D0%B2',
    );
  });
});
