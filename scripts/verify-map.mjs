/* E2E: карта площадок — просмотр и выбор координат кликом по карте.

   Проверяет:
   - тайловый прокси API (/api/map/tiles/...) отдаёт PNG;
   - в «Моих площадках» можно указать зал на карте кликом и сохранить координаты;
   - «Показать на карте» открывает карту с меткой (кабинет игрока и админка используют один компонент).

   Требуется HTTPS-окружение: API :5443, веб :5173.
   node scripts/verify-map.mjs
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
const EMAIL = 'player1@groupgame.local';
const PASSWORD = 'Player123!';

const report = { steps: [], pageErrors: [], consoleErrors: [], tileResponses: [], ok: false };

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
page.on('response', (response) => {
  if (response.url().includes('/api/map/tiles/')) {
    report.tileResponses.push({ status: response.status(), url: response.url() });
  }
});

const venueName = `Карта-зал ${Date.now() % 100000}`;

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
}

async function apiToken() {
  const response = await fetch(`${API}/api/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email: EMAIL, password: PASSWORD }),
  });
  return (await response.json()).accessToken;
}

async function clickMapCenter(scope, targetPage) {
  const map = scope.locator('[data-testid="map-view"]').last();
  await map.waitFor({ state: 'visible', timeout: 15000 });
  const box = await map.boundingBox();
  if (!box) throw new Error('Карта не имеет размеров');
  const target = targetPage ?? page;
  await target.mouse.click(box.x + box.width * 0.61, box.y + box.height * 0.42);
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

try {
  await step('вход организатора', async () => {
    await login();
  });

  await step('создание зала с указанием точки на карте', async () => {
    await page.goto(`${BASE}/play/venues`, { waitUntil: 'networkidle' });
    await page.getByRole('button', { name: 'Добавить зал' }).first().click();
    const modal = page.locator('.modal, [role="dialog"]').last();
    await modal.getByLabel(/^Название зала/).fill(venueName);
    await modal.getByLabel(/^Адрес/).fill('ул. Картографическая, 1');

    await modal.getByRole('button', { name: 'Указать на карте' }).click();
    const picker = page.locator('.modal, [role="dialog"]').last();
    await picker.locator('[data-testid="map-view"]').first().waitFor({ state: 'visible', timeout: 15000 });
    await page.waitForTimeout(2500);
    await page.screenshot({ path: join(shotDir, '47-web-map-picker.png') });

    await clickMapCenter(picker);
    const apply = picker.getByRole('button', { name: 'Применить' });
    await apply.waitFor({ state: 'visible' });
    if (await apply.isDisabled()) throw new Error('Кнопка «Применить» не активировалась после выбора точки');
    await apply.click();
    await page.waitForTimeout(500);

    const latitude = await modal.locator('input[type="number"]').first().inputValue();
    const longitude = await modal.locator('input[type="number"]').nth(1).inputValue();
    if (!latitude || !longitude) throw new Error('Координаты не заполнились после выбора на карте');
    report.picked = { latitude, longitude };

    await modal.getByRole('button', { name: 'Сохранить' }).click();
    await page.waitForTimeout(2000);
    await page.waitForLoadState('networkidle');
    if (!(await page.getByText(venueName).count())) throw new Error('Зал с координатами не появился в списке');
    await page.screenshot({ path: join(shotDir, '48-web-venue-with-map.png') });
  });

  await step('карта зала из списка «Мои площадки»', async () => {
    const card = page.locator('.venue-card').filter({ hasText: venueName }).first();
    await card.getByRole('button', { name: 'Показать на карте' }).click();
    const modal = page.locator('.modal, [role="dialog"]').last();
    await modal.locator('[data-testid="map-view"]').first().waitFor({ state: 'visible', timeout: 15000 });
    await page.waitForTimeout(2000);
    const tiles = report.tileResponses.filter((tile) => tile.status === 200);
    if (tiles.length === 0) throw new Error('Карта не загрузила ни одного тайла через API');
    await page.screenshot({ path: join(shotDir, '49-web-venue-map-modal.png') });
    await modal.getByRole('button', { name: 'Закрыть' }).first().click();
  });

  await step('карта площадки в карточке игры', async () => {
    const token = await apiToken();
    const venues = await (
      await fetch(`${API}/api/venues/my`, { headers: { Authorization: `Bearer ${token}` } })
    ).json();
    const venue = (venues ?? []).find((item) => item.name === venueName);
    if (!venue) throw new Error('Созданный зал с координатами не найден');
    const sports = await (
      await fetch(`${API}/api/sports`, { headers: { Authorization: `Bearer ${token}` } })
    ).json();

    // Не зависим от демо-каталога: создаём игру на только что созданном зале с координатами.
    const create = await fetch(`${API}/api/games`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` },
      body: JSON.stringify({
        name: `Карта-игра ${Date.now() % 100000}`,
        sportId: sports[0].id,
        cityId: venue.cityId,
        venueId: venue.id,
        startDateTimeUtc: new Date(Date.now() + 45 * 24 * 3600 * 1000).toISOString(),
        durationMinutes: 120,
        maxPlayers: 6,
        priceAmount: 0,
        currency: 'RUB',
        visibility: 'Public',
      }),
    });
    if (create.status !== 201) throw new Error(`Не удалось создать игру на зале: ${create.status}`);
    const game = await create.json();
    report.createdGameId = game.id;

    await page.goto(`${BASE}/play/games/${game.id}`, { waitUntil: 'networkidle' });
    await page.getByRole('button', { name: 'Показать на карте' }).first().click();
    const modal = page.locator('.modal, [role="dialog"]').last();
    await modal.locator('[data-testid="map-view"]').first().waitFor({ state: 'visible', timeout: 15000 });
    await page.waitForTimeout(2000);
    await page.screenshot({ path: join(shotDir, '50-web-game-venue-map.png') });
    report.gameWithMap = game.name;
  });


  await step('админ: точка на карте при создании площадки', async () => {
    const adminContext = await browser.newContext({
      viewport: { width: 1440, height: 900 },
      locale: 'ru-RU',
      ignoreHTTPSErrors: true,
    });
    const adminPage = await adminContext.newPage();
    await adminPage.goto(`${BASE}/login`, { waitUntil: 'networkidle' });
    await adminPage.fill('input[type="email"], input[name="email"]', 'admin@groupgame.local');
    await adminPage.fill('input[type="password"], input[name="password"]', 'Admin123!');
    await Promise.all([
      adminPage.waitForResponse((response) => response.url().includes('/api/auth/login') && response.status() === 200, {
        timeout: 20000,
      }),
      adminPage.click('button[type="submit"]'),
    ]);
    await adminPage.waitForURL('**/admin/dashboard', { timeout: 15000 });

    await adminPage.goto(`${BASE}/admin/geography`, { waitUntil: 'networkidle' });
    await adminPage.getByRole('tab', { name: 'Площадки' }).click();
    await adminPage.getByRole('button', { name: 'Новая площадка' }).first().click();
    const modal = adminPage.locator('.modal, [role="dialog"]').last();
    await modal.getByRole('button', { name: 'Указать на карте' }).click();
    const picker = adminPage.locator('.modal, [role="dialog"]').last();
    await picker.locator('[data-testid="map-view"]').first().waitFor({ state: 'visible', timeout: 15000 });
    const map = picker.locator('[data-testid="map-view"]').first();
    const box = await map.boundingBox();
    if (!box) throw new Error('Карта админки не имеет размеров');
    await adminPage.mouse.click(box.x + box.width * 0.35, box.y + box.height * 0.55);
    await picker.getByRole('button', { name: 'Применить' }).click();
    await adminPage.waitForTimeout(400);
    const latitude = await modal.locator('input[type="number"]').first().inputValue();
    const longitude = await modal.locator('input[type="number"]').nth(1).inputValue();
    if (!latitude || !longitude) throw new Error('В админке координаты не заполнились с карты');
    report.adminPicked = { latitude, longitude };
    await adminPage.screenshot({ path: join(shotDir, '51-web-admin-map-picker.png') });
    await modal.getByRole('button', { name: 'Отмена' }).click();
    await adminContext.close();
  });

  await step('карта по адресу: точка сразу находится при выборе на карте', async () => {
    await page.goto(`${BASE}/play/venues`, { waitUntil: 'networkidle' });
    await page.getByRole('button', { name: 'Добавить зал' }).first().click();
    const modal = page.locator('.modal, [role="dialog"]').last();
    await modal.getByLabel(/^Название зала/).fill(`Адрес-зал ${Date.now() % 100000}`);
    await modal.getByLabel(/^Адрес/).fill('Москва, Красная площадь');
    await modal.getByRole('button', { name: 'Указать на карте' }).click();
    const picker = page.locator('.modal, [role="dialog"]').last();
    // Адрес геокодируется на сервере: метка появляется сама, без клика по карте.
    await picker.locator('.map__marker').waitFor({ state: 'visible', timeout: 25000 });
    const apply = picker.getByRole('button', { name: 'Применить' });
    if (await apply.isDisabled()) throw new Error('Точка по адресу не подставилась');
    await page.screenshot({ path: join(shotDir, '52-web-map-by-address.png') });
    await picker.getByRole('button', { name: 'Отмена' }).first().click();
    await modal.getByRole('button', { name: 'Отмена' }).first().click();
  });

  await step('карточка игры с адресом без координат показывает карту', async () => {
    const token = await apiToken();
    const sports = await (await fetch(`${API}/api/sports`, { headers: { Authorization: `Bearer ${token}` } })).json();
    const cities = await (await fetch(`${API}/api/cities`, { headers: { Authorization: `Bearer ${token}` } })).json();
    const city = cities.find((item) => item.name === 'Москва') ?? cities[0];
    const create = await fetch(`${API}/api/games`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` },
      body: JSON.stringify({
        name: `Адрес-игра ${Date.now() % 100000}`,
        sportId: sports[0].id,
        cityId: city.id,
        customAddress: 'Москва, Красная площадь',
        startDateTimeUtc: new Date(Date.now() + 50 * 24 * 3600 * 1000).toISOString(),
        durationMinutes: 120,
        maxPlayers: 6,
        priceAmount: 0,
        currency: 'RUB',
        visibility: 'Public',
      }),
    });
    if (create.status !== 201) throw new Error(`Не удалось создать игру с адресом: ${create.status}`);
    const game = await create.json();
    report.addressGame = game.name;

    await page.goto(`${BASE}/play/games/${game.id}`, { waitUntil: 'networkidle' });
    await page.getByRole('button', { name: 'Показать на карте' }).first().click();
    const modal = page.locator('.modal, [role="dialog"]').last();
    await modal.locator('.map__marker').waitFor({ state: 'visible', timeout: 25000 });
    await page.screenshot({ path: join(shotDir, '53-web-game-address-map.png') });
    await modal.getByRole('button', { name: 'Закрыть' }).first().click();

    // Очистка: отменяем созданную игру.
    await fetch(`${API}/api/games/${game.id}/cancel`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` },
      body: JSON.stringify({ reason: 'E2E проверка карты' }),
    });
  });

  await step('очистка: удалить созданный зал', async () => {
    const token = await apiToken();
    // Сначала отменяем игру на зале, иначе зал нельзя удалить (он ещё используется).
    if (report.createdGameId) {
      await fetch(`${API}/api/games/${report.createdGameId}/cancel`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` },
        body: JSON.stringify({ reason: 'E2E проверка карты' }),
      });
    }
    const venues = await (
      await fetch(`${API}/api/venues/my`, { headers: { Authorization: `Bearer ${token}` } })
    ).json();
    const created = (venues ?? []).find((venue) => venue.name === venueName);
    if (created) {
      await fetch(`${API}/api/venues/${created.id}`, {
        method: 'DELETE',
        headers: { Authorization: `Bearer ${token}` },
      });
    }
  });

  report.ok = true;
} catch (error) {
  report.ok = false;
  report.error = String(error);
  await page.screenshot({ path: join(shotDir, '47-map-error.png') }).catch(() => {});
} finally {
  await browser.close();
  report.tileOkCount = report.tileResponses.filter((tile) => tile.status === 200).length;
  writeFileSync(join(root, '.local', 'e2e', 'map-report.json'), JSON.stringify(report, null, 2), 'utf8');
  console.log(
    JSON.stringify(
      {
        ok: report.ok && report.pageErrors.length === 0,
        error: report.error,
        steps: report.steps,
        picked: report.picked,
        gameWithMap: report.gameWithMap,
        tileOkCount: report.tileOkCount,
        pageErrors: report.pageErrors,
        consoleErrors: report.consoleErrors.slice(0, 5),
      },
      null,
      2,
    ),
  );
  process.exit(report.ok && report.pageErrors.length === 0 ? 0 : 1);
}
