process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'; // локальный dev-сертификат
/* Headless проверка веб-панели администратора против живого API.
 *
 * Установка браузера (один раз):
 *   npm i -D playwright
 *   npx playwright install chromium
 *
 * Запуск (API и dev-сервер уже подняты):
 *   node scripts/verify-admin-ui.mjs
 *
 * Скриншоты складываются в docs/screenshots, отчёт — в .local/e2e/report.json.
 */
import { chromium } from 'playwright';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const repoRoot = process.env.GROUPGAME_ROOT ?? join(here, '..', '..');
const shotDir = join(repoRoot, 'docs', 'screenshots');
mkdirSync(shotDir, { recursive: true });

const BASE = process.env.ADMIN_URL ?? 'https://127.0.0.1:5173';
const EMAIL = process.env.ADMIN_EMAIL ?? 'admin@groupgame.local';
const PASSWORD = process.env.ADMIN_PASSWORD ?? 'Admin123!';

const sections = [
  { path: '/admin/dashboard', name: 'dashboard', title: 'Dashboard' },
  { path: '/admin/users', name: 'users', title: 'Пользователи' },
  { path: '/admin/games', name: 'games', title: 'Игры' },
  { path: '/admin/templates', name: 'templates', title: 'Шаблоны' },
  { path: '/admin/complaints', name: 'complaints', title: 'Жалобы' },
  { path: '/admin/blacklist', name: 'blacklist', title: 'Блокировки' },
  { path: '/admin/notifications', name: 'notifications', title: 'Уведомления' },
  { path: '/admin/stats', name: 'stats', title: 'Статистика' },
  { path: '/admin/audit', name: 'audit', title: 'AuditLog' },
  { path: '/admin/subscriptions', name: 'subscriptions', title: 'Подписки' },
  { path: '/admin/sports', name: 'sports', title: 'Виды спорта' },
  { path: '/admin/geography', name: 'geography', title: 'География' },
  { path: '/admin/settings', name: 'settings', title: 'Настройки' },
];

const report = { base: BASE, startedAt: new Date().toISOString(), consoleErrors: [], pageErrors: [], failedRequests: [], sections: [] };

const browser = await chromium.launch({ headless: true, args: ['--no-sandbox', '--disable-gpu'] });
const context = await browser.newContext({ ignoreHTTPSErrors: true, viewport: { width: 1440, height: 900 }, locale: 'ru-RU' });
const page = await context.newPage();

page.on('console', (message) => {
  if (message.type() === 'error') report.consoleErrors.push({ text: message.text(), url: page.url() });
});
page.on('pageerror', (error) => report.pageErrors.push({ text: String(error), url: page.url() }));
page.on('response', (response) => {
  const url = response.url();
  if (!url.includes('/api/')) return;
  if (response.status() >= 400) {
    report.failedRequests.push({ status: response.status(), url, method: response.request().method() });
  }
});

async function login() {
  await page.goto(`${BASE}/login`, { waitUntil: 'networkidle' });
  await page.fill('input[type="email"], input[name="email"]', EMAIL);
  await page.fill('input[type="password"], input[name="password"]', PASSWORD);
  await Promise.all([
    page.waitForResponse((response) => response.url().includes('/api/auth/login') && response.status() === 200, { timeout: 20000 }),
    page.click('button[type="submit"]'),
  ]);
  await page.waitForTimeout(1500);
  await page.screenshot({ path: join(shotDir, '01-dashboard.png'), fullPage: false });
}

async function visit(section) {
  const beforeConsole = report.consoleErrors.length;
  const beforePageErrors = report.pageErrors.length;
  const beforeFailed = report.failedRequests.length;

  await page.goto(`${BASE}${section.path}`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(1200);
  await page.screenshot({ path: join(shotDir, `${String(report.sections.length + 2).padStart(2, '0')}-${section.name}.png`), fullPage: false });

  report.sections.push({
    path: section.path,
    name: section.name,
    url: page.url(),
    consoleErrors: report.consoleErrors.slice(beforeConsole),
    pageErrors: report.pageErrors.slice(beforePageErrors),
    failedRequests: report.failedRequests.slice(beforeFailed),
  });
}

try {
  await login();
  report.login = 'ok';
  for (const section of sections.slice(1)) {
    await visit(section);
  }

  // карточки пользователя и игры — по прямым URL с реальными id из API
  const api = 'https://127.0.0.1:5443';
  const loginResponse = await fetch(`${api}/api/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email: EMAIL, password: PASSWORD }),
  });
  const auth = await loginResponse.json();
  const headers = { Authorization: `Bearer ${auth.accessToken}` };
  const usersPage = await (await fetch(`${api}/api/admin/users?page=1&pageSize=1`, { headers })).json();
  const gamesPage = await (await fetch(`${api}/api/admin/games?page=1&pageSize=1`, { headers })).json();

  if (usersPage.items?.length) {
    const before = report.pageErrors.length;
    await page.goto(`${BASE}/admin/users/${usersPage.items[0].id}`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(1500);
    await page.screenshot({ path: join(shotDir, '15-user-detail.png') });
    report.userDetail = { url: page.url(), pageErrors: report.pageErrors.slice(before) };
  }

  if (gamesPage.items?.length) {
    const before = report.pageErrors.length;
    await page.goto(`${BASE}/admin/games/${gamesPage.items[0].id}`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(1500);
    await page.screenshot({ path: join(shotDir, '16-game-detail.png') });
    report.gameDetail = { url: page.url(), pageErrors: report.pageErrors.slice(before) };
  }

  // страница жалоб: выбрать жалобу, открыть панель решения
  await page.goto(`${BASE}/complaints`, { waitUntil: 'networkidle' });
  const complaint = page.locator('.complaint-list__item, [class*="complaint"] li, button[aria-pressed]').first();
  if (await complaint.count()) {
    await complaint.click();
    await page.waitForTimeout(1200);
    await page.screenshot({ path: join(shotDir, '17-complaint-detail.png') });
  }
  report.ok = true;
} catch (error) {
  report.ok = false;
  report.error = String(error);
  try {
    await page.screenshot({ path: join(shotDir, '99-error.png') });
  } catch {
    /* ignore */
  }
} finally {
  await browser.close();
  report.finishedAt = new Date().toISOString();
  writeFileSync(join(here, 'report.json'), JSON.stringify(report, null, 2), 'utf8');
  console.log(JSON.stringify({
    ok: report.ok,
    error: report.error,
    consoleErrors: report.consoleErrors.length,
    pageErrors: report.pageErrors.length,
    failedRequests: report.failedRequests.length,
    sections: report.sections.map((s) => ({
      name: s.name,
      consoleErrors: s.consoleErrors.length,
      pageErrors: s.pageErrors.length,
      failed: s.failedRequests.map((r) => `${r.status} ${r.method} ${r.url.replace(BASE, '')}`),
    })),
    pageErrorsList: report.pageErrors.map((e) => e.text),
    failedList: report.failedRequests.map((r) => `${r.status} ${r.method} ${r.url.replace('https://127.0.0.1:5443', '')}`),
  }, null, 2));
  process.exit(report.ok && report.pageErrors.length === 0 ? 0 : 1);
}
