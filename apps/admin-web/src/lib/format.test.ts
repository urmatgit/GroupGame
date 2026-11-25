import { describe, expect, it } from 'vitest';
import {
  formatCount,
  formatDate,
  formatDateTime,
  formatDuration,
  formatMoney,
  formatNumber,
  formatPercent,
  initials,
  pluralRu,
} from '@/lib/format';

const nbspToSpace = (value: string): string => value.replace(/\u00A0/g, ' ').replace(/\u202F/g, ' ');

describe('форматирование денег', () => {
  it('форматирует рубли с символом валюты', () => {
    const value = nbspToSpace(formatMoney(500, 'RUB'));
    expect(value).toContain('500');
    expect(value).toContain('₽');
  });

  it('добавляет копейки только при дробной сумме', () => {
    expect(nbspToSpace(formatMoney(499.5, 'RUB'))).toContain('499,50');
    expect(nbspToSpace(formatMoney(500, 'RUB'))).not.toContain(',00');
  });

  it('возвращает прочерк для отсутствующей суммы', () => {
    expect(formatMoney(null)).toBe('—');
    expect(formatMoney(undefined)).toBe('—');
  });
});

describe('форматирование дат', () => {
  it('форматирует дату и время в указанном часовом поясе', () => {
    const value = nbspToSpace(formatDateTime('2026-11-25T12:00:00Z', 'Europe/Moscow'));
    expect(value).toContain('25.11.2026');
    expect(value).toContain('15:00');
  });

  it('некорректная дата → прочерк', () => {
    expect(formatDate('not-a-date')).toBe('—');
    expect(formatDateTime(null)).toBe('—');
  });
});

describe('числа, проценты и длительности', () => {
  it('форматирует числа с разделителями разрядов', () => {
    expect(nbspToSpace(formatNumber(1234.5, 1))).toBe('1 234,5');
    expect(formatNumber(null)).toBe('—');
  });

  it('переводит долю в проценты', () => {
    expect(formatPercent(0.856, 0)).toBe('86%');
    expect(formatPercent(1)).toBe('100%');
    expect(formatPercent(null)).toBe('—');
  });

  it('форматирует длительность в часы и минуты', () => {
    expect(formatDuration(45)).toBe('45 мин');
    expect(formatDuration(60)).toBe('1 ч');
    expect(formatDuration(90)).toBe('1 ч 30 мин');
    expect(formatDuration(0)).toBe('—');
  });
});

describe('русские склонения и инициалы', () => {
  it('склоняет существительные по правилам русского языка', () => {
    const forms: [string, string, string] = ['игра', 'игры', 'игр'];
    expect(pluralRu(1, forms)).toBe('игра');
    expect(pluralRu(2, forms)).toBe('игры');
    expect(pluralRu(5, forms)).toBe('игр');
    expect(pluralRu(11, forms)).toBe('игр');
    expect(pluralRu(21, forms)).toBe('игра');
    expect(formatCount(3, forms)).toBe('3 игры');
  });

  it('строит инициалы для аватара', () => {
    expect(initials('Иван', 'Петров')).toBe('ИП');
    expect(initials('анна', null)).toBe('А');
    expect(initials(null, null)).toBe('??');
  });
});
