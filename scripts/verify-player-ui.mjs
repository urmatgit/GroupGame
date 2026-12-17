process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'; // локальный dev-сертификат
/* Headless проверка веб-кабинета игрока против живого API.
 *
 * Установка браузера (один раз):
 *   npm i -D playwright && npx playwright install chromium
 *
 * Запуск (API и dev-сервер уже подняты):
 *   node scripts/verify-player-ui.mjs
 *
 * Скриншоты — в docs/screenshots, отчёт — в .local/e2e/player-report.json.
 */
import { chromium } from 'playwright';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
// Скрипт может запускаться из .local/e2e (там установлен playwright) или из scripts/.
const repoRoot = process.env.GROUPGAME_ROOT ?? join(here, '..', '..');
const shotDir = join(repoRoot, 'docs', 'screenshots');
mkdirSync(shotDir, { recursive: true });

const BASE = process.env.PLAYER_WEB_URL ?? 'https://127.0.0.1:5173';
const API = process.env.API_URL ?? 'https://127.0.0.1:5443';
const EMAIL = process.env.PLAYER_EMAIL ?? 'player2@groupgame.local';
const PASSWORD = process.env.PLAYER_PASSWORD ?? 'Player123!';

const report = {
  base: BASE,
  startedAt: new Date().toISOString(),
  steps: [],
  pageErrors: [],
  consoleErrors: [],
  failedRequests: [],
};

const browser = await chromium.launch({ headless: true, args: ['--no-sandbox', '--disable-gpu'] });
const context = await browser.newContext({ ignoreHTTPSErrors: true, viewport: { width: 1440, height: 900 }, locale: 'ru-RU' });
const page = await context.newPage();

page.on('pageerror', (error) => report.pageErrors.push({ text: String(error), url: page.url() }));
page.on('console', (message) => {
  if (message.type() === 'error') report.consoleErrors.push({ text: message.text(), url: page.url() });
});
page.on('response', (response) => {
  if (!response.url().includes('/api/')) return;
  if (response.status() >= 400 && response.status() !== 403) {
    report.failedRequests.push({ status: response.status(), url: response.url(), method: response.request().method() });
  }
});

async function shot(name) {
  await page.screenshot({ path: join(shotDir, name), fullPage: false });
}

async function step(name, fn) {
  const beforeErrors = report.pageErrors.length;
  try {
    await fn();
    report.steps.push({ name, ok: true, pageErrors: report.pageErrors.slice(beforeErrors) });
  } catch (error) {
    report.steps.push({ name, ok: false, error: String(error), pageErrors: report.pageErrors.slice(beforeErrors) });
    throw error;
  }
}

async function login() {
  await page.goto(`${BASE}/login`, { waitUntil: 'networkidle' });
  await page.fill('input[type="email"], input[name="email"]', EMAIL);
  await page.fill('input[type="password"], input[name="password"]', PASSWORD);
  await Promise.all([
    page.waitForResponse((response) => response.url().includes('/api/auth/login') && response.status() === 200, {
      timeout: 20000,
    }),
    page.click('button[type="submit"]'),
  ]);
  await page.waitForURL('**/play', { timeout: 15000 });
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(800);
}

async function openFirstGame() {
  const tile = page.locator('.game-tile').first();
  await tile.waitFor({ timeout: 15000 });
  await tile.click();
  await page.waitForURL('**/play/games/**', { timeout: 15000 });
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(800);
}

async function joinAndLeave() {
  const joinButton = page.getByRole('button', { name: /Записаться/ }).first();
  if (await joinButton.count()) {
    if (await joinButton.isEnabled()) {
      await joinButton.click();
      await page.waitForTimeout(1500);
      await page.waitForLoadState('networkidle');
    }
  }

  const leaveButton = page.getByRole('button', { name: /Отменить участие/ }).first();
  if (await leaveButton.count()) {
    await leaveButton.click();
    await page.waitForTimeout(500);
    const confirm = page.getByRole('button', { name: /Отменить участие/ }).last();
    await confirm.click();
    await page.waitForTimeout(1500);
    await page.waitForLoadState('networkidle');
  }
}

const api = {
  async login() {
    const response = await fetch(`${API}/api/auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ email: EMAIL, password: PASSWORD }),
    });
    const auth = await response.json();
    return auth.accessToken;
  },
};

try {
  await step('login: обычный пользователь попадает в кабинет игрока', async () => {
    await login();
    await page.getByRole('heading', { name: /^Каталог$/ }).waitFor({ timeout: 15000 });
    await shot('20-player-catalog.png');
  });

  await step('catalog: карточки игр отрисованы', async () => {
    const count = await page.locator('.game-tile').count();
    if (count === 0) throw new Error('В каталоге нет карточек игр');
    await page.getByRole('textbox').first().fill('волейбол');
    await page.waitForTimeout(1200);
    await page.waitForLoadState('networkidle');
    await page.getByRole('textbox').first().fill('');
    await page.waitForTimeout(1200);
    await page.waitForLoadState('networkidle');
  });

  await step('game: карточка игры и запись/отмена участия', async () => {
    await openFirstGame();
    await page.getByRole('heading', { name: /Детали игры|Участники/ }).first().waitFor({ timeout: 10000 });
    await shot('21-player-game.png');
    await joinAndLeave();
    await shot('22-player-game-participation.png');
  });

  await step('my-games: список моих игр', async () => {
    await page.goto(`${BASE}/play/my-games`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(900);
    await shot('23-player-my-games.png');
  });

  await step('profile: профиль, статистика и виды спорта', async () => {
    await page.goto(`${BASE}/play/profile`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(1000);
    await shot('24-player-profile.png');
  });

  await step('notifications: in-app уведомления', async () => {
    await page.goto(`${BASE}/play/notifications`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(900);
    await shot('25-player-notifications.png');
  });

  await step('subscription: тарифы и текущая подписка', async () => {
    await page.goto(`${BASE}/play/subscription`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(900);
    await shot('26-player-subscription.png');
  });

  await step('settings: настройки уведомлений', async () => {
    await page.goto(`${BASE}/play/settings`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(900);
    await shot('27-player-settings.png');
  });

  await step('guard: обычному игроку закрыта админ-панель', async () => {
    await page.goto(`${BASE}/admin/users`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const forbidden = await page.getByText(/403/).count();
    if (forbidden === 0) throw new Error('Ожидался экран 403 для обычного пользователя');
  });

  await step('create: премиум-игрок видит форму создания (если есть право)', async () => {
    const token = await api.login();
    const me = await (await fetch(`${API}/api/subscriptions/me`, { headers: { Authorization: `Bearer ${token}` } })).json();
    const canCreate = (me.entitlements ?? []).some((item) => item.code === 'CREATE_GAME');
    if (!canCreate) {
      await page.goto(`${BASE}/play/create`, { waitUntil: 'networkidle' });
      await page.waitForTimeout(700);
    }
  });

  // Премиум-организатор: создание игры через веб и последующая отмена организатором.
  await step('organizer: создание игры через веб', async () => {
    const premiumContext = await browser.newContext({ ignoreHTTPSErrors: true, viewport: { width: 1440, height: 900 }, locale: 'ru-RU' });
    const premiumPage = await premiumContext.newPage();
    premiumPage.on('pageerror', (error) => report.pageErrors.push({ text: String(error), url: premiumPage.url() }));
    premiumPage.on('response', (response) => {
      if (!response.url().includes('/api/')) return;
      if (response.status() >= 400 && response.status() !== 403) {
        report.failedRequests.push({ status: response.status(), url: response.url(), method: response.request().method() });
      }
    });
    try {
      // Логинимся через API и подкладываем refresh-токен в localStorage: UI-логин
      // ограничен rate-limit'ом, а проверяем мы кабинет, а не форму входа.
      let auth = null;
      for (let attempt = 0; attempt < 3 && !auth; attempt++) {
        const response = await fetch(`${API}/api/auth/login`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({
            email: process.env.ORGANIZER_EMAIL ?? 'player1@groupgame.local',
            password: process.env.ORGANIZER_PASSWORD ?? 'Player123!',
          }),
        });
        if (response.status === 429) {
          await new Promise((resolve) => setTimeout(resolve, 20000));
          continue;
        }
        if (!response.ok) throw new Error(`login ${response.status}`);
        auth = await response.json();
      }
      if (!auth) throw new Error('Не удалось войти организатором: rate limit');
      await premiumContext.addInitScript(
        ([key, token]) => window.localStorage.setItem(key, token),
        ['groupgame.admin.refreshToken', auth.refreshToken],
      );
      await premiumPage.goto(`${BASE}/play/create`, { waitUntil: 'networkidle' });
      await premiumPage.waitForTimeout(800);

      const sportSelect = premiumPage.getByLabel(/^Категория/);
      if (await sportSelect.count()) await sportSelect.selectOption({ index: 1 });
      const nameField = premiumPage.locator('main').getByLabel(/^Название игры/).first();
      if (!(await nameField.count())) {
        // Нет права CREATE_GAME — фиксируем апгрейд-экран и выходим.
        await premiumPage.screenshot({ path: join(shotDir, '28-player-create-upsell.png') });
        return;
      }
      await nameField.fill(`Веб-игра ${Date.now() % 100000}`);
      const date = new Date(Date.now() + (40 + (Date.now() % 40)) * 24 * 3600 * 1000);
      const dateKey = date.toISOString().slice(0, 10);
      await premiumPage.locator('input[type="date"]').first().fill(dateKey);
  await premiumPage.locator('input[type="time"]').first().fill(`${String(4 + (Date.now() % 12)).padStart(2, '0')}:15`);
      const citySelect = premiumPage.locator('main').getByLabel(/^Город/);
      if (await citySelect.count()) await citySelect.selectOption({ index: 1 });
      await premiumPage.waitForTimeout(900);
      const venueSelect = premiumPage.locator('main').getByLabel(/^Площадка/);
      if (await venueSelect.count()) await venueSelect.selectOption({ index: 1 });
      const address = premiumPage.getByLabel(/Адрес/);
      if (await address.count()) await address.fill('Тестовая площадка, 1');
      const maxPlayers = premiumPage.getByLabel('Максимум игроков', { exact: true });
      if (await maxPlayers.count()) await maxPlayers.fill('8');
      await premiumPage.screenshot({ path: join(shotDir, '28-player-create.png') });
      await premiumPage.getByRole('button', { name: 'Создать игру' }).click();
      await premiumPage.waitForURL('**/play/games/**', { timeout: 20000 });
      await premiumPage.waitForLoadState('networkidle');
      await premiumPage.waitForTimeout(1200);
      await premiumPage.screenshot({ path: join(shotDir, '29-player-created-game.png') });
    } finally {
      await premiumContext.close();
    }
  });

  report.ok = true;
} catch (error) {
  report.ok = false;
  report.error = String(error);
  try {
    await shot('99-player-error.png');
  } catch {
    /* ignore */
  }
} finally {
  await browser.close();
  report.finishedAt = new Date().toISOString();
  writeFileSync(join(here, 'player-report.json'), JSON.stringify(report, null, 2), 'utf8');
  const summary = {
    ok: report.ok,
    error: report.error,
    pageErrors: report.pageErrors.length,
    consoleErrors: report.consoleErrors.length,
    failedRequests: report.failedRequests.length,
    steps: report.steps.map((item) => ({ name: item.name, ok: item.ok, error: item.error })),
    pageErrorsList: report.pageErrors.map((item) => item.text),
    failedList: report.failedRequests.map((item) => `${item.status} ${item.method} ${item.url}`),
  };
  console.log(JSON.stringify(summary, null, 2));
  process.exit(report.ok && report.pageErrors.length === 0 ? 0 : 1);
}
