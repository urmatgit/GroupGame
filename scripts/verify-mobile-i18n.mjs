process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'; // локальный dev-сертификат
/* E2E: смена языка в мобильном клиенте (Expo web, :8081): настройки → English → лента.

   Требуется запущенный Expo web на https://127.0.0.1:8082.
   node scripts/verify-mobile-i18n.mjs
*/
import { chromium } from 'playwright';
import { join } from 'node:path';
import { writeFileSync } from 'node:fs';

const BASE = 'https://127.0.0.1:8082';
const root = process.env.GROUPGAME_ROOT ?? '.';
const shotDir = join(root, 'docs', 'screenshots');
const report = { steps: [], pageErrors: [], consoleErrors: [] };

const browser = await chromium.launch({ headless: true, args: ['--no-sandbox'] });
const context = await browser.newContext({ ignoreHTTPSErrors: true, viewport: { width: 420, height: 900 }, locale: 'ru-RU' });
const page = await context.newPage();
page.on('pageerror', (e) => report.pageErrors.push(String(e)));
page.on('console', (m) => { if (m.type() === 'error') report.consoleErrors.push(m.text()); });

try {
  await page.goto(BASE, { waitUntil: 'domcontentloaded', timeout: 120000 });
  await page.waitForLoadState('networkidle', { timeout: 120000 }).catch(() => {});
  await page.waitForTimeout(5000);
  const skip = page.getByText('Пропустить', { exact: false });
  if (await skip.count()) await skip.first().click();
  await page.waitForTimeout(1500);
  await page.locator('input[type="email"], input[placeholder*="mail"]').first().fill('player2@groupgame.local');
  await page.locator('input[type="password"]').first().fill('Player123!');
  await Promise.all([
    page.waitForResponse((r) => r.url().includes('/api/auth/login'), { timeout: 30000 }).catch(() => null),
    page.getByRole('button', { name: 'Войти' }).last().click(),
  ]);
  await page.waitForTimeout(5000);

  await page.goto(`${BASE}/settings`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForTimeout(2500);
  await page.screenshot({ path: join(shotDir, '43-mobile-ru-settings.png') });

  // Открыть шторку языка и выбрать English
  await page.getByText('Язык интерфейса', { exact: false }).first().click().catch(() => {});
  await page.waitForTimeout(1000);
  const english = page.getByText('English', { exact: true }).last();
  if (await english.count()) await english.click();
  await page.waitForTimeout(3500);
  await page.waitForLoadState('networkidle').catch(() => {});
  await page.screenshot({ path: join(shotDir, '44-mobile-en-settings.png') });
  const text = await page.locator('body').innerText();
  report.steps.push({ name: 'mobile-settings-language', ok: /Settings|Language|Notifications/i.test(text) });
  report.screenText = text.slice(0, 300);

  await page.goto(`${BASE}/`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForTimeout(3000);
  await page.screenshot({ path: join(shotDir, '45-mobile-en-feed.png') });
  const feed = await page.locator('body').innerText();
  report.steps.push({ name: 'mobile-feed-en', ok: /Feed|Games|Hi,|My games/i.test(feed) });
  report.ok = report.steps.every((s) => s.ok);
} catch (error) {
  report.ok = false;
  report.error = String(error);
} finally {
  await browser.close();
  writeFileSync(join(root, '.local', 'e2e', 'mobile-i18n-report.json'), JSON.stringify(report, null, 2), 'utf8');
  console.log(JSON.stringify({ ok: report.ok, error: report.error, steps: report.steps, screenText: (report.screenText ?? '').slice(0, 200), pageErrors: report.pageErrors.slice(0, 3), consoleErrors: report.consoleErrors.slice(0, 3) }, null, 2));
}