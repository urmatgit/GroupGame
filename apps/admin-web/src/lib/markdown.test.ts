import { describe, expect, it } from 'vitest';
import { markdownToHtml } from './markdown';

describe('markdownToHtml: безопасное форматирование описания', () => {
  it('поддерживает заголовки, списки, жирный, курсив и ссылки', () => {
    const html = markdownToHtml('## Пикник\n- пледы\n- **напитки** и *музыка*\n[карта](https://example.com)');
    expect(html).toContain('<h2>Пикник</h2>');
    expect(html).toContain('<ul><li>пледы</li><li><strong>напитки</strong> и <em>музыка</em></li></ul>');
    expect(html).toContain('<a href="https://example.com" target="_blank" rel="noopener noreferrer">карта</a>');
  });

  it('экранирует HTML и не пропускает javascript-ссылки', () => {
    const html = markdownToHtml('<img src=x onerror=alert(1)>\n[x](javascript:alert(1))');
    expect(html).not.toContain('<img');
    expect(html).not.toMatch(/<a [^>]*javascript:/i);
    expect(html).toContain('&lt;img');
  });
});
