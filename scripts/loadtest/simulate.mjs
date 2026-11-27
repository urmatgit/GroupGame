#!/usr/bin/env node
/**
 * Нагрузочная симуляция реальной работы Group Game: регистрация/вход ~1000 пользователей,
 * премиум-организаторы, создание игр, запись/отмена, каталог/фильтры, карточки, уведомления,
 * профиль, жалобы и модерация, подписки (checkout → simulate → admin confirm), админ-разделы.
 *
 * Запуск — ТОЛЬКО против тестового контура (Test/Development), не против Production-БД:
 *   node scripts/loadtest/simulate.mjs --base https://127.0.0.1:5444 --users 1000
 *
 * Отчёт: docs/LOAD_TEST_REPORT.md (JSON метрики — .local/loadtest-metrics.json).
 * Требования: Node 18+, API в режиме Test с включённым симулятором оплаты; rate limiting для
 * нагрузочного прогона выключен (RateLimiting:Enabled=false), иначе все пользователи — один IP.
 */
import https from 'node:https';
import { execSync } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { performance } from 'node:perf_hooks';

const args = process.argv.slice(2);
const opt = (name, fallback) => {
  const index = args.indexOf(`--${name}`);
  return index >= 0 && args[index + 1] ? args[index + 1] : fallback;
};
const BASE = (opt('base', 'https://127.0.0.1:5444')).replace(/\/+$/, '');
const USERS = Number(opt('users', '1000'));
const ORGANIZERS = Number(opt('organizers', '80'));
const GAMES = Number(opt('games', '120'));
const CONCURRENCY = Number(opt('concurrency', '32'));
const PAYERS = Number(opt('payment-users', '20'));
const REPORT_PATH = resolve(opt('report', 'docs/LOAD_TEST_REPORT.md'));
const METRICS_PATH = resolve(opt('metrics', '.local/loadtest-metrics.json'));
const PREFIX = opt('prefix', `load-${Date.now()}`);
const PASSWORD = 'LoadTest123!';
const STARTED_AT = new Date();
const COMMIT = (() => {
  try { return execSync('git rev-parse --short HEAD', { encoding: 'utf8' }).trim(); }
  catch { return 'unknown'; }
})();

const metrics = {
  base: BASE,
  prefix: PREFIX,
  startedAt: STARTED_AT.toISOString(),
  commit: COMMIT,
  samples: [],
  byPhase: new Map(),
  failures: [],
};

function record(phase, method, path, status, ms) {
  const sample = { phase, method, path, status, ms };
  metrics.samples.push(sample);
  const key = phase;
  if (!metrics.byPhase.has(key)) metrics.byPhase.set(key, []);
  metrics.byPhase.get(key).push(sample);
  if (status === 0 || status >= 500) metrics.failures.push(sample);
}

function request(method, path, { token, body } = {}) {
  return new Promise((resolvePromise, reject) => {
    const url = new URL(`${BASE}${path}`);
    const payload = body === undefined ? undefined : JSON.stringify(body);
    const headers = {
      Accept: 'application/json',
      'Accept-Language': 'ru',
    };
    if (payload) {
      headers['Content-Type'] = 'application/json';
      headers['Content-Length'] = Buffer.byteLength(payload);
    }
    if (token) headers.Authorization = `Bearer ${token}`;
    const req = https.request({
      hostname: url.hostname,
      port: url.port || 443,
      path: `${url.pathname}${url.search}`,
      method,
      headers,
      rejectUnauthorized: false,
      timeout: 30000,
    }, (res) => {
      const chunks = [];
      res.on('data', (chunk) => chunks.push(chunk));
      res.on('end', () => {
        const text = Buffer.concat(chunks).toString('utf8');
        let json = null;
        try { json = text ? JSON.parse(text) : null; } catch { /* не JSON */ }
        resolvePromise({ status: res.statusCode ?? 0, json, text });
      });
    });
    req.on('timeout', () => req.destroy(new Error('timeout')));
    req.on('error', reject);
    if (payload) req.write(payload);
    req.end();
  });
}

async function call(phase, method, path, options = {}) {
  const started = performance.now();
  let status = 0;
  let result = null;
  try {
    result = await request(method, path, options);
    status = result.status;
  } catch (error) {
    result = { status: 0, json: null, text: String(error?.message ?? error) };
  }
  record(phase, method, path.split('?')[0], status, performance.now() - started);
  return result;
}

function isOk(status, expected = [200, 201, 204]) {
  return expected.includes(status);
}

async function pool(items, limit, worker) {
  let cursor = 0;
  const runners = Array.from({ length: Math.max(1, Math.min(limit, items.length)) }, async () => {
    while (true) {
      const index = cursor;
      cursor += 1;
      if (index >= items.length) return;
      await worker(items[index], index);
    }
  });
  await Promise.all(runners);
}

function percentile(samples, p) {
  if (samples.length === 0) return 0;
  const sorted = [...samples].sort((a, b) => a - b);
  const index = Math.min(sorted.length - 1, Math.max(0, Math.ceil((p / 100) * sorted.length) - 1));
  return sorted[index];
}

function summarize(samples) {
  const durations = samples.map((sample) => sample.ms);
  const total = durations.reduce((sum, value) => sum + value, 0);
  const statuses = {};
  for (const sample of samples) statuses[sample.status] = (statuses[sample.status] ?? 0) + 1;
  return {
    count: samples.length,
    avg: durations.length ? total / durations.length : 0,
    p50: percentile(durations, 50),
    p95: percentile(durations, 95),
    p99: percentile(durations, 99),
    max: durations.length ? Math.max(...durations) : 0,
    statuses,
    non2xx: samples.filter((sample) => !isOk(sample.status, [200, 201, 204, 302])).length,
  };
}

const checks = [];
function check(name, condition, detail) {
  checks.push({ name, ok: Boolean(condition), detail });
  console.log(`${condition ? 'PASS' : 'FAIL'} ${name}${detail ? ` — ${detail}` : ''}`);
}

async function main() {
  console.log(`Нагрузочный прогон: ${USERS} пользователей, ${GAMES} игр, ${ORGANIZERS} организаторов`);
  console.log(`Цель: ${BASE} (ожидается режим Test/Development, не Production!)`);

  // --- 0. Проверка режима: защита от случайного запуска на Production ---
  const mode = await call('setup', 'GET', '/api/system/info');
  if (!isOk(mode.status) || !mode.json?.demoAccessEnabled) {
    throw new Error(`API ${BASE} не похож на Test/Development (demoAccessEnabled=false). ` +
      'Нагрузочный тест запрещено запускать против Production.');
  }
  console.log(`Режим API: ${mode.json.environment}`);
  check('API в тестовом режиме', mode.json.environment !== 'Production', mode.json.environment);

  const cities = await call('setup', 'GET', '/api/cities');
  check('Справочник городов', isOk(cities.status) && cities.json.length > 0);
  const cityId = cities.json[0].id;

  const adminLogin = await call('setup', 'POST', '/api/auth/login', {
    body: { email: 'admin@groupgame.local', password: 'Admin123!' },
  });
  check('Вход администратора', isOk(adminLogin.status) && Boolean(adminLogin.json?.accessToken));
  const adminToken = adminLogin.json?.accessToken;

  // --- 1. Регистрация 1000 пользователей ---
  console.log(`Регистрация ${USERS} пользователей...`);
  const users = [];
  let registrationFailed = 0;
  await pool(Array.from({ length: USERS }, (_, index) => index), CONCURRENCY, async (index) => {
    const email = `${PREFIX}-${String(index).padStart(5, '0')}@example.test`;
    const response = await call('register', 'POST', '/api/auth/register', {
      body: {
        email,
        password: PASSWORD,
        firstName: `Load${index}`,
        lastName: 'User',
        cityId,
        preferredLanguage: 'ru',
      },
    });
    if (isOk(response.status, [200, 201]) && response.json?.accessToken) {
      users.push({ email, id: response.json.user.id, token: response.json.accessToken });
    } else {
      registrationFailed += 1;
    }
  });
  console.log(`Зарегистрировано: ${users.length}, ошибок: ${registrationFailed}`);
  check('Регистрация пользователей', users.length >= Math.ceil(USERS * 0.99),
    `${users.length}/${USERS}`);

  // --- 2. Вход всех пользователей ---
  console.log('Вход всех пользователей...');
  let loginFailed = 0;
  await pool(users, CONCURRENCY, async (user) => {
    const response = await call('login', 'POST', '/api/auth/login', {
      body: { email: user.email, password: PASSWORD, deviceName: 'load-test' },
    });
    if (isOk(response.status) && response.json?.accessToken) {
      user.token = response.json.accessToken;
    } else {
      loginFailed += 1;
    }
  });
  check('Вход пользователей', loginFailed === 0, `ошибок входа: ${loginFailed}`);

  // --- 3. Справочники и площадки ---
  const sports = await call('setup', 'GET', '/api/sports', { token: users[0]?.token });
  const volleyball = (sports.json ?? []).find((sport) => sport.code === 'volleyball');
  check('Вид спорта «волейбол»', Boolean(volleyball));
  const venuesResponse = await call('setup', 'GET', '/api/venues', { token: users[0]?.token });
  const venues = (venuesResponse.json ?? []).filter((venue) => venue.latitude != null && venue.longitude != null);
  check('Площадки с координатами', venues.length >= 2, `${venues.length}`);
  const plans = await call('setup', 'GET', '/api/subscriptions/plans', { token: users[0]?.token });
  check('Тарифы', isOk(plans.status) && (plans.json ?? []).some((plan) => plan.code === 'premium'));

  // --- 4. Назначаем организаторов Premium (ручная активация администратором) ---
  const organizers = users.slice(0, Math.min(ORGANIZERS, users.length));
  console.log(`Активация Premium для ${organizers.length} организаторов...`);
  let activateFailed = 0;
  await pool(organizers, 16, async (organizer) => {
    const response = await call('admin-activate', 'POST', '/api/admin/subscriptions/activate', {
      token: adminToken,
      body: {
        userId: organizer.id,
        planCode: 'premium',
        durationMonths: 1,
        reason: 'Load test organizer',
      },
    });
    if (!isOk(response.status)) activateFailed += 1;
  });
  check('Premium-организаторы', activateFailed === 0, `ошибок активации: ${activateFailed}`);

  // --- 5. Создание игр организаторами ---
  console.log(`Создание ${GAMES} игр...`);
  const createdGames = [];
  const gameBase = Date.now() + 24 * 60 * 60 * 1000;
  await pool(Array.from({ length: GAMES }, (_, index) => index), 16, async (index) => {
    const venue = venues[index % venues.length];
    const day = Math.floor(index / (venues.length * 4));
    const slot = index % (venues.length * 4);
    const venueForSlot = venues[slot % venues.length];
    const hour = 8 + Math.floor(slot / venues.length) * 2;
    const start = new Date(gameBase + day * 24 * 60 * 60 * 1000 + hour * 60 * 60 * 1000);
    const organizer = organizers[index % organizers.length];
    const response = await call('create-game', 'POST', '/api/games', {
      token: organizer?.token,
      body: {
        sportId: volleyball?.id ?? sports.json?.[0]?.id,
        name: `Нагрузочная игра ${index + 1}`,
        levelId: null,
        venueId: venueForSlot.id,
        customAddress: null,
        startDateTimeUtc: start.toISOString(),
        durationMinutes: 120,
        timeZoneId: 'Europe/Moscow',
        maxPlayers: 12,
        priceAmount: 0,
        currency: 'RUB',
        description: 'Игра создана нагрузочным тестом',
        rules: null,
        visibility: 'Public',
        cancellationDeadlineHours: 12,
        cityId: venueForSlot.cityId,
      },
    });
    if (isOk(response.status) && response.json?.id) createdGames.push(response.json);
  });
  console.log(`Создано игр: ${createdGames.length}`);
  check('Создание игр', createdGames.length >= Math.ceil(GAMES * 0.8), `${createdGames.length}/${GAMES}`);

  const openGames = createdGames.length > 0
    ? createdGames
    : ((await call('setup', 'GET', '/api/games?page=1&pageSize=100', { token: users[0]?.token })).json?.items ?? []);
  console.log(`Пул игр для записи: ${openGames.length}`);

  // --- 6. Симуляция действий 1000 пользователей ---
  console.log(`Симуляция действий ${users.length} пользователей...`);
  const joinedGames = new Map();
  let joined = 0;
  let joinBusinessErrors = 0;
  await pool(users, CONCURRENCY, async (user, index) => {
    const cityFilter = index % 3 === 0 ? `&cityId=${cityId}` : '';
    const search = index % 5 === 0 ? '&search=волейбол' : '';
    await call('catalog', 'GET', `/api/games?page=1&pageSize=20&status=Open${cityFilter}${search}`, { token: user.token });

    const game = openGames[(index * 7) % Math.max(1, openGames.length)];
    if (!game) return;

    await call('game-detail', 'GET', `/api/games/${game.id}`, { token: user.token });
    await call('participants', 'GET', `/api/games/${game.id}/participants`, { token: user.token });

    const joinResponse = await call('join', 'POST', `/api/games/${game.id}/join`, {
      token: user.token,
      body: {},
    });
    if (isOk(joinResponse.status, [200, 201])) {
      joined += 1;
      joinedGames.set(user.email, game.id);
    } else if (joinResponse.status === 409 || joinResponse.status === 422) {
      joinBusinessErrors += 1;
    }

    if (index % 10 === 0) {
      const leaveResponse = await call('leave', 'POST', `/api/games/${game.id}/leave`, {
        token: user.token,
        body: { reason: 'Load test leave' },
      });
      if (isOk(leaveResponse.status, [200, 204, 409, 422])) joinedGames.delete(user.email);
    }

    if (index % 10 === 0) {
      await call('my-games', 'GET', '/api/users/me/games?role=player&scope=upcoming', { token: user.token });
      await call('profile', 'GET', '/api/users/me', { token: user.token });
    }

    if (index % 5 === 0) {
      await call('notifications', 'GET', '/api/notifications?page=1&pageSize=10', { token: user.token });
      await call('notifications', 'GET', '/api/notifications/unread-count', { token: user.token });
    }

    if (index % 20 === 0) {
      const tileX = 2478 + (index % 5);
      const tileY = 1280 + (index % 5);
      await call('map', 'GET', `/api/map/tiles/12/${tileX}/${tileY}`);
    }
  });
  check('Запись на игры', joined >= Math.ceil(users.length * 0.7),
    `записалось: ${joined}, бизнес-отказов: ${joinBusinessErrors}`);

  // --- 7. Жалобы и модерация ---
  console.log('Жалобы и модерация...');
  const complaints = [];
  for (let index = 0; index < Math.min(20, users.length); index += 1) {
    const user = users[index];
    const game = openGames[index % Math.max(1, openGames.length)];
    const response = await call('complaints', 'POST', '/api/complaints', {
      token: user.token,
      body: {
        targetType: 'Game',
        targetGameId: game?.id,
        category: 'Other',
        description: `Нагрузочная жалоба ${index + 1}: проверка модерации`,
      },
    });
    if (isOk(response.status) && response.json?.id) complaints.push(response.json);
  }
  const complaintList = await call('moderation', 'GET',
    '/api/admin/complaints?status=New&page=1&pageSize=50', { token: adminToken });
  let resolvedComplaints = 0;
  for (const complaint of (complaintList.json?.items ?? []).slice(0, complaints.length)) {
    const response = await call('moderation', 'PUT', `/api/admin/complaints/${complaint.id}`, {
      token: adminToken,
      body: {
        status: 'Resolved',
        resolution: 'None',
        resolutionNote: 'Load test moderation',
        blockDurationDays: null,
      },
    });
    if (isOk(response.status)) resolvedComplaints += 1;
  }
  check('Жалобы создаются и решаются', complaints.length > 0 && resolvedComplaints > 0,
    `создано: ${complaints.length}, решено: ${resolvedComplaints}`);

  // --- 8. Подписка и оплата (checkout → simulate → admin confirm) ---
  console.log(`Оплата подписки для ${PAYERS} пользователей...`);
  const payers = users.slice(-Math.min(PAYERS, users.length));
  let activeSubscriptions = 0;
  let paymentStepFailed = 0;
  await pool(payers, 5, async (payer) => {
    const checkout = await call('payment', 'POST', '/api/subscriptions/checkout', {
      token: payer.token,
      body: { planCode: 'premium' },
    });
    if (!isOk(checkout.status) || !checkout.json?.id) {
      paymentStepFailed += 1;
      return;
    }
    let subscription = checkout.json;
    if (subscription.status === 'Pending') {
      const simulated = await call('payment', 'POST',
        `/api/subscriptions/${subscription.id}/simulate-payment`, { token: payer.token, body: {} });
      if (!isOk(simulated.status)) {
        paymentStepFailed += 1;
        return;
      }
      subscription = simulated.json;
    }
    if (subscription.status === 'PendingApproval') {
      const confirmed = await call('payment', 'POST',
        `/api/admin/subscriptions/${subscription.id}/confirm-payment`, { token: adminToken, body: {} });
      if (isOk(confirmed.status)) subscription = confirmed.json;
      else {
        paymentStepFailed += 1;
        return;
      }
    }
    if (subscription.status === 'Active') activeSubscriptions += 1;
  });
  check('Оплата и активация подписок', activeSubscriptions >= Math.ceil(PAYERS * 0.9),
    `активно: ${activeSubscriptions}/${PAYERS}, ошибок шагов: ${paymentStepFailed}`);

  // --- 9. Редактирование/отмена игр организаторами ---
  console.log('Редактирование и отмена игр...');
  let editedGames = 0;
  let cancelledGames = 0;
  for (let index = 0; index < Math.min(20, createdGames.length); index += 1) {
    const game = createdGames[index];
    const organizer = organizers.find((item) => item.id === game.organizer?.id) ?? organizers[index % organizers.length];
    const update = await call('edit-game', 'PUT', `/api/games/${game.id}`, {
      token: organizer?.token,
      body: { description: 'Описание обновлено нагрузочным тестом' },
    });
    if (isOk(update.status)) editedGames += 1;
    if (index < 5) {
      const cancel = await call('cancel-game', 'POST', `/api/games/${game.id}/cancel`, {
        token: organizer?.token,
        body: { reason: 'Load test cancellation' },
      });
      if (isOk(cancel.status)) cancelledGames += 1;
    }
  }
  check('Редактирование/отмена игр', editedGames > 0 && cancelledGames > 0,
    `изменено: ${editedGames}, отменено: ${cancelledGames}`);

  // --- 10. Админ-разделы ---
  console.log('Админ-разделы...');
  const adminCalls = [
    ['dashboard', '/api/admin/dashboard'],
    ['users', '/api/admin/users?page=1&pageSize=20'],
    ['games', '/api/admin/games?page=1&pageSize=20'],
    ['subscriptions', '/api/admin/subscriptions?page=1&pageSize=20'],
    ['complaints', '/api/admin/complaints?page=1&pageSize=20'],
  ];
  let adminFailed = 0;
  for (const [name, path] of adminCalls) {
    const response = await call('admin', 'GET', path, { token: adminToken });
    if (!isOk(response.status)) adminFailed += 1;
    console.log(`  ${name}: ${response.status}`);
  }
  check('Админ-разделы', adminFailed === 0, `ошибок: ${adminFailed}`);

  // --- 11. Отчёт ---
  const all = metrics.samples;
  const overall = summarize(all);
  const phaseRows = [...metrics.byPhase.entries()].map(([phase, samples]) => ({
    phase,
    ...summarize(samples),
  }));
  const statusCounts = overall.statuses;
  const serverErrors = all.filter((sample) => sample.status === 0 || sample.status >= 500);
  const rateLimited = all.filter((sample) => sample.status === 429);
  check('Нет 5xx/сетевых ошибок', serverErrors.length === 0, `ошибок: ${serverErrors.length}`);
  check('Нет 429 (rate limit отключён)', rateLimited.length === 0, `429: ${rateLimited.length}`);

  const passed = checks.every((item) => item.ok);
  const report = renderReport({ overall, phaseRows, statusCounts, users, joined, createdGames, activeSubscriptions, checks, passed, serverErrors, rateLimited });
  mkdirSync(dirname(REPORT_PATH), { recursive: true });
  mkdirSync(dirname(METRICS_PATH), { recursive: true });
  writeFileSync(REPORT_PATH, report, 'utf8');
  writeFileSync(METRICS_PATH, JSON.stringify({
    ...metrics,
    byPhase: Object.fromEntries(metrics.byPhase),
    overall,
    phaseRows,
    checks,
    passed,
  }, null, 2), 'utf8');

  console.log(`\nОтчёт: ${REPORT_PATH}`);
  console.log(`Метрики: ${METRICS_PATH}`);
  console.log(passed ? 'ИТОГ: PASS' : 'ИТОГ: FAIL');
  if (!passed) process.exitCode = 1;
}

function renderReport({ overall, phaseRows, statusCounts, users, joined, createdGames, activeSubscriptions, checks, passed, serverErrors, rateLimited }) {
  const fmt = (value) => value.toFixed(1);
  const statusLines = Object.entries(statusCounts)
    .sort(([a], [b]) => Number(a) - Number(b))
    .map(([status, count]) => `| ${status} | ${count} |`)
    .join('\n');
  const phaseLines = phaseRows.map((row) =>
    `| ${row.phase} | ${row.count} | ${fmt(row.avg)} | ${fmt(row.p50)} | ${fmt(row.p95)} | ${fmt(row.p99)} | ${fmt(row.max)} | ${row.non2xx} |`,
  ).join('\n');
  const checkLines = checks.map((item) => `| ${item.ok ? '✅' : '❌'} | ${item.name} | ${item.detail ?? ''} |`).join('\n');
  return `# Отчёт нагрузочного тестирования Group Game

**Дата:** ${new Date().toISOString()}  
**Коммит:** \`${COMMIT}\`  
**Цель:** \`${BASE}\` (режим **${opt('mode', 'Test/Development')}**, БД тестового контура; Production не используется)  
**Параметры:** ${USERS} пользователей, ${GAMES} игр, ${ORGANIZERS} организаторов, конкурентность ${CONCURRENCY}, rate limiting выключен.  
**Префикс тестовых данных:** \`${PREFIX}\`  
**Итог:** ${passed ? '**PASS**' : '**FAIL**'}

## Сценарий

- Регистрация и вход ${USERS} пользователей;
- выдача Premium ${ORGANIZERS} организаторам (ручная активация администратором);
- создание ${GAMES} игр, редактирование/отмена части игр;
- просмотр каталога/карточек/участников, запись и отмена участия, «мои игры», уведомления, профиль;
- создание жалоб и их решение модератором/администратором;
- подписка: checkout → simulate-payment → confirm-payment (${PAYERS} пользователей);
- админ-разделы: dashboard, пользователи, игры, подписки, жалобы;
- запросы тайлов карты.

## Проверки

| OK | Проверка | Детали |
|---|---|---|
${checkLines}

## Итоги по данным

| Метрика | Значение |
|---|---|
| Зарегистрировано/вошло пользователей | ${users.length} / ${USERS} |
| Создано игр | ${createdGames.length} / ${GAMES} |
| Записалось на игры | ${joined} |
| Активных подписок после оплаты | ${activeSubscriptions} / ${PAYERS} |
| Всего HTTP-запросов | ${overall.count} |
| Ошибочных HTTP (5xx/сеть) | ${serverErrors.length} |
| 429 Too Many Requests | ${rateLimited.length} |

## Латентность

| Метрика | Значение, мс |
|---|---|
| Среднее | ${fmt(overall.avg)} |
| p50 | ${fmt(overall.p50)} |
| p95 | ${fmt(overall.p95)} |
| p99 | ${fmt(overall.p99)} |
| Максимум | ${fmt(overall.max)} |

### По фазам сценария

| Фаза | Запросов | avg | p50 | p95 | p99 | max | не-2xx |
|---|---:|---:|---:|---:|---:|---:|---:|
${phaseLines}

## HTTP-статусы

| Статус | Количество |
|---:|---:|
${statusLines}

> Это нагрузочная имитация на тестовом контуре: реальные браузеры/мобильные клиенты не запускались
> (их покрывают отдельные Playwright/E2E-проверки), данные тестовые и не затрагивают Production-БД.
`;
}

main().catch((error) => {
  console.error('Ошибка нагрузочного теста:', error);
  process.exitCode = 1;
});
