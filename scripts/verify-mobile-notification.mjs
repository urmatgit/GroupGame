process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'; // локальный dev-сертификат
/* Headless проверка: уведомление мобильного клиента (Expo web, :8081) открывает карточку игры.
 *
 *   node scripts\verify-mobile-notification.mjs
 */
import { chromium } from 'playwright';
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';

const BASE = 'https://127.0.0.1:8082';
const root = process.env.GROUPGAME_ROOT ?? '.';
const report = { steps: [], pageErrors: [], consoleErrors: [], failedRequests: [] };
const browser = await chromium.launch({ headless: true, args: ['--no-sandbox'] });
const page = await browser.newPage({ ignoreHTTPSErrors: true, viewport: { width: 420, height: 900 }, locale: 'ru-RU' });
page.on('pageerror', (e) => report.pageErrors.push(String(e)));
page.on('console', (m) => { if (m.type() === 'error') report.consoleErrors.push(m.text()); });
page.on('response', (r) => { if (r.url().includes('/api/') && r.status() >= 400) report.failedRequests.push(`${r.status()} ${r.url()}`); });

try {
  await page.goto(BASE, { waitUntil: 'domcontentloaded', timeout: 120000 });
  await page.waitForLoadState('networkidle', { timeout: 120000 }).catch(() => {});
  await page.waitForTimeout(5000);
  const skip = page.getByText('Пропустить', { exact: false });
  if (await skip.count()) await skip.first().click();
  await page.waitForTimeout(1200);
  await page.locator('input[type="email"], input[placeholder*="mail"]').first().fill('player1@groupgame.local');
  await page.locator('input[type="password"]').first().fill('Player123!');
  await Promise.all([
    page.waitForResponse((r) => r.url().includes('/api/auth/login'), { timeout: 30000 }).catch(() => null),
    page.getByRole('button', { name: 'Войти' }).last().click(),
  ]);
  await page.waitForTimeout(5000);

  await page.getByText('Уведомления').last().click();
  await page.waitForTimeout(2500);
  await page.screenshot({ path: join(root, 'docs', 'screenshots', '34-mobile-notifications.png') });
  const text = await page.locator('body').innerText();
  report.screenText = text.slice(0, 400);

  const row = page.getByText('Отмена участия', { exact: false }).first();
  if (await row.count()) {
    await row.click();
  } else {
    // попробуем нажать первую запись списка
    await page.locator('body').click({ position: { x: 200, y: 400 } });
  }
  await page.waitForTimeout(2500);
  await page.waitForLoadState('networkidle').catch(() => {});
  report.url = page.url();
  await page.screenshot({ path: join(root, 'docs', 'screenshots', '35-mobile-notification-opens-game.png') });
  report.ok = /\/game\/[0-9a-f-]{36}/.test(page.url());
  if (!report.ok) report.error = `Переход не в карточку игры: ${page.url()}`;
} catch (e) {
  report.ok = false;
  report.error = String(e);
} finally {
  await browser.close();
  writeFileSync(join(root, '.local', 'e2e', 'mobile-notification-report.json'), JSON.stringify(report, null, 2), 'utf8');
  console.log(JSON.stringify({ ok: report.ok, error: report.error, url: report.url, screenText: (report.screenText ?? '').slice(0, 250), pageErrors: report.pageErrors.slice(0, 3), consoleErrors: report.consoleErrors.slice(0, 3), failedRequests: report.failedRequests.slice(0, 3) }, null, 2));
}