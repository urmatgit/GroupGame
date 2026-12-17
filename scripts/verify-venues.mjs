process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'; // локальный dev-сертификат
/* E2E: личные залы организатора, запрет двойного бронирования зала, изменение игры.

   Требуется: API :5080, веб-приложение :5173, пользователь player1 (Premium-организатор).
   node scripts/verify-venues.mjs
*/
import { chromium } from 'playwright';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const repoRoot = process.env.GROUPGAME_ROOT ?? join(here, '..');
const shotDir = join(repoRoot, 'docs', 'screenshots');
mkdirSync(shotDir, { recursive: true });

const BASE = 'https://127.0.0.1:5173';
const API = 'https://127.0.0.1:5443';
const EMAIL = 'player1@groupgame.local';
const PASSWORD = 'Player123!';

const report = { steps: [], pageErrors: [], consoleErrors: [], failedRequests: [], expectedFailures: [] };
const browser = await chromium.launch({ headless: true, args: ['--no-sandbox'] });
const page = await browser.newPage({ ignoreHTTPSErrors: true, viewport: { width: 1440, height: 900 }, locale: 'ru-RU' });
page.on('pageerror', (e) => report.pageErrors.push(String(e)));
// 409 — ожидаемая часть сценариев (занятый зал, удаление используемой площадки).
const expectedStatuses = new Set([409]);
page.on('console', (m) => {
  if (m.type() !== 'error') return;
  if (/Failed to load resource: the server responded with a status of 409/.test(m.text())) return;
  report.consoleErrors.push(m.text());
});
page.on('response', (r) => {
  if (!r.url().includes('/api/') || r.status() < 400) return;
  const entry = `${r.status()} ${r.url()}`;
  if (expectedStatuses.has(r.status())) report.expectedFailures.push(entry);
  else report.failedRequests.push(entry);
});
const venueName = `Зал E2E ${Date.now() % 100000}`;
const gameName = `E2E игра ${Date.now() % 100000}`;
const api = {
  async token(email = EMAIL, password = PASSWORD) {
    const response = await fetch(`${API}/api/auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ email, password }),
    });
    if (!response.ok) throw new Error(`login ${response.status}`);
    return (await response.json()).accessToken;
  },
};

function futureDate(days) {
  const date = new Date(Date.now() + days * 24 * 3600 * 1000);
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}

async function step(name, fn) {
  try { await fn(); report.steps.push({ name, ok: true }); }
  catch (e) { report.steps.push({ name, ok: false, error: String(e) }); throw e; }
}

try {
  await step('вход организатора', async () => {
    await page.goto(`${BASE}/login`, { waitUntil: 'networkidle' });
    await page.fill('input[type="email"], input[name="email"]', EMAIL);
    await page.fill('input[type="password"], input[name="password"]', PASSWORD);
    await Promise.all([
      page.waitForResponse((r) => r.url().includes('/api/auth/login') && r.status() === 200, { timeout: 20000 }),
      page.click('button[type="submit"]'),
    ]);
    await page.waitForURL('**/play', { timeout: 15000 });
    await page.waitForLoadState('networkidle');
  });

  await step('добавление личного зала', async () => {
    await page.goto(`${BASE}/play/venues`, { waitUntil: 'networkidle' });
    await page.getByRole('button', { name: 'Добавить зал' }).first().click();
    await page.waitForTimeout(500);
    const modal = page.locator('.modal, [role="dialog"]').last();
    await modal.getByLabel(/^Название зала/).fill(venueName);
    await modal.getByLabel(/^Адрес/).fill('ул. Спортивная, 7');
    await modal.getByRole('button', { name: 'Сохранить' }).click();
    await page.waitForTimeout(2000);
    await page.waitForLoadState('networkidle');
    await page.screenshot({ path: join(shotDir, '36-web-my-venues.png') });
    if (!(await page.getByText(venueName).count())) throw new Error('Зал не появился в списке');
  });

  let gameId = null;
  await step('создание игры на личном зале', async () => {
    await page.goto(`${BASE}/play/create`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(1200);
    const sport = page.locator('main').getByLabel(/^Категория/).first();
    await sport.selectOption({ index: 1 });
    await page.locator('main').getByLabel(/^Название игры/).fill(gameName);
    await page.locator('input[type="date"]').first().fill(futureDate(6));
    await page.locator('input[type="time"]').first().fill('18:00');
    const city = page.locator('main').getByLabel(/^Город/);
    await city.selectOption({ index: 1 });
    await page.waitForTimeout(1200);
    const venue = page.locator('main').getByLabel(/^Площадка/);
    const venueIndex = await venue.locator('option').evaluateAll(
      (options, name) => options.findIndex((option) => (option.textContent ?? '').includes(name)),
      venueName,
    );
    await venue.selectOption({ index: venueIndex });
    await page.waitForTimeout(1500);
    await page.locator('main').getByLabel('Максимум игроков', { exact: true }).fill('8');
    await page.screenshot({ path: join(shotDir, '37-web-create-on-venue.png') });
    await page.getByRole('button', { name: 'Создать игру' }).click();
    await page.waitForURL('**/play/games/**', { timeout: 20000 });
    await page.waitForLoadState('networkidle');
    gameId = page.url().split('/').pop();
    report.gameId = gameId;
  });

  await step('конфликт: занятый зал не даёт создать вторую игру', async () => {
    await page.goto(`${BASE}/play/create`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(1200);
    await page.locator('main').getByLabel(/^Категория/).first().selectOption({ index: 1 });
    await page.locator('main').getByLabel(/^Название игры/).fill(`${gameName} конфликт`);
    await page.locator('input[type="date"]').first().fill(futureDate(6));
    await page.locator('input[type="time"]').first().fill('18:30');
    await page.locator('main').getByLabel(/^Город/).selectOption({ index: 1 });
    await page.waitForTimeout(1200);
    const conflictVenue = page.locator('main').getByLabel(/^Площадка/);
    const conflictIndex = await conflictVenue.locator('option').evaluateAll(
      (options, name) => options.findIndex((option) => (option.textContent ?? '').includes(name)),
      venueName,
    );
    await conflictVenue.selectOption({ index: conflictIndex });
    await page.waitForTimeout(2000);
    const busy = await page.getByText('Зал занят в это время').count();
    const submit = page.getByRole('button', { name: 'Создать игру' });
    const disabled = await submit.isDisabled();
    await page.screenshot({ path: join(shotDir, '38-web-venue-conflict.png') });
    if (busy === 0) throw new Error('Не показано предупреждение о занятом зале');
    if (!disabled) throw new Error('Кнопка создания не заблокирована при конфликте');
  });

  await step('участник записывается, организатор редактирует игру', async () => {
    const player2 = await api.token('player2@groupgame.local');
    const joinResponse = await fetch(`${API}/api/games/${gameId}/join`, {
      method: 'POST',
      headers: { Authorization: `Bearer ${player2}` },
    });
    if (!joinResponse.ok) throw new Error(`join ${joinResponse.status}`);

    await page.goto(`${BASE}/play/games/${gameId}`, { waitUntil: 'networkidle' });
    await page.getByRole('button', { name: 'Редактировать игру' }).click();
    await page.waitForURL('**/edit', { timeout: 15000 });
    await page.waitForTimeout(1500);
    await page.locator('main').getByLabel(/^Стоимость/).fill('700');
    await page.screenshot({ path: join(shotDir, '39-web-edit-game.png') });
    await page.getByRole('button', { name: 'Сохранить' }).click();
    await page.waitForURL(`**/play/games/${gameId}`, { timeout: 20000 });
    await page.waitForTimeout(1500);

    // Уведомление об изменении получил участник.
    const notifications = await fetch(`${API}/api/notifications?page=1&pageSize=20`, {
      headers: { Authorization: `Bearer ${player2}` },
    }).then((r) => r.json());
    const changed = (notifications.items ?? []).find((item) => item.type === 'GameChanged' && item.data?.gameId === gameId);
    if (!changed) throw new Error('Участник не получил уведомление об изменении игры');
    report.notified = true;
  });

  await step('нельзя удалить зал с будущей игрой', async () => {
    await page.goto(`${BASE}/play/venues`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(800);
    const card = page.locator('.venue-card').filter({ hasText: venueName }).first();
    await card.getByRole('button', { name: 'Удалить' }).click();
    await page.waitForTimeout(400);
    await page.getByRole('button', { name: 'Удалить' }).last().click();
    await page.waitForTimeout(1500);
    const text = await page.locator('body').innerText();
    report.venueDeleteError = /будущ|использ/i.test(text);
    if (!report.venueDeleteError) throw new Error('Ожидался отказ удаления зала с будущими играми');
  });

  await step('отмена игры и удаление зала (очистка)', async () => {
    const token = await api.token();
    await fetch(`${API}/api/games/${gameId}/cancel`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` },
      body: JSON.stringify({ reason: 'E2E проверка' }),
    });
    const venues = await fetch(`${API}/api/venues/my`, { headers: { Authorization: `Bearer ${token}` } }).then((r) => r.json());
    const venue = venues.find((item) => item.name === venueName);
    if (venue) {
      await fetch(`${API}/api/venues/${venue.id}`, {
        method: 'DELETE',
        headers: { Authorization: `Bearer ${token}` },
      });
    }
  });

  report.ok = true;
} catch (error) {
  report.ok = false;
  report.error = String(error);
  await page.screenshot({ path: join(shotDir, '36-venues-error.png') }).catch(() => {});
} finally {
  await browser.close();
  writeFileSync(join(here, 'venues-report.json'), JSON.stringify(report, null, 2), 'utf8');
  console.log(JSON.stringify({
    ok: report.ok,
    error: report.error,
    gameId: report.gameId,
    notified: report.notified,
    venueDeleteError: report.venueDeleteError,
    steps: report.steps,
    pageErrors: report.pageErrors,
    consoleErrors: report.consoleErrors.slice(0, 5),
    failedRequests: report.failedRequests.slice(0, 5),
    expectedFailures: report.expectedFailures.length,
  }, null, 2));
  process.exit(report.ok && report.pageErrors.length === 0 ? 0 : 1);
}
