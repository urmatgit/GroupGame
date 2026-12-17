process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'; // локальный dev-сертификат
/* Проверка HTTPS-only окружения Group Game.

   Проверяет:
   - API отвечает по https://127.0.0.1:5443 и НЕ отвечает по http;
   - веб-приложение (Vite) доступно только по https://127.0.0.1:5173, http-порт закрыт;
   - Expo web доступен по https через локальный TLS-прокси (https://127.0.0.1:8082);
   - вход через веб-приложение по HTTPS работает сквозным образом (Vite HTTPS -> API HTTPS);
   - API отдаёт CORS-заголовок для HTTPS-origin мобильного клиента.

   Требуется запущенное HTTPS-окружение (scripts/run-api.ps1, npm run dev, scripts/https-proxy.mjs).
   С BROWSERLESS_TOKEN браузер подключается к Browserless (см. docs/TESTING.md); цель должна быть доступна из интернета.
   node scripts/verify-https.mjs
*/
import { request as httpRequest } from 'node:http';
import { request as httpsRequest } from 'node:https';
import { chromium } from 'playwright';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const root = process.env.GROUPGAME_ROOT ?? join(here, '..');
const shotDir = join(root, 'docs', 'screenshots');
mkdirSync(shotDir, { recursive: true });

const API = process.env.API_URL ?? 'https://127.0.0.1:5443';
const WEB = process.env.WEB_URL ?? 'https://127.0.0.1:5173';
const EXPO = process.env.EXPO_WEB_URL ?? 'https://127.0.0.1:8082';

const report = { steps: [], pageErrors: [], consoleErrors: [] };

function probe(url, options = {}) {
  return new Promise((resolve) => {
    const isHttps = url.startsWith('https:');
    let parsed;
    try {
      parsed = new URL(url);
    } catch {
      resolve({ url, ok: false, error: 'invalid url' });
      return;
    }
    const transport = isHttps ? httpsRequest : httpRequest;
    const request = transport(
      {
        host: parsed.hostname,
        port: parsed.port,
        path: `${parsed.pathname}${parsed.search}`,
        method: options.method ?? 'GET',
        headers: options.headers ?? {},
        rejectUnauthorized: false,
        timeout: 5000,
      },
      (response) => {
        let data = '';
        response.on('data', (chunk) => (data += chunk));
        response.on('end', () =>
          resolve({ url, status: response.statusCode, length: data.length, headers: response.headers }),
        );
      },
    );
    request.on('timeout', () => request.destroy(new Error('timeout')));
    request.on('error', (error) => resolve({ url, error: error.message }));
    if (options.body) request.write(options.body);
    request.end();
  });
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

// Если задан BROWSERLESS_TOKEN, браузер работает в Browserless (удалённо), иначе — локальный Chromium.
const BROWSERLESS_TOKEN = process.env.BROWSERLESS_TOKEN;
const BROWSERLESS_ENDPOINT = process.env.BROWSERLESS_ENDPOINT ?? 'wss://production-sfo.browserless.io';
const browser = BROWSERLESS_TOKEN
  ? await chromium.connectOverCDP(`${BROWSERLESS_ENDPOINT}?token=${encodeURIComponent(BROWSERLESS_TOKEN)}`)
  : await chromium.launch({ headless: true, args: ['--no-sandbox'] });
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

try {
  await step('HTTPS API доступен', async () => {
    const result = await probe(`${API}/health/ready`);
    if (result.status !== 200) throw new Error(`API https: ${JSON.stringify(result)}`);
    report.apiStatus = result.status;
  });

  await step('HTTP API не слушается', async () => {
    const result = await probe('http://127.0.0.1:5080/health/ready');
    if (result.status === 200) throw new Error('API отвечает по HTTP — должно быть только HTTPS');
  });

  await step('HTTPS веб-приложение доступно', async () => {
    const result = await probe(WEB);
    if (result.status !== 200) throw new Error(`Web https: ${JSON.stringify(result)}`);
  });

  await step('HTTP веб-приложение не слушается', async () => {
    const httpsPortResult = await probe('http://127.0.0.1:5173/');
    if (httpsPortResult.status === 200) {
      throw new Error('Vite отвечает по HTTP на HTTPS-порту — проверьте конфигурацию');
    }
  });

  await step('HTTPS Expo web (TLS-прокси) доступен', async () => {
    const result = await probe(EXPO);
    if (result.status !== 200) throw new Error(`Expo https proxy: ${JSON.stringify(result)}`);
  });

  await step('CORS разрешает HTTPS-origin мобильного клиента', async () => {
    const result = await probe(`${API}/health`, {
      method: 'OPTIONS',
      headers: {
        Origin: 'https://127.0.0.1:8082',
        'Access-Control-Request-Method': 'GET',
        'Access-Control-Request-Headers': 'authorization',
      },
    });
    const allowOrigin = result.headers?.['access-control-allow-origin'];
    if (!allowOrigin || !String(allowOrigin).startsWith('https://')) {
      throw new Error(`Нет CORS-заголовка для HTTPS-origin: ${JSON.stringify(result)}`);
    }
  });

  await step('вход через HTTPS-веб работает сквозь Vite-прокси', async () => {
    await page.goto(`${WEB}/login`, { waitUntil: 'networkidle' });
    await page.fill('input[type="email"], input[name="email"]', 'admin@groupgame.local');
    await page.fill('input[type="password"], input[name="password"]', 'Admin123!');
    const [loginResponse] = await Promise.all([
      page.waitForResponse((response) => response.url().includes('/api/auth/login'), { timeout: 20000 }),
      page.click('button[type="submit"]'),
    ]);
    if (loginResponse.status() !== 200) throw new Error(`login status ${loginResponse.status()}`);
    await page.waitForURL('**/admin/dashboard', { timeout: 15000 });
    await page.waitForLoadState('networkidle');
    await page.screenshot({ path: join(shotDir, '46-web-https-dashboard.png') });
    report.pageProtocol = new URL(page.url()).protocol;
    if (report.pageProtocol !== 'https:') throw new Error(`Страница не по HTTPS: ${page.url()}`);
  });

  report.ok = true;
} catch (error) {
  report.ok = false;
  report.error = String(error);
} finally {
  await browser.close();
  writeFileSync(join(root, '.local', 'e2e', 'https-report.json'), JSON.stringify(report, null, 2), 'utf8');
  console.log(
    JSON.stringify(
      {
        ok: report.ok,
        error: report.error,
        steps: report.steps,
        apiStatus: report.apiStatus,
        pageProtocol: report.pageProtocol,
        pageErrors: report.pageErrors,
        consoleErrors: report.consoleErrors.slice(0, 5),
      },
      null,
      2,
    ),
  );
  process.exit(report.ok && report.pageErrors.length === 0 ? 0 : 1);
}
