process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'; // локальный dev-сертификат
/* Headless проверка: колокольчик веб-приложения открывает карточку игры из уведомления.
 *
 * Требования: API :5080, веб-приложение :5173, пользователь-организатор с уведомлениями
 * (см. scripts/verify-player-ui.mjs — запись/отмена создают их).
 *
 *   npm i -D playwright && npx playwright install chromium
 *   node scripts\verify-notification-deeplink.mjs
 */
import { chromium } from 'playwright';
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';

const BASE = 'https://127.0.0.1:5173';
const root = process.env.GROUPGAME_ROOT ?? '.';
const report = { steps: [], pageErrors: [], consoleErrors: [], failedRequests: [] };

const browser = await chromium.launch({ headless: true, args: ['--no-sandbox'] });
const page = await browser.newPage({ ignoreHTTPSErrors: true, viewport: { width: 1440, height: 900 }, locale: 'ru-RU' });
page.on('pageerror', (e) => report.pageErrors.push(String(e)));
page.on('console', (m) => { if (m.type() === 'error') report.consoleErrors.push(m.text()); });
page.on('response', (r) => { if (r.url().includes('/api/') && r.status() >= 400) report.failedRequests.push(`${r.status()} ${r.url()}`); });

try {
  await page.goto(`${BASE}/login`, { waitUntil: 'networkidle' });
  await page.fill('input[type="email"], input[name="email"]', 'player1@groupgame.local');
  await page.fill('input[type="password"], input[name="password"]', 'Player123!');
  await Promise.all([
    page.waitForResponse((r) => r.url().includes('/api/auth/login') && r.status() === 200, { timeout: 20000 }),
    page.click('button[type="submit"]'),
  ]);
  await page.waitForURL('**/play', { timeout: 15000 });
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(1200);

  // Открыть колокольчик
  await page.getByRole('button', { name: 'Уведомления' }).click();
  await page.waitForTimeout(800);
  await page.screenshot({ path: join(root, 'docs', 'screenshots', '32-web-bell-notifications.png') });
  const items = page.locator('.notification-item');
  const count = await items.count();
  if (count === 0) throw new Error('В колокольчике нет уведомлений');
  const firstText = (await items.first().innerText()).replace(/\s+/g, ' ').slice(0, 120);

  const [notificationResponse] = await Promise.all([
    page.waitForResponse((r) => r.url().includes('/api/games/') && r.status() === 200, { timeout: 20000 }).catch(() => null),
    items.first().click(),
  ]);
  await page.waitForTimeout(1500);
  await page.waitForLoadState('networkidle').catch(() => {});
  await page.screenshot({ path: join(root, 'docs', 'screenshots', '33-web-notification-opens-game.png') });
  report.firstNotification = firstText;
  report.url = page.url();
  report.gameResponseStatus = notificationResponse ? notificationResponse.status() : null;
  report.ok = /\/play\/games\/[0-9a-f-]{36}/.test(page.url());
  if (!report.ok) throw new Error(`Переход не в карточку игры: ${page.url()}`);
} catch (e) {
  report.ok = false;
  report.error = String(e);
  await page.screenshot({ path: join(root, 'docs', 'screenshots', '33-web-notification-error.png') }).catch(() => {});
} finally {
  await browser.close();
  writeFileSync(join(root, '.local', 'e2e', 'notification-deeplink-report.json'), JSON.stringify(report, null, 2), 'utf8');
  console.log(JSON.stringify({ ok: report.ok, error: report.error, url: report.url, firstNotification: report.firstNotification, gameResponseStatus: report.gameResponseStatus, pageErrors: report.pageErrors, consoleErrors: report.consoleErrors.slice(0, 3), failedRequests: report.failedRequests.slice(0, 3) }, null, 2));
}