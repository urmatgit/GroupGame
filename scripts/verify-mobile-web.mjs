process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'; // локальный dev-сертификат
/* Headless проверка мобильного клиента в браузере (Expo web).
 *
 * Требуется запущенный dev-сервер Expo web (порт 8081) и backend на :5080:
 *   cd apps/mobile
 *   npx expo start --web --port 8081
 *
 * Установка браузера (один раз):
 *   npm i -D playwright && npx playwright install chromium
 *
 * Запуск:
 *   node scripts/verify-mobile-web.mjs
 *
 * Проверяет: онбординг, вход игроком через UI, ленту игр с данными из API.
 * Скриншоты — docs/screenshots/30-mobile-web-onboarding.png, 31-mobile-web-home.png,
 * отчёт — .local/e2e/mobile-web-report.json.
 */
import { chromium } from 'playwright';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const repoRoot = process.env.GROUPGAME_ROOT ?? join(here, '..');
const shotDir = join(repoRoot, 'docs', 'screenshots');
mkdirSync(shotDir, { recursive: true });

const BASE = process.env.MOBILE_WEB_URL ?? 'https://127.0.0.1:8082';
const EMAIL = process.env.MOBILE_EMAIL ?? 'player2@groupgame.local';
const PASSWORD = process.env.MOBILE_PASSWORD ?? 'Player123!';

const report = { base: BASE, steps: [], pageErrors: [], consoleErrors: [], failedRequests: [] };

const browser = await chromium.launch({ headless: true, args: ['--no-sandbox'] });
// Мобильный вьюпорт: приложение — портретное.
const page = await browser.newPage({ ignoreHTTPSErrors: true, viewport: { width: 420, height: 900 }, locale: 'ru-RU' });
page.on('pageerror', (error) => report.pageErrors.push(String(error)));
page.on('console', (message) => {
  if (message.type() === 'error') report.consoleErrors.push(message.text());
});
page.on('response', (response) => {
  if (response.url().includes('/api/') && response.status() >= 400) {
    report.failedRequests.push(`${response.status()} ${response.url()}`);
  }
});

async function step(name, fn) {
  try {
    await fn();
    report.steps.push({ name, ok: true });
  } catch (error) {
    report.steps.push({ name, ok: false, error: String(error) });
    throw error;
  }
}

try {
  await step('загрузка web-сборки Expo и онбординг', async () => {
    await page.goto(BASE, { waitUntil: 'domcontentloaded', timeout: 120000 });
    await page.waitForLoadState('networkidle', { timeout: 120000 }).catch(() => {});
    await page.waitForTimeout(5000);
    await page.screenshot({ path: join(shotDir, '30-mobile-web-onboarding.png') });
    const text = await page.locator('body').innerText();
    if (!/Group Game|Пропустить|Находите игры/i.test(text)) {
      throw new Error(`Онбординг не отрисован: ${text.slice(0, 300)}`);
    }
  });

  await step('вход игроком и лента игр', async () => {
    const skip = page.getByText('Пропустить', { exact: false });
    if (await skip.count()) await skip.first().click();
    await page.waitForTimeout(1500);

    await page
      .locator('input[type="email"], input[placeholder*="mail"], input[autocomplete="email"]')
      .first()
      .fill(EMAIL);
    await page.locator('input[type="password"]').first().fill(PASSWORD);

    const [response] = await Promise.all([
      page.waitForResponse((item) => item.url().includes('/api/auth/login'), { timeout: 30000 }).catch(() => null),
      page.getByRole('button', { name: 'Войти' }).last().click(),
    ]);
    report.loginStatus = response ? response.status() : null;
    await page.waitForTimeout(6000);
    await page.waitForLoadState('networkidle').catch(() => {});
    await page.screenshot({ path: join(shotDir, '31-mobile-web-home.png') });

    const text = await page.locator('body').innerText();
    if (/Войдите, чтобы записываться/.test(text) || !/Найдено: \d+/.test(text)) {
      throw new Error(`Лента игр не загрузилась: ${text.slice(0, 400)}`);
    }
    report.homeText = text.slice(0, 800);
  });

  report.ok = true;
} catch (error) {
  report.ok = false;
  report.error = String(error);
  await page.screenshot({ path: join(shotDir, '30-mobile-web-error.png') }).catch(() => {});
} finally {
  await browser.close();
  writeFileSync(join(here, 'mobile-web-report.json'), JSON.stringify(report, null, 2), 'utf8');
  console.log(
    JSON.stringify(
      {
        ok: report.ok,
        error: report.error,
        loginStatus: report.loginStatus,
        steps: report.steps,
        pageErrors: report.pageErrors,
        consoleErrors: report.consoleErrors.slice(0, 5),
        failedRequests: report.failedRequests.slice(0, 5),
      },
      null,
      2,
    ),
  );
  process.exit(report.ok && report.pageErrors.length === 0 && report.consoleErrors.length === 0 ? 0 : 1);
}
