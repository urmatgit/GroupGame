process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'; // локальный dev-сертификат
/* E2E: многоязычный интерфейс веб-приложения (ru / ky / en), включая переключатель языка.

   Требуется: API :5080, веб-приложение :5173.
   node scripts/verify-i18n.mjs
*/
import { chromium } from 'playwright';
import { join } from 'node:path';
import { writeFileSync } from 'node:fs';

const BASE = 'https://127.0.0.1:5173';
const root = process.env.GROUPGAME_ROOT ?? '.';
const shotDir = join(root, 'docs', 'screenshots');
const report = { pageErrors: [], consoleErrors: [], steps: [] };

const browser = await chromium.launch({ headless: true, args: ['--no-sandbox'] });

async function makePage(locale) {
  const context = await browser.newContext({ ignoreHTTPSErrors: true, viewport: { width: 1440, height: 900 }, locale: 'ru-RU' });
  await context.addInitScript(([value]) => {
    window.localStorage.setItem('groupgame.web.locale', value);
  }, [locale]);
  const page = await context.newPage();
  page.on('pageerror', (e) => report.pageErrors.push(String(e)));
  page.on('console', (m) => { if (m.type() === 'error') report.consoleErrors.push(m.text()); });
  return { context, page };
}

async function login(page, email, password) {
  await page.goto(`${BASE}/login`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(1500);
  await page.fill('input[type="email"], input[name="email"]', email);
  await page.fill('input[type="password"], input[name="password"]', password);
  await Promise.all([
    page.waitForResponse((r) => r.url().includes('/api/auth/login') && r.status() === 200, { timeout: 20000 }),
    page.click('button[type="submit"]'),
  ]);
  await page.waitForTimeout(2000);
  await page.waitForLoadState('networkidle').catch(() => {});
}

try {
  // 1) English admin panel
  {
    const { context, page } = await makePage('en');
    await login(page, 'admin@groupgame.local', 'Admin123!');
    const text = await page.locator('body').innerText();
    report.steps.push({ name: 'en-admin', ok: /Dashboard|Users|Games/i.test(text) && !/Пользователи/.test(text) });
    await page.screenshot({ path: join(shotDir, '40-web-en-dashboard.png') });
    await context.close();
  }

  // 2) Kyrgyz admin panel via switcher
  {
    const { context, page } = await makePage(null);
    await page.goto(`${BASE}/login`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(1200);
    await Promise.all([
      page.waitForNavigation({ waitUntil: 'networkidle' }).catch(() => {}),
      page.locator('select[aria-label="Язык интерфейса"]').selectOption('ky'),
    ]);
    await page.waitForTimeout(2500);
    await page.waitForLoadState('networkidle').catch(() => {});
    const text = await page.locator('body').innerText();
    report.steps.push({ name: 'ky-login', ok: /Кирүү|Кириш|Group Game/i.test(text) });
    await page.screenshot({ path: join(shotDir, '41-web-ky-login.png') });
    await page.fill('input[type="email"], input[name="email"]', 'player2@groupgame.local');
    await page.fill('input[type="password"], input[name="password"]', 'Player123!');
    await page.click('button[type="submit"]');
    await page.waitForTimeout(3500);
    const playerText = await page.locator('body').innerText();
    report.steps.push({ name: 'ky-player', ok: /Каталог|Оюндар|Оюн/i.test(playerText) });
    await page.screenshot({ path: join(shotDir, '42-web-ky-player.png') });
    await context.close();
  }

  report.ok = report.steps.every((step) => step.ok);
} finally {
  await browser.close();
  writeFileSync(join(root, '.local', 'e2e', 'i18n-report.json'), JSON.stringify(report, null, 2), 'utf8');
  console.log(JSON.stringify({ ok: report.ok, steps: report.steps, pageErrors: report.pageErrors.slice(0, 3), consoleErrors: report.consoleErrors.slice(0, 3) }, null, 2));
}