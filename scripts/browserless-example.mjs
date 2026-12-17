/* Минимальный пример: подключение Playwright к Browserless и открытие публичной страницы.

   Нужен API-токен из личного кабинета https://browserless.io/account/ в переменной окружения:
     $env:BROWSERLESS_TOKEN = '<токен>'
     node scripts/browserless-example.mjs

   Если Playwright не установлен в корне проекта, скрипт берёт локальную копию из .local\e2e.
*/
let chromium;
try {
  ({ chromium } = await import('playwright'));
} catch {
  ({ chromium } = await import(new URL('../.local/e2e/node_modules/playwright/index.mjs', import.meta.url).href));
}

const token = process.env.BROWSERLESS_TOKEN;
if (!token) {
  console.error('BROWSERLESS_TOKEN не задан. Укажите токен в переменной окружения.');
  process.exit(1);
}

const endpoint = process.env.BROWSERLESS_ENDPOINT ?? 'wss://production-sfo.browserless.io';

const browser = await chromium.connectOverCDP(`${endpoint}?token=${encodeURIComponent(token)}`);
try {
  // У подключённого браузера уже есть контекст по умолчанию.
  const context = browser.contexts()[0];
  const page = await context.newPage();
  await page.goto('https://example.com/', { waitUntil: 'domcontentloaded', timeout: 30000 });
  console.log(`Browserless ответил. Заголовок страницы: ${await page.title()}`);
} finally {
  await browser.close();
}
