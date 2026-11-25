# Group Game — панель администратора (`apps/admin-web`)

Одно SPA с двумя зонами: **кабинет игрока** (`/play/**`, доступен любому пользователю) и
**панель администратора** (`/admin/**`, только Moderator/Administrator, ТЗ §18).
React 19 + TypeScript (strict) + Vite; интерфейс на русском, сине-белая дизайн-система из `AGENTS.md` §5.

## Кабинет игрока

| Раздел | Маршрут | Что внутри |
|---|---|---|
| Каталог игр | `/play` | поиск, фильтры по спорту/городу/датам/бесплатности, сортировка, пагинация |
| Карточка игры | `/play/games/:id` | детали, участники и резерв, запись/отмена, отмена игры организатором, посещаемость, оценки |
| Мои игры | `/play/my-games` | предстоящие/прошедшие, фильтр «я игрок / я организатор» |
| Создать игру | `/play/create` | форма создания (нужен `CREATE_GAME`; без Premium — экран апгрейда) |
| Уведомления | `/play/notifications` | in-app уведомления, отметки прочитанного |
| Профиль | `/play/profile` | личные данные, город, виды спорта и уровни, статистика, полученные оценки |
| Подписка | `/play/subscription` | тарифы, текущая подписка, тестовая активация, отключение автопродления |
| Настройки | `/play/settings` | матрица уведомлений: push/email/in-app по типам событий |

## Языки интерфейса

Интерфейс доступен на русском, кыргызском и английском; переключатель — в шапке и на экране входа.
Выбор сохраняется в браузере (localStorage) и в профиле пользователя (preferredLanguage),
отправляется в API заголовком Accept-Language. Словари: src/i18n/ru.ts (источник) +
src/i18n/locales/{en,ky}.ts (плоские каталоги, паритет проверяется тестом).

## Панель администратора

## Возможности

| Раздел | Маршрут | Доступ | Что внутри |
|---|---|---|---|
| Дашборд | `/admin/dashboard` | Moderator, Administrator | KPI, график активности за 30 дней, распределение жалоб, быстрые действия |
| Пользователи | `/admin/users`, `/admin/users/:id` | Moderator, Administrator | список с поиском/фильтрами по роли и статусу; карточка: роли, смена статуса, сессии, подписка, игры, жалобы, блокировки |
| Игры | `/admin/games`, `/admin/games/:id` | Moderator, Administrator | фильтры по статусу/спорту/городу; детали, участники/резерв, история, отмена модератором |
| Шаблоны игр | `/admin/templates` | Moderator, Administrator | расписание повторяющихся игр, пауза/возобновление, удаление |
| Жалобы | `/admin/complaints` | Moderator, Administrator | очередь жалоб + панель решения (статус, санкция, комментарий) |
| Блокировки | `/admin/blacklist` | Moderator, Administrator | журнал блокировок организаторов, снятие блокировки |
| Подписки и тарифы | `/admin/subscriptions` | Administrator | CRUD тарифов, права (entitlements) с лимитами, подписки пользователей |
| Виды спорта и уровни | `/admin/sports` | Administrator | CRUD видов спорта и вложенных уровней |
| Города и площадки | `/admin/geography` | Administrator | CRUD городов и площадок, координаты, часовые пояса |
| Уведомления | `/admin/notifications` | Moderator (журнал), Administrator | журнал отправленных уведомлений + массовая рассылка по роли |
| Системные настройки | `/admin/settings` | Administrator | редактор ключ-значение с контролем несохранённых изменений |
| Статистика | `/admin/stats` | Moderator, Administrator | KPI и графики за период, группировка по дням/неделям |
| AuditLog | `/admin/audit` | Moderator, Administrator | журнал действий с фильтрами по действию/сущности/поиску |

Гостевой `/login`, страница 403 (`/403`) и 404. Доступ к маршрутам проверяется guard'ами
(`RequireAuth`, `RequireRole`), но **источник истины — backend**: сервер проверяет права на каждом
endpoint, скрытие пунктов меню не является защитой.

## Запуск

Требуется Node.js 24+ и npm 11+ (pnpm не используется). В корпоративной сети нужен прокси из
`.local/proxy.env`:

```powershell
$env:HTTP_PROXY  = "http://<user>:<pass>@proxy.karavay.spb.ru:8080"
$env:HTTPS_PROXY = $env:HTTP_PROXY
$env:NO_PROXY    = "localhost,127.0.0.1,::1"
$env:npm_config_cache = "C:\Git\My\GroupGame\.local\npm-cache"

cd apps\admin-web
npm install
npm run dev          # https://127.0.0.1:5173 (HTTPS)
```

Vite в dev-режиме работает по HTTPS (сертификат из `.local\certs`, см. `scripts/certs.ps1`) и проксирует`r`n`/api` на `https://127.0.0.1:5443` (`secure: false` для локального самоподписанного сертификата).
Сначала поднимите backend:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1
```

Демо-вход (создаётся сидером в Development):

* администратор — `admin@groupgame.local` / `Admin123!`;
* модератор — `moderator@groupgame.local` / `Moderator123!`.

### Работа без backend (mock-режим)

Встроенный mock API (`src/api/mock.ts`) реализует контракт `docs/API.md` на данных в памяти.
Создайте `apps/admin-web/.env.local` (или задайте переменную окружения) и перезапустите dev-сервер:

```dotenv
VITE_API_MOCK=true
```

В mock-режиме доступны те же демо-аккаунты; любая мутация (статус пользователя, отмена игры,
тарифы, справочники, рассылка) меняет данные до перезагрузки страницы. Основной способ проверки —
реальный backend: `VITE_API_MOCK=false` (значение по умолчанию).

### Переменные окружения

| Переменная | По умолчанию | Назначение |
|---|---|---|
| `VITE_API_BASE_URL` | `/api` | Базовый адрес REST API (в dev — через прокси Vite). Если задан абсолютный хост без `/api` (например `http://127.0.0.1:5080`), суффикс `/api` добавляется автоматически |
| `VITE_API_MOCK` | `false` | `true` — включить встроенный mock API |

## Проверки

```powershell
cd apps\admin-web
npm run build     # tsc --noEmit + vite build
npm test          # vitest run (jsdom, pool=threads)
npm run typecheck # только типы
```

Тесты (49 шт., 8 файлов):

* `src/api/client.test.ts` — Bearer-токен, авто-refresh на 401 с повтором запроса, single-flight
  refresh для параллельных запросов, очистка токенов при невалидном refresh, разбор ProblemDetails,
  сетевые ошибки, 204;
* `src/auth/guards.test.tsx` — редирект анонима на `/login`, рендер защищённого контента,
  экран 403 для модератора на административном разделе, допуск администратора;
* `src/App.test.tsx` — смоук маршрутизации: без сессии показывается экран входа с демо-доступами;
* `src/api/mock.test.ts` — смоук mock-режима: вход администратора, refresh, дашборд/статистика/аудит,
  отмена игры, решение по жалобе, сохранение настроек и рассылка;
* `src/lib/query.test.ts` — сериализация query: пустые значения, числа, булевы, массивы, кодирование;
* `src/lib/table.test.ts` — сортировка (стабильность, null в конце, русская локаль), цикл сортировки,
  пагинация, номера страниц с многоточиями;
* `src/lib/format.test.ts` — деньги, даты/время с часовым поясом, числа, проценты, длительности,
  русские склонения, инициалы;
* `src/lib/access.test.ts` — ролевая модель Moderator/Administrator.

> В песочнице DSH форк-процессы Vitest блокируются (`spawn EPERM`), поэтому в `vite.config.ts`
> принудительно задан `test.pool = 'threads'`.

## Архитектура

```
src/
  api/
    client.ts      fetch-обёртка: baseUrl, Bearer, refresh по 401, ProblemDetails → ApiError,
                   access-токен в памяти, refresh-токен в localStorage
    endpoints.ts   типизированные вызовы API (adminApi, referenceApi, notificationsApi) +
                   нормализация ответов, форма которых в docs/API.md описана не полностью
    types.ts       DTO контракта docs/API.md (единственное место описания серверных структур)
    mock.ts        встроенный mock backend (VITE_API_MOCK=true)
    errors.ts      ApiError + человекочитаемые сообщения
  auth/            AuthProvider (восстановление сессии по refresh), RequireAuth, RequireRole
  components/
    layout/        AppLayout, Sidebar (сворачивается, адаптив desktop/tablet), Topbar
    ui/            Button, Card, Badge, DataTable, Pagination, Modal, ConfirmDialog, Toast,
                   Skeleton, States (QueryState/Empty/Error), Field, Tabs, StatCard, Avatar…
  hooks/           useDebouncedValue, usePageTitle
  i18n/            русский словарь (все статические строки UI)
  lib/             format (даты/деньги/склонения), table (сортировка/пагинация), query
                   (сериализация), access (роли), status (тона бейджей)
  pages/           по странице на раздел
  styles/global.css дизайн-система
```

Состояние экранов: `skeleton → error (+retry) → empty (с CTA) → успех`. Данные запрашиваются
через React Query, мутации инвалидируют соответствующие ключи кэша; все уведомления об успехе/ошибке
показываются тостами.

## Уточнения контракта (не описаны в `docs/API.md`)

Панель рассчитана на формы ответов, которых нет в документации; для устойчивости `endpoints.ts`
принимает как массив, так и `PagedResult`/объект. Использованные допущения (backend должен
реализовать эти формы либо вернуть эквивалент — нормализация покроет распространённые варианты):

* `GET /api/admin/dashboard` — `{users:{total,active,blocked,newLast30Days}, games:{total,open,completed,cancelled,createdLast30Days}, complaints:{total,new,inReview,resolved}, subscriptions:{active,total,mrr}, trends:[{date,users,games,complaints}]}`.
* `GET /api/admin/users/{id}` — `{user, sessions, subscription, games, complaints, blacklist, stats}`.
* `GET /api/admin/blacklist` + `DELETE /api/admin/blacklist/{id}` — админский журнал блокировок
  (в `docs/API.md` есть только личный blacklist организатора).
* `GET /api/admin/notifications` — пагинированный журнал; `POST /api/admin/notifications/broadcast`
  возвращает `{sentCount}`.
* `GET/PUT /api/admin/settings` — массив `{key,value,description,updatedAt}` либо словарь
  `key → value`; PUT принимает `{settings:{key:value}}`.
* `GET /api/admin/stats?from=&to=&groupBy=` — `{from,to,groupBy,totals,series:[{period,users,games,complaints,revenue}]}`.
* `GET /api/admin/subscriptions` — пагинированный список подписок `{id,userId,userName,userEmail,planCode,planName,status,startedAt,endsAt,autoRenew,priceAmount,currency}`.
* `POST /api/game-templates/{id}/pause` и `DELETE /api/game-templates/{id}` используются
  модератором для управления шаблонами (контракт организатора).

## Известные ограничения

* Тёмная тема не требуется по ТЗ и не реализована.
* Сортировка в таблицах клиентская в пределах текущей страницы (серверный `sort` в контракте
  админских списков не описан); пагинация — серверная.
* В mock-режиме нет эмуляции ролей на уровне сервера: 403-экран показывается guard'ом панели,
  а не mock-API.
* Upload изображений и онлайн-платежи в панели не реализуются (вне зоны §18).
