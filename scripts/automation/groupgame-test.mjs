#!/usr/bin/env node
/**
 * «groupgame test» — сквозной сценарий на живом стенде (по умолчанию https://mygroupgame.ru).
 *
 * За прогон:
 *  1. Входит администратором.
 *  2. Регистрирует 5 новых игроков и подтверждает им email из админки.
 *  3. Каждый игрок входит в свой аккаунт, как реальный пользователь.
 *  4. Случайному числу игроков активирует Premium (симулятор оплаты + подтверждение админа,
 *     либо ручная активация, если платёжный провайдер в Production отключён).
 *  5. Premium-игроки создают игры; случайно кто-то из остальных пробует создать игру
 *     и получает отказ 403.
 *  6. Случайная часть игроков записывается на игры (кто-то в резерв), случайно отменяет
 *     запись, организатор случайно исключает участника, иногда игра отменяется.
 *  7. Игроки случайно подают жалобы, администратор их рассматривает.
 *  8. На следующем прогоне организатор отмечает посещаемость и проверяет оплату
 *     завершённых игр прошлых прогонов (тоже случайно; иногда пропускает отметку).
 *
 * Конфигурация: .local/automation/config.json (не коммитится) или env:
 *   GROUPGAME_BASE_URL, GROUPGAME_ADMIN_EMAIL, GROUPGAME_ADMIN_PASSWORD,
 *   GROUPGAME_INSECURE_TLS=0|1, GROUPGAME_TEST_CONFIG (путь к файлу конфигурации).
 */
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const SCRIPT_DIR = path.dirname(fileURLToPath(import.meta.url));
const REPO_ROOT = path.resolve(SCRIPT_DIR, '..', '..');
const CONFIG_PATH = process.env.GROUPGAME_TEST_CONFIG
  ? path.resolve(process.env.GROUPGAME_TEST_CONFIG)
  : path.join(REPO_ROOT, '.local', 'automation', 'config.json');
const DATA_DIR = path.dirname(CONFIG_PATH);
const STATE_PATH = path.join(DATA_DIR, 'state.json');
const LOG_DIR = path.join(DATA_DIR, 'logs');
const SUMMARY_PATH = path.join(DATA_DIR, 'runs.jsonl');

const USER_COUNT = 5;
const KEEP_RUNS_DAYS = 14;
const MAX_429_RETRIES = 6;
// Стенд делит лимиты по IP между автоматизацией и живыми пользователями в браузере:
// auth — 20/мин, api — 300/мин. Держим запас, чтобы браузер не получал 429.
const AUTH_GAP_MS = 3500;
const API_GAP_MS = 400;
let lastAuthAt = 0;
let lastApiAt = 0;

// --------------------------------------------------------------------------- setup

function loadConfig() {
  let file = {};
  if (fs.existsSync(CONFIG_PATH)) {
    try {
      file = JSON.parse(fs.readFileSync(CONFIG_PATH, 'utf8'));
    } catch (error) {
      throw new Error(`Не удалось прочитать ${CONFIG_PATH}: ${error.message}`);
    }
  }

  const config = {
    baseUrl: process.env.GROUPGAME_BASE_URL || file.baseUrl || 'https://mygroupgame.ru',
    adminEmail: process.env.GROUPGAME_ADMIN_EMAIL || file.adminEmail,
    adminPassword: process.env.GROUPGAME_ADMIN_PASSWORD || file.adminPassword,
    insecureTls: process.env.GROUPGAME_INSECURE_TLS
      ? process.env.GROUPGAME_INSECURE_TLS !== '0'
      : file.insecureTls !== false,
  };

  if (!config.adminEmail || !config.adminPassword) {
    throw new Error(
      `Не заданы данные администратора. Создайте ${CONFIG_PATH} с полями ` +
        '{"baseUrl":"https://mygroupgame.ru","adminEmail":"...","adminPassword":"...","insecureTls":true} ' +
        'или задайте GROUPGAME_ADMIN_EMAIL и GROUPGAME_ADMIN_PASSWORD.',
    );
  }

  config.baseUrl = config.baseUrl.replace(/\/+$/, '');
  return config;
}

const cfg = loadConfig();
if (cfg.insecureTls) {
  // На этом стенде сертификат не проходит проверку Windows/Node; стенд принадлежит владельцу задачи.
  process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
}

fs.mkdirSync(LOG_DIR, { recursive: true });
const stamp = new Date().toISOString().replace(/[-:]/g, '').replace('T', '-').slice(0, 15);
const runId = `${stamp}-${crypto.randomBytes(2).toString('hex')}`;
const logPath = path.join(LOG_DIR, `run-${runId}.log`);
const logStream = fs.createWriteStream(logPath, { flags: 'a' });

const summary = {
  runId,
  baseUrl: cfg.baseUrl,
  startedAt: new Date().toISOString(),
  users: [],
  premium: [],
  games: [],
  complaints: [],
  deniedCreates: [],
  previousAttendance: [],
  failures: [],
  finishedAt: null,
  ok: false,
};

function log(message) {
  const line = `[${new Date().toISOString()}] ${message}`;
  console.log(line);
  logStream.write(line + '\n');
}

function sleep(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

function randomInt(min, max) {
  return min + crypto.randomInt(max - min + 1);
}

function pick(list) {
  return list[crypto.randomInt(list.length)];
}

function chance(percent) {
  return randomInt(1, 100) <= percent;
}

function shuffled(list) {
  const copy = [...list];
  for (let index = copy.length - 1; index > 0; index -= 1) {
    const swap = crypto.randomInt(index + 1);
    [copy[index], copy[swap]] = [copy[swap], copy[index]];
  }
  return copy;
}

function short(value) {
  const text = typeof value === 'string' ? value : JSON.stringify(value);
  if (!text) return '';
  return text.length > 400 ? text.slice(0, 400) + '…' : text;
}

// ----------------------------------------------------------------------------- api

async function pace(apiPath) {
  const isAuth = apiPath.startsWith('/auth/');
  const gap = isAuth ? AUTH_GAP_MS : API_GAP_MS;
  const last = isAuth ? lastAuthAt : lastApiAt;
  const wait = last + gap + crypto.randomInt(200) - Date.now();
  if (wait > 0) await sleep(wait);
  if (isAuth) lastAuthAt = Date.now();
  else lastApiAt = Date.now();
}

async function request(method, apiPath, options = {}, token) {
  const url = `${cfg.baseUrl}/api${apiPath}`;
  const headers = { Accept: 'application/json' };
  if (options.body !== undefined) headers['Content-Type'] = 'application/json';
  if (token) headers.Authorization = `Bearer ${token}`;

  for (let attempt = 1; ; attempt += 1) {
    await pace(apiPath);
    const response = await fetch(url, {
      method,
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      signal: AbortSignal.timeout(45_000),
    });

    const text = await response.text();
    let data = null;
    if (text) {
      try {
        data = JSON.parse(text);
      } catch {
        data = text;
      }
    }

    // Стенд лимитирует auth-запросы (20/мин на IP). Ждём и повторяем.
    if (response.status === 429 && attempt <= MAX_429_RETRIES) {
      const retryAfter = Number(response.headers.get('retry-after')) || 0;
      const waitMs = Math.min(90_000, Math.max(retryAfter * 1000, 12_000 * attempt));
      log(
        `  ${method} ${apiPath} → 429 (лимит запросов); повтор через ${Math.round(waitMs / 1000)} с, ` +
          `попытка ${attempt}/${MAX_429_RETRIES}`,
      );
      await sleep(waitMs);
      continue;
    }

    log(`  ${method} ${apiPath} → ${response.status}`);
    if (!response.ok) {
      const detail = data && typeof data === 'object'
        ? data.detail || data.title || data.message || JSON.stringify(data.errors ?? data)
        : data;
      const error = new Error(`${method} ${apiPath} → ${response.status}: ${short(detail)}`);
      error.status = response.status;
      error.data = data;
      throw error;
    }

    return data;
  }
}

async function api(method, apiPath, options = {}) {
  try {
    return await request(method, apiPath, options, options.token);
  } catch (error) {
    // Стенд иногда отвечает 401 на только что выданный токен; повторяем после нового входа.
    if (error.status !== 401 || !options.reauth) throw error;
    log('  Получен 401; выполняю повторный вход и повторяю запрос.');
    const token = await options.reauth();
    return request(method, apiPath, options, token);
  }
}

async function login(email, password, deviceName) {
  return api('POST', '/auth/login', { body: { email, password, deviceName } });
}

// --------------------------------------------------------------------------- state

function loadState() {
  if (!fs.existsSync(STATE_PATH)) return { runs: [] };
  try {
    const parsed = JSON.parse(fs.readFileSync(STATE_PATH, 'utf8'));
    return Array.isArray(parsed.runs) ? parsed : { runs: [] };
  } catch (error) {
    log(`Не удалось прочитать state.json, начинаю с пустого: ${error.message}`);
    return { runs: [] };
  }
}

function saveState(state) {
  fs.mkdirSync(DATA_DIR, { recursive: true });
  const tmp = `${STATE_PATH}.tmp`;
  fs.writeFileSync(tmp, JSON.stringify(state, null, 2), 'utf8');
  fs.renameSync(tmp, STATE_PATH);
}

function pruneRuns(state) {
  const cutoff = Date.now() - KEEP_RUNS_DAYS * 24 * 3600 * 1000;
  state.runs = state.runs
    .filter((run) => new Date(run.startedAt).getTime() >= cutoff)
    .slice(-20);
}

// ------------------------------------------------------------------------- helpers

function newPassword() {
  return `Gg${crypto.randomBytes(7).toString('hex')}7`;
}

function assert(condition, message) {
  if (!condition) throw new Error(message);
}

function attendanceMark(participant) {
  const roll = randomInt(1, 100);
  let status;
  if (roll <= 78) status = 'Attended';
  else if (roll <= 93) status = 'NoShow';
  else status = 'Excused';

  const paid = status === 'Attended' ? chance(85) : status === 'Excused' ? chance(50) : false;

  return {
    userId: participant.userId,
    status,
    comment: status === 'Attended' ? 'Автотест: пришёл' : status === 'NoShow' ? 'Автотест: не пришёл' : 'Автотест: уважительная причина',
    paid,
  };
}

const gameBody = (sport, city, start, index, name) => ({
  sportId: sport.id,
  name,
  levelId: null,
  venueId: null,
  customAddress: `${city.name}, автотестовая площадка`,
  startDateTimeUtc: start.toISOString(),
  durationMinutes: 60,
  timeZoneId: 'Europe/Moscow',
  maxPlayers: randomInt(2, 3),
  priceAmount: chance(50) ? 500 : 0,
  currency: 'RUB',
  description: `Автоматическая проверка сценария groupgame test (игра ${index + 1}).`,
  rules: 'Тестовая игра. Не записывайтесь.',
  visibility: 'Public',
  cancellationDeadlineHours: 0,
  cityId: city.id,
  format: 'Game',
  allowPlayerTeams: true,
  maxPlayersPerBooking: 1,
  minParticipants: 0,
});

// --------------------------------------------------- прошлые прогоны: посещаемость/оплата

async function processPreviousGames(state) {
  const processed = [];

  for (const run of state.runs) {
    for (const game of run.games ?? []) {
      if (game.attendanceDone) continue;

      const readyAt = new Date(game.startDateTimeUtc).getTime() + (game.durationMinutes + 20) * 60_000;
      if (Date.now() < readyAt) continue;

      if (!game.organizerEmail || !game.organizerPassword) {
        game.attendanceDone = true;
        continue;
      }

      try {
        const session = await login(game.organizerEmail, game.organizerPassword, 'groupgame-test-attendance');
        const reauth = async () => {
          const refreshed = await login(game.organizerEmail, game.organizerPassword, 'groupgame-test-attendance');
          session.accessToken = refreshed.accessToken;
          return session.accessToken;
        };
        const dto = await api('GET', `/games/${game.id}`, { token: session.accessToken, reauth });

        if (dto.status === 'Cancelled' || dto.status === 'Draft') {
          game.attendanceDone = true;
          continue;
        }

        if (dto.status !== 'Completed') {
          game.attempts = (game.attempts ?? 0) + 1;
          if (game.attempts >= 6) game.attendanceDone = true;
          log(`  Игра ${game.id} ещё не завершена (${dto.status}); попытка ${game.attempts}/6`);
          continue;
        }

        // Реальный организатор иногда забывает про отметку — имитируем это.
        if (game.attempts === 0 && chance(10)) {
          game.attendanceDone = true;
          log(`  Организатор ${game.organizerEmail} не провёл отметку игры ${game.name ?? game.id} (имитация)`);
          continue;
        }

        const participants = await api('GET', `/games/${game.id}/participants`);
        const marks = (participants.main ?? []).map(attendanceMark);

        if (marks.length > 0) {
          await api('POST', `/games/${game.id}/attendance`, {
            token: session.accessToken,
            reauth,
            body: { marks },
          });
          const result = await api('GET', `/games/${game.id}/attendance`, { token: session.accessToken, reauth });
          assert(
            (result.marks ?? []).length >= marks.length,
            `Посещаемость игры ${game.id} не сохранилась полностью`,
          );
          const paidCount = (result.marks ?? []).filter((mark) => mark.paid).length;
          log(
            `  Организатор проверил оплату игры ${game.name ?? game.id}: ` +
              `${marks.length} отметок, оплачено ${paidCount}`,
          );
          processed.push({ gameId: game.id, marks: marks.length, paid: paidCount });
        } else {
          processed.push({ gameId: game.id, marks: 0, paid: 0 });
        }

        game.attendanceDone = true;
      } catch (error) {
        game.attempts = (game.attempts ?? 0) + 1;
        log(`  Не удалось отметить посещаемость игры ${game.id}: ${error.message}`);
        if (game.attempts >= 6) game.attendanceDone = true;
      }
    }
  }

  return processed;
}

// ---------------------------------------------------------------------- main flow

async function main() {
  log(`=== groupgame test ${runId} → ${cfg.baseUrl} ===`);
  log(`Конфигурация: ${CONFIG_PATH}`);
  if (cfg.insecureTls) log('Проверка TLS-сертификата отключена (insecureTls).');

  const state = loadState();
  pruneRuns(state);

  // 1. Справочники и доступность стенда.
  const sports = await api('GET', '/sports');
  const cities = await api('GET', '/cities');
  assert(Array.isArray(sports) && sports.length > 0, 'В справочнике нет активных видов спорта');
  assert(Array.isArray(cities) && cities.length > 0, 'В справочнике нет активных городов');
  const sport = pick(sports);
  const city = pick(cities);
  log(`Справочники: спорт «${sport.name}», город «${city.name}»`);

  // 2. Администратор.
  const admin = await login(cfg.adminEmail, cfg.adminPassword, 'groupgame-test-admin');
  assert(
    Array.isArray(admin.user?.roles) && admin.user.roles.includes('Administrator'),
    'Учётная запись не является администратором',
  );
  const adminReauth = async () => {
    const session = await login(cfg.adminEmail, cfg.adminPassword, 'groupgame-test-admin');
    admin.token = session.accessToken;
    return admin.token;
  };
  log(`Администратор: ${admin.user.email}`);

  // 3. Посещаемость и оплаты прошлых прогонов.
  summary.previousAttendance = await processPreviousGames(state);
  saveState(state);

  // 4. Регистрация новых пользователей.
  summary.users = [];
  for (let index = 1; index <= USER_COUNT; index += 1) {
    const email = `autotest+${runId}-${index}@mygroupgame.ru`;
    const password = newPassword();
    const response = await api('POST', '/auth/register', {
      body: {
        email,
        password,
        firstName: 'Автотест',
        lastName: `Игрок ${runId} ${index}`,
        cityId: city.id,
        preferredLanguage: 'ru',
      },
    });

    summary.users.push({ id: response.user.id, email, password, token: response.accessToken, refresh: response.refreshToken });
    log(`  Зарегистрирован ${email}`);
  }

  const asUser = (user, method, apiPath, body) =>
    api(method, apiPath, {
      token: user.token,
      body,
      reauth: async () => {
        const session = await login(user.email, user.password, 'groupgame-test-user');
        user.token = session.accessToken;
        return user.token;
      },
    });

  // 5. Админ подтверждает email.
  for (const user of summary.users) {
    const details = await api('POST', `/admin/users/${user.id}/confirm-email`, {
      token: admin.token,
      reauth: adminReauth,
    });
    assert(details.emailConfirmed === true, `Email ${user.email} не подтвердился`);
    log(`  Email подтверждён: ${user.email}`);
  }

  // 6. Каждый игрок входит в свой аккаунт, как реальный пользователь.
  for (const user of summary.users) {
    const session = await login(user.email, user.password, pick(['groupgame-test-web', 'groupgame-test-mobile']));
    user.token = session.accessToken;
    user.refresh = session.refreshToken;
    log(`  Вход выполнен: ${user.email}`);
  }

  // 7. Случайным игрокам — Premium через оплату и подтверждение админом.
  const premiumCount = randomInt(1, Math.min(3, summary.users.length));
  const premiumUsers = shuffled(summary.users).slice(0, premiumCount);

  for (const user of premiumUsers) {
    let subscription = null;
    let method = 'admin';

    try {
      subscription = await asUser(user, 'POST', '/subscriptions/checkout', {
        planCode: 'premium',
        provider: 'Simulated',
      });
    } catch (error) {
      if (error.status !== 503) throw error;
      log(`  Онлайн-оплата недоступна (${error.message}); активирую Premium вручную из админки.`);
    }

    if (subscription) {
      if (subscription.status !== 'Active') {
        try {
          subscription = await asUser(user, 'POST', `/subscriptions/${subscription.id}/simulate-payment`);
          subscription = await api('POST', `/admin/subscriptions/${subscription.id}/confirm-payment`, {
            token: admin.token,
            reauth: adminReauth,
          });
          method = 'payment';
        } catch (error) {
          if (error.status !== 503) throw error;
          await api('POST', `/admin/subscriptions/${subscription.id}/reject-payment`, {
            token: admin.token,
            reauth: adminReauth,
            body: { reason: 'Автотест: симулятор оплаты недоступен' },
          });
          subscription = null;
        }
      }
    }

    if (!subscription || subscription.status !== 'Active') {
      // Иногда оплата не проходит и админ активирует тариф вручную.
      subscription = await api('POST', '/admin/subscriptions/activate', {
        token: admin.token,
        reauth: adminReauth,
        body: {
          userId: user.id,
          planCode: 'premium',
          durationMonths: 1,
          reason: 'groupgame test: случайная активация Premium',
        },
      });
      method = 'admin';
    }

    assert(subscription.status === 'Active', `Premium не активировался для ${user.email}`);

    const mine = await asUser(user, 'GET', '/subscriptions/me');
    const codes = (mine.entitlements ?? []).map((entry) => entry.code);
    assert(codes.includes('CREATE_GAME'), `Нет права CREATE_GAME у ${user.email}: ${codes.join(',')}`);

    user.premium = true;
    summary.premium.push({ email: user.email, method });
    log(`  Premium активен: ${user.email} (${method === 'payment' ? 'через оплату' : 'админом'})`);
  }

  // 8. Premium-игроки создают игры; иногда кто-то создаёт две.
  const plannedGames = [];
  for (const organizer of premiumUsers) {
    const gamesToCreate = chance(25) ? 2 : 1;
    for (let index = 0; index < gamesToCreate; index += 1) {
      const start = new Date(Date.now() + randomInt(45, 90) * 60_000);
      const name = `Автотест ${runId} · Игра ${plannedGames.length + 1}`;
      const game = await asUser(organizer, 'POST', '/games', gameBody(sport, city, start, plannedGames.length, name));

      plannedGames.push({
        id: game.id,
        name: game.name,
        organizerId: organizer.id,
        organizerEmail: organizer.email,
        organizerPassword: organizer.password,
        startDateTimeUtc: start.toISOString(),
        durationMinutes: 60,
        attendanceDone: false,
        attempts: 0,
        joined: 0,
        left: 0,
        removed: 0,
        cancelled: false,
      });
      log(`  Создана игра ${game.name} (${game.id}) организатором ${organizer.email}`);
    }
  }

  // 9. Иногда обычный игрок пробует создать игру и получает отказ (нет Premium).
  const nonPremium = summary.users.filter((user) => !user.premium);
  if (nonPremium.length > 0 && chance(70)) {
    const user = pick(nonPremium);
    const start = new Date(Date.now() + 60 * 60_000);
    try {
      await asUser(user, 'POST', '/games', gameBody(sport, city, start, 0, `Автотест ${runId} · Отказ`));
      throw new Error(`Игрок без Premium создал игру: ${user.email}`);
    } catch (error) {
      if (error.status !== 403) throw error;
      summary.deniedCreates.push(user.email);
      log(`  Игрок без Premium получил отказ 403 при создании игры: ${user.email}`);
    }
  }

  // 10. Случайная часть остальных игроков записывается на игры (часть уходит в резерв).
  for (const game of plannedGames) {
    const joiners = shuffled(summary.users.filter((user) => user.id !== game.organizerId));
    const joinCount = randomInt(1, joiners.length);
    for (const user of joiners.slice(0, joinCount)) {
      const participation = await asUser(user, 'POST', `/games/${game.id}/join`, { guests: 0 });
      game.joined += 1;
      log(
        `  ${user.email} → ${participation.status} ` +
          `(${participation.occupiedPlaces}/${participation.occupiedPlaces + participation.freePlaces})`,
      );
    }
  }

  for (const game of plannedGames) {
    const participants = await api('GET', `/games/${game.id}/participants`);
    assert((participants.main ?? []).length > 0, `В игре ${game.id} нет основного списка`);
    log(
      `  Игра ${game.name}: основной список ${participants.main.length}, резерв ${participants.waitlist.length}`,
    );
  }

  // 11. Игрок случайно отменяет запись — из резерва должен продвинуться участник.
  const leaveCandidates = shuffled(plannedGames.filter((game) => !game.cancelled));
  for (const game of leaveCandidates.slice(0, chance(75) ? randomInt(1, 2) : 0)) {
    const participants = await api('GET', `/games/${game.id}/participants`);
    const mainOthers = (participants.main ?? []).filter((item) => item.userId !== game.organizerId);
    const leaver = mainOthers.length > 0 ? pick(mainOthers) : null;
    const user = summary.users.find((item) => item.id === leaver?.userId);
    if (!user) continue;

    const waitlistBefore = participants.waitlist.length;
    await asUser(user, 'POST', `/games/${game.id}/leave`, { reason: 'Автотест: отмена записи' });
    game.left += 1;

    const after = await api('GET', `/games/${game.id}/participants`);
    if (waitlistBefore > 0) {
      assert(
        after.waitlist.length === waitlistBefore - 1,
        `Из резерва не продвинулся участник после отмены (${waitlistBefore} → ${after.waitlist.length})`,
      );
    }
    log(`  ${user.email} отменил запись в ${game.name}; резерв ${waitlistBefore} → ${after.waitlist.length}`);
  }

  // 12. Организатор случайно исключает участника.
  for (const game of leaveCandidates.slice(0, chance(60) ? 1 : 0)) {
    const participants = await api('GET', `/games/${game.id}/participants`);
    const removed = (participants.main ?? []).find((item) => item.userId !== game.organizerId);
    const organizer = summary.users.find((user) => user.id === game.organizerId);
    if (!removed || !organizer) continue;

    await asUser(organizer, 'POST', `/games/${game.id}/participants/${removed.userId}/remove`, {
      reason: 'Автотест: исключение участника организатором',
    });
    game.removed += 1;
    log(`  Организатор исключил ${removed.displayName} из ${game.name}`);
  }

  // 13. Случайные жалобы игроков и решение администратора.
  const complaintCount = plannedGames.length > 0 ? randomInt(1, 2) : 0;
  for (let index = 0; index < complaintCount; index += 1) {
    const game = pick(plannedGames);
    const organizer = summary.users.find((user) => user.id === game.organizerId);
    const reporter = pick(summary.users.filter((user) => user.id !== organizer?.id));

    const complaint = index === 0
      ? await asUser(reporter, 'POST', '/complaints', {
        targetType: 'Game',
        targetUserId: null,
        targetGameId: game.id,
        category: 'Other',
        description: `Автотест ${runId}: проверка жалобы на игру и её модерации.`,
      })
      : await asUser(reporter, 'POST', '/complaints', {
        targetType: 'User',
        targetUserId: organizer.id,
        targetGameId: null,
        category: 'NoShow',
        description: `Автотест ${runId}: проверка жалобы на игрока.`,
      });
    summary.complaints.push({ id: complaint.id, target: index === 0 ? 'Game' : 'User' });
    log(`  Жалоба подана: ${index === 0 ? 'на игру' : 'на игрока'} (${complaint.id})`);
  }

  if (summary.complaints.length > 0) {
    const queue = await api('GET', '/admin/complaints?status=New&pageSize=50', {
      token: admin.token,
      reauth: adminReauth,
    });
    const queueIds = new Set((queue.items ?? []).map((item) => item.id));
    for (const complaint of summary.complaints) {
      assert(queueIds.has(complaint.id), `Жалоба ${complaint.id} не попала в очередь модерации`);
      const resolved = await api('PUT', `/admin/complaints/${complaint.id}`, {
        token: admin.token,
        reauth: adminReauth,
        body: {
          status: 'Rejected',
          resolution: 'None',
          resolutionNote: 'Автотест: жалоба проверена и отклонена',
          blockDurationDays: null,
        },
      });
      assert(resolved.complaint?.status === 'Rejected', `Жалоба ${complaint.id} не закрыта`);
    }
    log(`  Жалобы рассмотрены администратором: ${summary.complaints.length}`);
  }

  // 14. Администратор видит пользователей, игры и подписки.
  const search = encodeURIComponent(runId);
  const adminUsers = await api('GET', `/admin/users?search=${search}&page=1&pageSize=20`, {
    token: admin.token,
    reauth: adminReauth,
  });
  assert(
    (adminUsers.items ?? []).length >= USER_COUNT,
    `Админ-поиск нашёл ${(adminUsers.items ?? []).length} из ${USER_COUNT} пользователей`,
  );

  const adminGames = await api('GET', `/admin/games?search=${search}&page=1&pageSize=20`, {
    token: admin.token,
    reauth: adminReauth,
  });
  assert(
    (adminGames.items ?? []).length >= plannedGames.length,
    `Админ-поиск нашёл ${(adminGames.items ?? []).length} из ${plannedGames.length} игр`,
  );

  const premiumUser = premiumUsers[0];
  const adminSubscriptions = await api('GET', `/admin/subscriptions/users/${premiumUser.id}`, {
    token: admin.token,
    reauth: adminReauth,
  });
  assert(
    (adminSubscriptions ?? []).some((item) => item.status === 'Active' && item.planName === 'Premium'),
    `Админ не видит активный Premium у ${premiumUser.email}`,
  );

  log('  Админ-панель видит пользователей, игры и подписки');

  // 15. Организатор случайно отменяет игру (оставляем хотя бы одну игру для следующего прогона).
  if (plannedGames.length >= 2 && chance(50)) {
    const cancelled = pick(plannedGames);
    const organizer = summary.users.find((user) => user.id === cancelled.organizerId);
    if (organizer) {
      await asUser(organizer, 'POST', `/games/${cancelled.id}/cancel`, {
        reason: 'Автотест: отмена игры организатором',
      });
      cancelled.cancelled = true;
      cancelled.attendanceDone = true;
      log(`  Игра ${cancelled.name} отменена организатором`);
    }
  }

  // 16. Состояние для следующего прогона (посещаемость и оплаты после завершения игр).
  state.runs.push({
    runId,
    startedAt: new Date().toISOString(),
    users: summary.users.map(({ id, email, password }) => ({ id, email, password })),
    games: plannedGames,
  });
  pruneRuns(state);
  saveState(state);

  // 17. Завершение сессий.
  for (const user of [...summary.users, { refresh: admin.refreshToken }]) {
    if (!user.refresh) continue;
    try {
      await api('POST', '/auth/logout', { body: { refreshToken: user.refresh } });
    } catch (error) {
      log(`  Logout не удался: ${error.message}`);
    }
  }

  summary.games = plannedGames.map((game) => ({
    id: game.id,
    name: game.name,
    organizer: game.organizerEmail,
    joined: game.joined,
    left: game.left,
    removed: game.removed,
    cancelled: game.cancelled,
  }));
  summary.ok = true;
}

// ----------------------------------------------------------------------------- run

let exitCode = 0;
try {
  await main();
  log('=== Прогон завершён успешно ===');
} catch (error) {
  exitCode = 1;
  summary.failures.push({ message: error.message, status: error.status ?? null });
  log(`=== ОШИБКА: ${error.message} ===`);
  if (error.data) log(`Ответ API: ${short(error.data)}`);
} finally {
  summary.finishedAt = new Date().toISOString();
  try {
    fs.appendFileSync(SUMMARY_PATH, JSON.stringify(summary) + '\n', 'utf8');
  } catch (error) {
    console.error(`Не удалось записать ${SUMMARY_PATH}: ${error.message}`);
  }
  logStream.end();
  process.exitCode = exitCode;
}
