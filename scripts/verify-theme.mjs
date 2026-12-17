/* E2E: тема оформления (светлая/тёмная/системная), город каталога по профилю и Premium-доступ к залам.

   Требуется HTTPS-окружение: API :5443, веб :5173.
   node scripts/verify-theme.mjs
*/
process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'; // локальный dev-сертификат
import { chromium } from 'playwright';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const root = process.env.GROUPGAME_ROOT ?? join(here, '..');
const shotDir = join(root, 'docs', 'screenshots');
mkdirSync(shotDir, { recursive: true });

const BASE = process.env.WEB_URL ?? 'https://127.0.0.1:5173';
const API = process.env.API_URL ?? 'https://127.0.0.1:5443';
const report = { steps: [], pageErrors: [], consoleErrors: [], ok: false };

const browser = await chromium.launch({ headless: true, args: ['--no-sandbox'] });
const context = await browser.newContext({
  viewport: { width: 1440, height: 900 },
  locale: 'ru-RU',
  ignoreHTTPSErrors: true,
});
const page = await context.newPage();
page.on('pageerror', (error) => report.pageErrors.push(String(error)));
page.on('console', (message) => {
  if (message.type() === 'error') report.consoleErrors.push(message.text());
});

async function login(target, email, password) {
  await target.goto(`${BASE}/login`, { waitUntil: 'networkidle' });
  await target.fill('input[type="email"], input[name="email"]', email);
  await target.fill('input[type="password"], input[name="password"]', password);
  await Promise.all([
    target.waitForResponse((response) => response.url().includes('/api/auth/login') && response.status() === 200, {
      timeout: 20000,
    }),
    target.click('button[type="submit"]'),
  ]);
  await target.waitForTimeout(1500);
}

async function tokenFor(email, password) {
  const response = await fetch(`${API}/api/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email, password }),
  });
  return (await response.json()).accessToken;
}

async function step(name, fn) {
  try {
    await fn();
    report.steps.push({ name, ok: true });
  } catch (error) {
    report.steps.push({ name, ok: false, error: String(error) });
    throw error;
  }
}

const themeSelect = page.locator('select[aria-label="Тема оформления"]');

try {
  await step('вход игрока', async () => {
    await login(page, 'player1@groupgame.local', 'Player123!');
  });

  await step('тёмная тема применяется и сохраняется', async () => {
    await page.goto(`${BASE}/play`, { waitUntil: 'networkidle' });
    await themeSelect.selectOption('dark');
    await page.waitForTimeout(400);
    const dark = await page.evaluate(() => ({
      theme: document.documentElement.dataset.theme,
      mode: document.documentElement.dataset.themeMode,
      colorScheme: document.documentElement.style.colorScheme,
      stored: localStorage.getItem('groupgame.theme'),
    }));
    if (dark.theme !== 'dark' || dark.mode !== 'dark' || dark.stored !== 'dark') {
      throw new Error(`Тёмная тема не применилась: ${JSON.stringify(dark)}`);
    }
    await page.screenshot({ path: join(shotDir, '54-web-dark-catalog.png') });

    await page.reload({ waitUntil: 'networkidle' });
    const persisted = await page.evaluate(() => document.documentElement.dataset.theme);
    if (persisted !== 'dark') throw new Error(`Тёмная тема не сохранилась после перезагрузки: ${persisted}`);
  });

  await step('светлая тема и режим «как в системе»', async () => {
    await page.goto(`${BASE}/play`, { waitUntil: 'networkidle' });
    await themeSelect.selectOption('light');
    await page.waitForTimeout(300);
    const light = await page.evaluate(() => document.documentElement.dataset.theme);
    if (light !== 'light') throw new Error(`Светлая тема не применилась: ${light}`);
    await page.screenshot({ path: join(shotDir, '55-web-light-catalog.png') });

    await themeSelect.selectOption('system');
    await page.waitForTimeout(300);
    const system = await page.evaluate(() => ({
      mode: document.documentElement.dataset.themeMode,
      theme: document.documentElement.dataset.theme,
    }));
    if (system.mode !== 'system') throw new Error(`Режим «как в системе» не применился: ${JSON.stringify(system)}`);
  });

  await step('каталог по умолчанию фильтрует игры города из профиля', async () => {
    const token = await tokenFor('player1@groupgame.local', 'Player123!');
    const profile = await (
      await fetch(`${API}/api/users/me`, { headers: { Authorization: `Bearer ${token}` } })
    ).json();
    if (!profile.cityId) throw new Error('У пользователя не задан город в профиле');

    await page.goto(`${BASE}/play`, { waitUntil: 'networkidle' });
    const cityValue = await page
      .locator('.player-filters')
      .getByLabel(/^Город/)
      .inputValue();
    if (cityValue !== profile.cityId) {
      throw new Error(`Город каталога ${cityValue} не совпадает с городом профиля ${profile.cityId}`);
    }
    const hint = await page.locator('.player-catalog__city-hint').first().textContent();
    if (!hint || !hint.includes(profile.cityName)) {
      throw new Error(`Нет подсказки о городе профиля: ${hint}`);
    }
    report.city = profile.cityName;
  });

  await step('Free-пользователю недоступно создание личного зала', async () => {
    const freeContext = await browser.newContext({
      viewport: { width: 1440, height: 900 },
      locale: 'ru-RU',
      ignoreHTTPSErrors: true,
    });
    const freePage = await freeContext.newPage();
    freePage.on('pageerror', (error) => report.pageErrors.push(String(error)));
    await login(freePage, 'player2@groupgame.local', 'Player123!');
    await freePage.goto(`${BASE}/play/venues`, { waitUntil: 'networkidle' });
    const premiumNotice = freePage.getByText('Личные залы — в Premium');
    await premiumNotice.waitFor({ state: 'visible', timeout: 15000 });
    if ((await freePage.getByRole('button', { name: 'Добавить зал' }).count()) > 0) {
      throw new Error('Кнопка создания зала видна Free-пользователю');
    }
    await freePage.screenshot({ path: join(shotDir, '56-web-venues-premium.png') });

    // Сервер тоже обязан отклонить запрос без entitlement.
    const freeToken = await tokenFor('player2@groupgame.local', 'Player123!');
    const cities = await (
      await fetch(`${API}/api/cities`, { headers: { Authorization: `Bearer ${freeToken}` } })
    ).json();
    const attempt = await fetch(`${API}/api/venues`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${freeToken}` },
      body: JSON.stringify({ cityId: cities[0].id, name: 'Free зал', address: 'ул. Тест, 1' }),
    });
    if (attempt.status !== 403) throw new Error(`Ожидался 403 для Free-зала, получен ${attempt.status}`);
    await freeContext.close();
  });

  report.ok = true;
} catch (error) {
  report.ok = false;
  report.error = String(error);
  await page.screenshot({ path: join(shotDir, '54-theme-error.png') }).catch(() => {});
} finally {
  await browser.close();
  writeFileSync(join(root, '.local', 'e2e', 'theme-report.json'), JSON.stringify(report, null, 2), 'utf8');
  console.log(
    JSON.stringify(
      {
        ok: report.ok && report.pageErrors.length === 0,
        error: report.error,
        steps: report.steps,
        city: report.city,
        pageErrors: report.pageErrors,
        consoleErrors: report.consoleErrors.slice(0, 5),
      },
      null,
      2,
    ),
  );
  process.exit(report.ok && report.pageErrors.length === 0 ? 0 : 1);
}
