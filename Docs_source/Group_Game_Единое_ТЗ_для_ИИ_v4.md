# ЕДИНОЕ ТЕХНИЧЕСКОЕ ЗАДАНИЕ

## Group Game — backend, веб-приложение и мобильный клиент

**Версия 4.0 • 26 ноября 2026 • статус: актуальная (заменяет v3.0 от 9 ноября 2026)**

> Документ собран на основе `Group_Game_Единое_ТЗ_для_ИИ_v3.md` и всех замечаний, уточнений и
> дополнений, полученных и реализованных по ходу проекта. Он описывает **целевое состояние**
> системы: реализованное или принятое к реализации. Если требование в v4 противоречит v3 —
> действует v4; v3 остаётся историческим документом.
>
> Детали реализации, контрактов и тестов ведутся в отдельных документах-приложениях:
> `docs/API.md`, `docs/ARCHITECTURE.md`, `docs/DATABASE.md`, `docs/ER_DIAGRAM.md`,
> `docs/BUSINESS_RULES.md`, `docs/TESTING.md`, `docs/openapi.json`, ADR
> `docs/adr/0001-background-jobs-quartz.md`, `docs/adr/0002-cqrs.md`,
`docs/adr/0003-native-aot-not-used.md`, `docs/adr/0004-production-payments-external-tbd.md`, `README.md`.

---

## 0. Назначение документа

Документ предназначен для ИИ-разработчика и команды разработки и является единым источником
требований. На его основании проектируются и развиваются:

1. **Backend REST API** — ASP.NET Core / C# / .NET 10, PostgreSQL, EF Core, JWT, Quartz.NET.
2. **Веб-приложение** (одна SPA): панель администратора `/admin/**` и кабинет игрока `/play/**`.
3. **Мобильный клиент** — React Native + Expo + TypeScript (Android/iOS; web-сборка для отладки).
4. **Тестовая инфраструктура** — xUnit (unit + integration с реальной PostgreSQL), Vitest, Jest.

Цели продукта: корректная бизнес-логика записи/резервной очереди, безопасность, удобный
мобильный интерфейс, расширяемость новыми видами спорта, прозрачная монетизация подпиской.

### 0.1. История версий

| Версия | Дата | Содержание |
|---|---|---|
| 3.0 | 09.11.2026 | Базовое ТЗ: стек, модули, ограничения, этапы |
| **4.0** | **26.11.2026** | Полный реестр замечаний и дополнений (раздел 0.3), уточнённые требования по безопасности, оплате, режимам запуска, брендингу и мобильной сборке; актуальные контракты и критерии приёмки |

### 0.2. Как читать требования

- «MUST / ОБЯЗАТЕЛЬНО» — обязательное требование, нарушение = дефект.
- «SHOULD / РЕКОМЕНДУЕТСЯ» — допускается отступление с обоснованием.
- «Реализовано» — есть в текущем репозитории (ссылка на модуль/документ).
- «К доработке» — заявлено как следующий этап (раздел 29).
- При конфликте приоритет: безопасность → требования раздела 0.3 → остальные разделы v4 → v3.

### 0.3. Реестр замечаний и дополнений, учтённых в v4

Все пункты ниже получены в ходе работ (замечания заказчика, уточнения при реализации, аудит) и
являются обязательными требованиями v4. Статус: ✅ реализовано, 🔜 следующий этап.

| ID | Замечание / дополнение | Принятое решение | Статус |
|---|---|---|---|
| CR-01 | Сервисы должны работать только по HTTPS | API, Vite и Expo web работают только по TLS (API `https://127.0.0.1:5443`, web `https://127.0.0.1:5173`, Expo web через HTTPS-прокси `https://127.0.0.1:8082`); HTTP-листенеры не запускаются, HSTS + редирект | ✅ |
| CR-02 | Три режима запуска: Development, Test, Production | `ASPNETCORE_ENVIRONMENT` + `scripts/run-api.ps1 -Mode`; отдельные `appsettings.{Development,Test,Production}.json`; профили в `launchSettings.json` | ✅ |
| CR-03 | Production-база — только `GroupeGameBase` | Development/Test — `GroupeGameBaseTest`; Production — `GroupeGameBase`; интеграционные тесты — отдельная `GroupeGame_test` | ✅ |
| CR-04 | В Production оплата — через внешний реальный провайдер, не симулятор | Симулятор разрешён только Development/Test; `Simulated` в Production → fail fast. Провайдер пока не выбран, поэтому в Production временный `Payments:Provider=Disabled`: checkout → `503 PAYMENT_UNAVAILABLE`, подписку активирует администратор вручную. Когда провайдер выбран — реализация `IPaymentGateway` + `Payments:Provider=<провайдер>` (ADR-0004) | ✅ (внешний провайдер — 🔜) |
| CR-05 | В Production не должно быть демо-данных | Сидируются только роли, права, тарифы и администратор из `Seed__AdminEmail`/`Seed__AdminPassword`; демо-пользователи/игры — только Development/Test | ✅ |
| CR-06 | Админ должен вручную управлять подписками пользователей | Активация без оплаты (`provider=Manual`, срок), приостановка (`Suspended`), возобновление, удаление; только Administrator; `AuditLog` | ✅ |
| CR-07 | Платёжный сервис должен быть легко заменяемым | `IPaymentGateway`, `SimulatedPaymentGateway`, `DisabledPaymentGateway`, `PaymentGatewayResolver`; провайдер задаётся `Payments:Provider`; реальный сервис — новая реализация + регистрация | ✅ |
| CR-08 | Пользователь «оплачивает» Premium на странице-симуляторе, админ подтверждает | `checkout` → `Pending`; `simulate-payment` → `PendingApproval`; админ `confirm-payment` → `Active` (права выдаются) или `reject-payment` → `Cancelled`; до подтверждения прав нет | ✅ |
| CR-09 | Уведомление за 12 часов до игры | `NotificationType.Reminder12h`; `GameReminderJob` (каждые 10 мин); окна 24/12/3 настраиваются (`notifications.reminder_hours`), без дублей | ✅ |
| CR-10 | Логотип Group Games | Единый логотип во всех клиентах: веб (sidebar/вход/boot/favicon/PWA) и mobile (icon/adaptive/splash/onboarding/auth); исходники в `apps/*/public/brand`, `apps/mobile/assets` | ✅ |
| CR-11 | Сборка APK — только вручную | `scripts/build-apk.ps1` (JDK 17, Android SDK, ninja ≥1.12, обход MAX_PATH, prebuild-патчи, доверие dev-сертификату); release с JS-бандлом, debug-подпись, `-ApiUrl/-Arch/-Clean/-NoPrebuild`; автосборки в CI/скриптах нет | ✅ |
| CR-12 | Мобильная web-версия должна открываться | Dev-серверы: Metro `http://127.0.0.1:8081` + HTTPS-прокси `https://localhost:8082`; `node_modules` для dev-серверов — обычный каталог (короткий junction — только на время ручной сборки APK) | ✅ |
| CR-13 | Backend перевести на CQRS | ADR-0002: каждая мутация — `ICommand`, чтение — `IQuery`; handlers + диспетчеры, авторегистрация; endpoints тонкие | ✅ |
| CR-14 | Проверить качество кода и безопасность | Аудит: аудит-логи, rate limiting, CORS по доменам, JWT-политика, хеши refresh-токенов, валидация DTO, запрет SQLite, секреты только из окружения; отчёт и фиксы внесены | ✅ |
| CR-15 | Карта и геокодирование | Тайлы OSM проксируются backend с кэшем (`GET /api/map/tiles/{z}/{x}/{y}`); адрес→координаты через backend Nominatim-прокси/кэш (`/api/map/geocode`); клиенты не обращаются к OSM/Nominatim напрямую; `MapPickerModal`/`MapModal`, мобильный — системная карта через `Linking` | ✅ |
| CR-16 | Premium-залы организатора | Личные залы (`Venue.OwnerUserId`) видны только владельцу/админам; создание требует `CREATE_GAME`; конфликт времени на площадке — `409 VENUE_TIME_CONFLICT` | ✅ |
| CR-17 | Каталог по умолчанию — город пользователя | Фильтр по `User.CityId`, пользователь может сменить город в фильтрах | ✅ |
| CR-18 | Три языка интерфейса | ru (основной), ky, en — веб и mobile; паритет ключей проверяется тестами (`locales.test`); сервер локализует уведомления/ошибки по `PreferredLanguage`/`Accept-Language` | ✅ |
| CR-19 | Темы оформления | light / dark / system: веб — `ThemeProvider` + CSS-переменные, mobile — `ThemeProvider`/tokens; переключатель в шапке/настройках | ✅ |
| CR-20 | Единый формат ошибок и enum-строк | RFC 7807 ProblemDetails; enum-ы в PascalCase; стабильные коды (`VALIDATION_ERROR`, `CONFLICT`, `ENTITLEMENT_REQUIRED`, `PAYMENT_UNAVAILABLE`, …) | ✅ |
| CR-21 | Пагинация и фильтрация на сервере | `?page=&pageSize=` (pageSize ≤ 100), `PagedResult<T>`; поиск/сортировка только на сервере | ✅ |
| CR-22 | Идемпотентность и защита от гонок | Уникальные индексы, транзакции, PostgreSQL advisory lock (`AcquireGameLockAsync`) для join/leave/promotion; идемпотентная генерация шаблонов; идемпотентный webhook по `eventId` | ✅ |
| CR-23 | Уведомления по всем ключевым событиям | In-app + push (Expo, ретраи), настройки по типам/каналам; типы: запись, резерв, продвижение, отмена/изменение игры, напоминания 24/12/3, оценки, подписка, модерация, `ParticipantJoined/Left`, `AttendanceMarked` и др. | ✅ |
| CR-24 | Админ должен видеть и управлять платежами/подписками | Раздел «Подписки и тарифы»: фильтры по статусу/тарифу/пользователю, `paidAt`/`confirmedAt`, действия pause/resume/delete/confirm-payment/reject-payment, ручная активация; карточка пользователя | ✅ |
| CR-25 | Мобильное приложение: полный набор экранов | Splash/onboarding, auth (вход/регистрация/восстановление/сброс), лента, поиск/фильтры, игра, запись/резерв, мои игры, создание игры, шаблон, управление игрой, участники, посещаемость, профиль (спорт/уровни), отзывы, подписка (симулятор оплаты), уведомления, настройки, помощь, жалоба | ✅ |
| CR-26 | Мобильные токены — только в SecureStore | `expo-secure-store` для токенов; AsyncStorage — только пользовательские настройки | ✅ |
| CR-27 | Тесты как часть DoD | Backend: xUnit unit + integration на реальной PostgreSQL; web: Vitest; mobile: Jest; E2E-скрипты (`scripts/verify-*.mjs`), Playwright-проверки критичных сценариев | ✅ |
| CR-28 | Документация и контракт | OpenAPI (`/openapi/v1.json`, `docs/openapi.json`), Scalar UI, README, ADR, ER/DATABASE, BUSINESS_RULES, TESTING; API.md синхронизирован с кодом | ✅ |
| CR-29 | Реальные платёжные провайдеры | Архитектура готова: `IPaymentGateway` + регистрация; реальные ЮKassa/Stripe/Google Play/Apple IAP — следующий этап | 🔜 |
| CR-30 | Публикация в Google Play / App Store | Требуется собственный keystore/подпись, иконки store, EAS/CI-подпись; в репозитории только ручная debug-подпись APK | 🔜 |
| CR-31 | Каталог игр: список и карта | Две вкладки: «Список» (по умолчанию, текущий вид) и «На карте» — найденные игры на карте по координатам площадок; клик по маркеру открывает карточку игры; игры без координат не отображаются на карте (пояснение пользователю) | ✅ |
| CR-32 | В Production не показывать демо-доступы | Страница входа получает режим API через анонимный `GET /api/system/info`; в Production `demoAccessEnabled=false` и пустой список — блок «Демо-доступы» не рендерится. Демо-логины/пароли отдаются только Development/Test; mock-модуль грузится лениво, в production JS-бандле паролей нет | ✅ |
| CR-33 | Нагрузочное тестирование (≈1000 пользователей) | Симуляция реальной работы на тестовом контуре: регистрация/вход 1000 пользователей, 120 игр, Premium-организаторы, запись/отмена, уведомления, жалобы/модерация, оплата, админ-разделы; отчёт `docs/LOAD_TEST_REPORT.md`, скрипт `scripts/loadtest/simulate.mjs`. Production не затрагивается | ✅ |
| CR-34 | Пользователи: подписка в списке | В таблице «Пользователи» добавлены колонки «Подписка» (тариф + статус) и «Действует до» (срок); backend отдаёт `planCode` и `subscription` (planCode/planName/status/currentPeriodEnd) в списке `/api/admin/users` | ✅ |
| CR-35 | Универсальные события, а не только спорт | Добавлен формат события `Game/Training/Leisure/Meetup` (Игра/Тренировка/Отдых/Встреча), категории «Пикник и отдых» и «Встречи и обсуждения»; в каталоге фильтр «Формат», «Каталог игр» переименован в «Каталог»; формат отображается в карточке и карточке события | ✅ |
| CR-36 | Форматируемое описание и фото площадки | Описание поддерживает безопасный Markdown (заголовки, списки, жирный/курсив, ссылки) с предпросмотром; организатор загружает фото площадки (`POST /api/games/{id}/photo`), обложка видна в каталоге и карточке | ✅ |
| CR-37 | Информация об участниках | В списке участников — фото из профиля, уровень по категории события и надёжность (доля посещённых среди отмеченных, 0..100); фото задаётся в профиле (веб/мобильный) | ✅ |
| CR-38 | Несколько фото площадки | Организатор загружает несколько фото события/площадки; выбранное — обложка каталога, остальные — горизонтальная галерея в карточке; клик по фото открывает полноэкранный просмотр; выбор обложки и удаление фото | ✅ |
| CR-39 | Веб-регистрация игрока | На странице входа — ссылка «Зарегистрироваться»; форма регистрации (имя, фамилия, email, город, пароль с подтверждением, валидация) вызывает `POST /api/auth/register`, сохраняет сессию и ведёт в каталог; серверная политика пароля 8+ символов с буквой и цифрой | ✅ |
| CR-40 | Создатель может участвовать в своей игре | Кнопка «Записаться» доступна организатору (веб и mobile); сервер принимает запись, организатор появляется в списке участников с бейджем и может отменить участие по общим правилам | ✅ |
| CR-41 | Профиль организатора в режиме просмотра | Клик по имени организатора в деталях игры открывает публичный read-only профиль `/play/users/{id}` (фото, город, рейтинг, посещаемость, виды спорта), а не профиль текущего пользователя | ✅ |

---

## 1. Технологический стек (зафиксировано)

| Слой | Технологии и версии |
|---|---|
| Backend | ASP.NET Core / C# / **.NET 10** (`net10.0`, SDK 10.0.401), EF Core 10.0.15, Npgsql 10.0.4, FluentValidation 12.2, Quartz.NET 3.22, Serilog 11, Scalar 3.2 |
| БД | PostgreSQL (14+; локально PostgreSQL 14), миграции EF Core в репозитории |
| Web | React 19.3, TypeScript 5.9 strict, Vite 8.3, React Router 7, TanStack Query 5, Recharts 3, Vitest 5 |
| Mobile | React Native 0.88.1, Expo SDK 58 (`expo ~58.0.26`), Expo Router 58, React 19.3, TypeScript 5.9, Jest 30 |
| Auth | JWT Access Token (15 мин) + Refresh Token (30 дней, хранится хешем, ротация), PBKDF2-хеширование паролей |
| Фоновые задачи | **Quartz.NET** (ADR-0001); `BackgroundJobs:Enabled` для отключения в тестах |
| Архитектура backend | **CQRS** (ADR-0002), модульная регистрация (`IDependencyModule`), тонкие endpoints |
| API | REST/JSON, OpenAPI 3 (`/openapi/v1.json`), Scalar (`/scalar`), enum-ы строками PascalCase, camelCase JSON |
| Тесты | xUnit 2.9 (`Microsoft.NET.Test.Sdk` 18), WebApplicationFactory + реальный PostgreSQL; Vitest/Jest |

**Ограничения стека:** SQLite запрещён на любом уровне (пакеты, конфигурация, тесты — проверяется
`ArchitectureTests`). Клиенты не подключаются к БД напрямую. Стек нельзя менять без согласования.

---

## 2. Архитектурные ограничения и принципы

1. **Backend — единственный источник истины.** Права, статусы, цены, очереди, расчётные поля
   проверяются/вычисляются только на сервере. Данным клиента не доверяем.
2. **Слои:** `Domain` (сущности/enums/правила, без зависимостей) → `Application` (CQRS-команды,
   запросы, DTO, валидаторы, абстракции) → `Infrastructure` (EF Core/PostgreSQL, JWT, Quartz, внешние
   сервисы) → `Api` (только композиция: endpoints, middleware, DI, конфигурация).
3. **CQRS:** каждая мутация — `ICommand`/`ICommand<TResult>`, чтение — `IQuery<TResult>`; handlers
   реализуют `ICommandHandler<>`/`IQueryHandler<>` и регистрируются автоматически. «Сервисы»,
   смешивающие чтение и запись, запрещены; общие хелперы — статические классы внутри фичи.
4. **Модульная регистрация:** каждый модуль реализует `IDependencyModule`; endpoint-класс —
   `IEndpointGroup`; всё сканируется автоматически. `Program.cs` содержит только middleware-конвейер.
5. **Политики авторизации:** `RequireUser`, `RequireModerator`, `RequireAdministrator`.
   Entitlements проверяются в handler'ах через `IEntitlementService`, а не в UI.
6. **HTTPS-only**, HSTS, CORS только для разрешённых https-origin.
7. Клиенты получают типы из OpenAPI; вручную дублировать C#-контракты запрещено (допустимы
   клиентские view-модели).
8. **Локализация:** все пользовательские строки — только в словарях i18n (ru/ky/en); сервер
   локализует уведомления и ошибки.
9. **Время:** хранение UTC (`DateTimeOffset`/`timestamptz`), IANA `TimeZoneId` отдельно,
   DST-safe конвертации. **Деньги:** `decimal(12,2)` + `Currency` ISO 4217.
10. **Секреты** — только через переменные окружения/secret manager; в репозитории их нет.
11. **Идемпотентность** — уникальными индексами и проверками статусов; операции с участием,
    платежами и генерацией шаблонов транзакционны и устойчивы к гонкам.
12. **Наблюдаемость:** структурированные логи Serilog с `TraceId`, без секретов/PII; health checks.

---

## 3. Состав репозитория (фактическая структура)

```
GroupGame.sln
Directory.Build.props / Directory.Packages.props / global.json
src/GroupGame.Domain/            сущности, enum-ы, доменные правила
src/GroupGame.Application/       абстракции, CQRS (Cqrs/), фичи (Features/*), DTO, валидаторы
src/GroupGame.Infrastructure/    EF Core (Persistence/), миграции, JWT, пароли, Quartz, push, хранилище
src/GroupGame.Api/               Program.cs, Endpoints/, Infrastructure/, Seed/, appsettings*.json
apps/admin-web/                  SPA: /admin/** (админка), /play/** (кабинет игрока)
apps/mobile/                     Expo/React Native: экраны, компоненты, API-слой, i18n, assets
tests/GroupGame.UnitTests/       379 unit-тестов
tests/GroupGame.IntegrationTests/237 интеграционных тестов (реальная PostgreSQL)
docs/                            API.md, ARCHITECTURE.md, DATABASE.md, ER_DIAGRAM.md,
                                 BUSINESS_RULES.md, TESTING.md, openapi.json, adr/
Docs_source/                     исходные ТЗ (v3 — архив, v4 — актуальное)
scripts/                         build.ps1, test.ps1, run-api.ps1, certs.ps1, db.ps1,
                                 export-openapi.ps1, build-apk.ps1, verify-*.mjs, _env.ps1
```

---

## 4. Роли и модель доступа

- Системные роли: `User`, `Moderator`, `Administrator`.
- Роли в игре: организатор (владелец игры) и участник; один пользователь может быть организатором
  одной игры и участником другой.
- Публичный (авторизованный) пользователь: просмотр каталога, запись/отмена, профиль, подписка.
- Создание/организация игр и личных залов — только при entitlement `CREATE_GAME` (Premium).
- Модерация (жалобы, блокировки, отмена игр, просмотр подписок) — `Moderator` и `Administrator`.
- Администрирование платформы (роли, тарифы, справочники, настройки, ручное управление
  подписками, подтверждение/отклонение оплаты) — только `Administrator`.
- Проверка прав — только на сервере; скрытие элемента в UI защитой не считается.

---

## 5. Режимы запуска и окружения

Три режима, переключаемые `ASPNETCORE_ENVIRONMENT` (скрипт `scripts/run-api.ps1 -Mode`):

| Режим | База данных | Симулятор оплаты | Демо-данные | Миграции |
|---|---|---|---|---|
| **Development** | `GroupeGameBaseTest` | ✅ `Simulated` | ✅ создаются | авто при старте |
| **Test** | `GroupeGameBaseTest` | ✅ `Simulated` | ✅ создаются | авто при старте |
| **Production** | **`GroupeGameBase`** | **внешний реальный** (симулятор запрещён; пока провайдер не выбран — `Disabled`, ручная активация) | ❌ нет | только вручную (`-Migrate` / `dotnet ef database update`) |

Обязательные правила:

1. **Production использует только `GroupeGameBase`**; Development/Test — только
   `GroupeGameBaseTest`. Отдельная `GroupeGame_test` предназначена только интеграционным тестам.
2. **Production рассчитан на внешний реальный платёжный сервис.** Симулятор оплаты в Production
   **запрещён** (`Payments:Provider=Simulated` → API не стартует, fail fast). Конкретный провайдер
   пока не выбран, поэтому в Production временно стоит `Payments:Provider=Disabled`: checkout
   возвращает `503 PAYMENT_UNAVAILABLE`, а подписку активирует администратор вручную. Когда провайдер
   выбран — реализация `IPaymentGateway` + `Payments:Provider=<провайдер>` (ADR-0004); это временное
   состояние, а не политика «оплата в Production отключена».
3. В Production сидируются только справочники (роли, права, тарифы) и администратор из
   `Seed__AdminEmail`/`Seed__AdminPassword`; демо-пользователи и игры не создаются.
4. Прод-секреты (`ConnectionStrings__Default`, `Jwt__SigningKey`, `Seed__*`) — только из окружения;
   в `appsettings.Production.json` секретов нет. Для локальной проверки `run-api.ps1 -Mode Production`
   использует fallback на локальные креды и печатает предупреждение.
5. Запуск: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode <Mode>`
   (скрипт сам создаёт нужную БД, печатает режим/базу/состояние оплаты, поддерживает `-Port`,
   `-NoBuild`, `-Migrate`). Профили IDE: `GroupGame.Api (Development|Test|Production)`.

---

## 6. Регистрация, вход, сессии и профиль

**Функции:** регистрация email+пароль; вход; refresh-ротация; выход из текущей сессии; выход со всех
устройств; просмотр/отзыв активных сессий; восстановление пароля (токен на email); удаление аккаунта
(анонимизация с сохранением обязательных записей). Телефон/OTP — расширение.

**Режим и демо-доступы.** Страница входа запрашивает анонимный `GET /api/system/info`:
`{environment, demoAccessEnabled, demoAccounts}`. Блок «Демо-доступы» показывается только если API
разрешил демо (`Development`/`Test`); в **Production** `demoAccessEnabled=false`, список пуст и блок
скрыт, а демо-логины/пароли не попадают в production JS-бандл (mock-API подгружается лениво).

**Профиль:** Id (UUID), имя, фамилия, фото, email, телефон (опц.), город, дата регистрации,
статус аккаунта, предпочитаемый язык, виды спорта + уровень по каждому виду.

**Статусы аккаунта:** `Active`, `Suspended`, `Blocked`, `Deleted`. Вход и запись в игры — только
`Active`.

**Безопасность:** PBKDF2-хеширование паролей; Access Token ≤ 15 мин; Refresh Token ≤ 30 дней,
хранится **только хешем**, при обновлении ротируется и старый отзывается; отзыв сессий при
подозрительной активности; пароли/токены не логируются и не возвращаются в списках.

---

## 7. Виды спорта, уровни, города и площадки

- `Sport`, `SportLevel` (уровни привязаны к спорту, например волейбол: Beginner/Intermediate/Advanced),
  `UserSport`, `City`, `Venue`.
- Справочники управляются через админ-панель/API без изменения кода игры.
- **Площадка:** название, адрес, город, координаты (опц.), описание, контакты, статус, владелец
  (личный зал организатора).
- **Личные залы:** видны только владельцу и администраторам; создание требует `CREATE_GAME`;
  недоступны в чужих играх.
- **Бронирование:** сервер запрещает две игры в пересекающиеся интервалы на одной площадке —
  `409 VENUE_TIME_CONFLICT`; касание границами допустимо.
- **Карта:** тайлы OSM проксируются backend (`/api/map/tiles/{z}/{x}/{y}`) с кэшем; адрес→координаты —
  через backend `/api/map/geocode` (Nominatim, кэш, таймаут); клиенты не ходят в OSM/Nominatim
  напрямую. Координаты — только для отображения, бронирование остаётся по интервалам.
- Каталог по умолчанию фильтруется по городу пользователя (`User.CityId`); выбор города доступен
  в фильтрах и настройках.
- Каталог имеет две вкладки: **«Список»** (по умолчанию, текущий вид) и **«На карте»** — игры из
  результата поиска отображаются на карте площадок по координатам; клик по маркеру открывает
  карточку игры; игры без координат на карту не выводятся (показывается пояснение).

---

## 8. Игры: создание и жизненный цикл

**Создание:** спорт, название, уровень (опц.), дата/время, продолжительность, часовой пояс,
место/адрес, максимум игроков, цена (включая бесплатную), описание, правила, срок отмены, видимость.

**Поля Game:** Id UUID, OrganizerId (только из JWT), SportId, VenueId (опц.), LevelId (опц.), Name,
StartDateTimeUtc, EndDateTimeUtc, TimeZoneId, MaxPlayers, PriceAmount, Currency, Description, Rules,
Visibility, CancellationDeadlineHours, Status, CreatedAt, UpdatedAt.

**Статусы:** `Draft`, `Open`, `Full`, `InProgress`, `Completed`, `Cancelled`.
Сервер рассчитывает свободные места и `Open/Full`; клиент эти значения не задаёт.

**Жизненный цикл:** фоновая задача переводит `Open/Full → InProgress → Completed` по времени;
история изменений — `GameHistory`. Редактирование игры — организатором; существенные изменения
(время/место/цена) пишут историю и уведомляют участников (`GameChanged`). Отмена —
`GameCancelled`, набор закрывается, уведомляются main + waitlist.

**Права:** создание игры требует `CREATE_GAME` (прямой API-вызов без права → 403
`ENTITLEMENT_REQUIRED`); `OrganizerId` из тела запроса игнорируется.

---

## 9. Повторяющиеся игры и шаблоны

- `GameTemplate`: периодичность (ежедневно/еженедельно/выбранные дни), дата начала, окончание или
  количество повторов, время, длительность, параметры игры.
- Фоновая задача генерирует отдельные `Game` на конкретные даты идемпотентно (уникальность
  `(TemplateId, StartDateTimeUtc)`), без дублей.
- Пользователь записывается на конкретную игру, а не на шаблон; каждая игра редактируется/отменяется
  независимо.
- Изменение/пауза шаблона влияет только на будущие не начавшиеся экземпляры.

---

## 10. Каталог, поиск и фильтры

- Список игр с пагинацией: город/район, дата/диапазон, время, спорт, уровень, расстояние (при
  наличии координат), свободные места, цена/бесплатно, площадка, статус набора.
- Сортировка: время начала, расстояние, дата создания/популярность; фильтрация и сортировка — на
  сервере.
- Карточка игры: спорт, название, дата/время в часовом поясе пользователя, место, уровень,
  организатор и его рейтинг, занято/максимум, цена, статус, доступность записи/резерва.
- Premium-возможность `ADVANCED_SEARCH` — расширенные фильтры; `ADVANCED_STATISTICS` — статистика.
- Web и mobile: skeleton / empty / error + retry / success; debounce поиска; пагинация.

---

## 11. Участие, основной список и резервная очередь

- `GameParticipant`: статусы `Main`, `Waitlist`, `Cancelled`, `Removed`; история —
  `GameParticipantHistory`.
- Первые `MaxPlayers` получают `Main`; следующие — `Waitlist` с FIFO `QueuePosition`.
- При отмене участника `Main` в допустимый срок первый подходящий из `Waitlist` автоматически
  переводится в `Main`, очередь пересчитывается, уведомление `PromotedFromWaitlist`.
- Запрещено: повторная запись на игру, одновременное `Main`+`Waitlist`, запись в отменённую/завершённую
  игру, запись в игру организатора, добавившего пользователя в blacklist.
- **Гонки:** join/leave/promotion выполняются в транзакции с PostgreSQL advisory lock
  (`AcquireGameLockAsync`) и уникальным индексом `(GameId, UserId)`; сценарий «два пользователя на
  последнее место» покрыт интеграционным тестом (ровно один `Main`).
- Организатор получает уведомления `ParticipantJoined`/`ParticipantLeft`.

---

## 12. Отмена участия и игры

- Стандартный срок самостоятельной отмены — не позднее чем за 3 часа до начала; настраивается
  (игра/система, `notifications`/`games` settings).
- После дедлайна обычная отмена блокируется (`CANCELLATION_DEADLINE_PASSED`); исключение —
  организатор/администратор с причиной.
- Отмена игры: статус `Cancelled`, набор закрыт, история сохранена, уведомлены все участники
  main + waitlist.
- Продвижение из резерва после поздней отмены параметризуемо; по умолчанию место передаётся первому
  из резерва до начала игры.

---

## 13. Посещаемость и неявки

- После завершения игры организатор отмечает участников: `Attended`, `NoShow`, `Excused`
  (`GameAttendance`: GameId, UserId, MarkedByUserId, Status, MarkedAt).
- Показатели посещаемости/неявок — в профиле; уведомление `AttendanceMarked`.
- Ограничения записи при систематических NoShow — через настройки (`NoShowLimitPerMonth` и т.п.),
  не жёстко в коде.

---

## 14. Рейтинги и отзывы

- После завершения игры подтверждённые участники оценивают организатора; организатор — участников.
  Оценка 1–5, текстовый отзыв опционален (`Ratings`, `Reviews`).
- Оценивать может только реально участвовавший (по посещаемости); нельзя себя, нельзя повторно
  пару в рамках одной игры.
- Скрытие оценок до взаимного голосования/окончания периода (по умолчанию 48 ч, настраивается,
  `RatingWindowHours`); жалобы рейтинг не заменяют.
- Рейтинг организатора отображается в карточке игры и профиле.

---

## 15. Чёрный список, жалобы и модерация

- Личный blacklist организатора: заблокированный пользователь не может записаться/попасть в резерв
  его игр; можно снять; хранится дата и причина.
- Глобальная блокировка — Moderator/Administrator (`ModerationActions`: Warning/Restriction/
  TemporaryBlock/PermanentBlock/GameCancelled/None).
- Жалобы (`Complaint`): категории `NoShow|Insult|AggressiveBehavior|Fraud|InappropriateContent|Other`;
  статусы `New|InReview|Resolved|Rejected`; решения с примечанием.
- Все административные/модераторские действия пишутся в `AuditLog` (актор, роль, действие,
  сущность, детали JSON, время) и доступны в админ-разделе AuditLog.

---

## 16. Подписки и entitlements

- Модель: `SubscriptionPlan`, `Subscription`, `Entitlement`, `PlanEntitlement`, `SubscriptionUsage`.
  `Users.IsPremium` как единственный источник прав запрещён.
- Права: `CREATE_GAME`, `CREATE_RECURRING_GAME`, `ADVANCED_SEARCH`, `ADVANCED_STATISTICS`
  (лимиты/периоды — в `PlanEntitlement`, использование — в `SubscriptionUsage`).
- Free: просмотр/поиск/запись/отмена в рамках правил. Premium: создание игр/шаблонов, личные залы,
  расширенный поиск/статистика.
- Проверка прав — на сервере при каждом защищённом действии (`IEntitlementService`).
- **Статусы подписки:** `Pending` (ожидает оплаты), `PendingApproval` (оплачена, ждёт подтверждения
  администратора), `Active`, `Suspended` (приостановлена администратором), `Cancelled`, `Expired`.
  Права действуют только у `Active`.
- **Администратор вручную управляет подпиской** (только Administrator): активация без оплаты
  (`provider=Manual`, срок в месяцах), приостановка (`Suspended`, права не действуют), возобновление
  (просроченный период начинается заново), удаление подписки и её счётчиков. Каждое действие —
  `AuditLog`; API `/api/admin/subscriptions/*`; UI — раздел «Подписки» и карточка пользователя.

---

## 17. Платежи и оплата подписки

**Архитектура.** Оплата вынесена за заменяемый интерфейс `IPaymentGateway` (Application):

- `SimulatedPaymentGateway` (`Payments:Provider=Simulated`) — демо-провайдер для Development/Test:
  создаёт платёж `Pending`, страницу-симулятор; реальные деньги не списываются.
- `DisabledPaymentGateway` (`Payments:Provider=Disabled`) — **временная заглушка Production** на
  период, пока внешний реальный провайдер не выбран: checkout возвращает понятную ошибку,
  активация подписки — администратором.
- `PaymentGatewayResolver` выбирает реализацию по конфигурации и режиму; неизвестный провайдер —
  ошибка старта. Реальный провайдер (ЮKassa/Stripe/Google Play/Apple IAP) подключается новой
  реализацией интерфейса + регистрацией в `PaymentsModule`, без изменения обработчиков.

**Демо-флоу Premium:**

1. `POST /api/subscriptions/checkout {planCode}` → подписка `Pending`, создан платёж
   (`provider=Simulated`, `externalId=sim_*`); права не выдаются.
2. Клиент открывает **страницу-симулятор внешнего платёжного сервиса** (GroupPay: сумма, демо-карта,
   «Оплатить», подпись о симуляции) и вызывает
   `POST /api/subscriptions/{id}/simulate-payment` → `PendingApproval` (деньги не списываются).
3. Администратор в админке подтверждает оплату
   `POST /api/admin/subscriptions/{id}/confirm-payment` → `Active`, период с момента подтверждения,
   права выдаются, уведомление игроку, `AuditLog`; либо отклоняет
   `POST /api/admin/subscriptions/{id}/reject-payment {reason?}` → `Cancelled` + уведомление.
4. До подтверждения администратором права **не действуют**. Повторный checkout того же тарифа
   возвращает существующую `Pending`/`PendingApproval` подписку (симулятор можно открыть снова).

**Production:** оплата — через **внешний реальный провайдер** (web-сервис и/или Google Play
Billing / Apple IAP; конкретный сервис пока не выбран). Симулятор запрещён, `Simulated` в Production —
fail fast на старте. Пока провайдер не выбран/не подключён, временно `Payments:Provider=Disabled`:
ошибка оплаты `503 PAYMENT_UNAVAILABLE` (локализована), подписку активирует администратор вручную/
подтверждением (ADR-0004). После подключения провайдера оплата проходит через него; администраторское
подтверждение остаётся для ручных/офлайн-оплат и спорных платежей.

**Сущность:** `Subscription` дополнена `PaidAt`, `ConfirmedAt`, `ConfirmedByUserId` (FK на Users);
используется `ExternalId` провайдера. Миграции EF Core в репозитории.

**Вебхук:** `POST /api/billing/webhook` — HMAC-SHA256 подпись, идемпотентность по `eventId`,
события `subscription.activated`/`subscription.cancelled`; заготовка для реальных провайдеров.

---

## 18. Уведомления

- In-app уведомления обязательны; push — для ключевых событий; email — канал-заглушка (реальный
  провайдер — следующий этап).
- `Notification`: Id, UserId, Type, Title, Message, IsRead, CreatedAt, DataJson, push-поля
  (`PushAttempts`, `PushNextAttemptAt`, `PushSentAt`, `PushError`).
- **Типы:** `JoinConfirmed`, `WaitlistJoined`, `PromotedFromWaitlist`, `GameCancelled`, `GameChanged`,
  `Reminder24h`, `Reminder12h`, `Reminder3h`, `RatingsOpen`, `NewRating`, `SubscriptionChanged`,
  `ModerationAction`, `ComplaintResolved`, `GameFull`, `RemovedFromGame`, `AttendanceMarked`,
  `ParticipantJoined`, `ParticipantLeft`.
- **Напоминания:** `GameReminderJob` каждые 10 минут, участникам основного состава; окна
  задаются `notifications.reminder_hours` (по умолчанию `24,12,3`); за 12 часов до игры —
  отдельный тип `Reminder12h`; без дублей, для отменённых/начавшихся игр не отправляется.
- Настройки: `GET/PUT /api/notification-preferences` — master push/email + матрица тип×канал;
  отсутствующие строки = включено. Push-доставка асинхронная: Quartz-диспетчер (интервал
  `Notifications:DispatchIntervalSeconds`, по умолчанию 30 с) с ретраями и учётом предпочтений.
- Уведомление содержит `data.gameId` (или `subscriptionId`/`complaintId`/`participantUserId`) —
  клиенты по нажатию открывают связанную сущность.
- Локализация: сервер по `User.PreferredLanguage` (ru по умолчанию, ky/en — шаблоны).

---

## 19. Фоновые задачи (Quartz.NET)

| Задача | Расписание | Идемпотентность |
|---|---|---|
| Генерация экземпляров шаблонов | каждый час | unique `(TemplateId, StartDateTimeUtc)` |
| Переходы статусов игр (`Open/Full→InProgress→Completed`) | каждые 5 минут | условие по текущему статусу |
| Открытие окна рейтингов | каждые 10 минут | `RatingsOpenAt IS NULL` / уведомление один раз |
| Напоминания 24/12/3 ч | каждые 10 минут | тип+`gameId`, не более одного на игру |
| Push-диспетчер с ретраями | каждые 30 секунд (настраивается) | `PushAttempts`/`PushNextAttemptAt` |

Обоснование Quartz — ADR-0001. Все задачи идемпотентны: пропущенный запуск не создаёт дублей.
`BackgroundJobs:Enabled=false` отключает планировщик (интеграционные тесты вызывают процессоры
напрямую).

---

## 20. Мобильное приложение (Expo / React Native)

**Экраны:** Splash/Onboarding; вход/регистрация/восстановление/сброс пароля; лента игр (спорт-чипы,
быстрые фильтры, пагинация, pull-to-refresh); поиск и фильтры; детали игры (запись/резерв/отмена,
состав, правила, жалоба, share, карта через `Linking`); мои игры (предстоящие/прошедшие ×
организатор/игрок); создание игры; создание/управление шаблоном; управление игрой (редактирование,
отмена, история); участники и резерв; посещаемость; профиль (+виды спорта/уровни, рейтинг,
посещаемость); отзывы/оценки; отзыв; тарифы/подписка с **симулятором оплаты и статусами
Pending/PendingApproval**; уведомления со счётчиком; настройки уведомлений; настройки; помощь/
правила; жалоба.

**UI/UX:** mobile-first, сине-белая система, тапы ≥ 44 px, safe-area, темы light/dark/system,
skeleton/empty/error+retry, локализация ru/ky/en.

**Технические требования:**
- Навигация — Expo Router (file-based), кастомная нижняя таб-панель.
- API — единый слой `src/api` (fetch + Bearer + авто-refresh, ProblemDetails).
- Данные — TanStack Query; секреты/токены — **только `expo-secure-store`**; настройки — AsyncStorage.
- Брендинг: логотип Group Games — `assets/icon.png` (1024), `adaptive-icon.png`, `splash-icon.png`,
  `logo.png`, `favicon.png`; используется как иконка приложения, splash, в auth/onboarding.
- Web-сборка для отладки: `npx expo start --web --port 8081` + `node scripts/https-proxy.mjs`
  → `https://localhost:8082`; для dev-серверов `node_modules` должен быть обычным каталогом.
- **APK — только вручную:** `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-apk.ps1`
  (`-ApiUrl`, `-Arch=arm64-v8a`, `-Clean`, `-NoPrebuild`). Скрипт доставляет JDK 17, настраивает
  Android SDK/NDK/CMake, ninja ≥ 1.12, обходит Windows MAX_PATH, патчит prebuild, доверяет
  dev-сертификату и кладёт APK в `apps/mobile/dist/`. Release с встроенным JS-бандлом и
  debug-подписью — для ручной установки, не для Google Play. Установка: `adb install -r` +
  `adb reverse tcp:5443 tcp:5443`. После сборки скрипт возвращает `node_modules` на место.

---

## 21. Веб-приложение (панель администратора + кабинет игрока)

Одна SPA React + TypeScript (Vite), две зоны:

### `/admin/**` — только Moderator/Administrator

Dashboard (KPI, графики), пользователи (роли, статусы, сессии, карточка пользователя), игры
(фильтры, детали, отмена), шаблоны, жалобы, блокировки, **подписки и тарифы** (план/подписки/entitlements,
ручная активация, pause/resume/delete, подтверждение/отклонение оплаты, `paidAt`/`confirmedAt`),
виды спорта и уровни, города/площадки (география), уведомления и рассылка, системные настройки,
статистика, AuditLog. Доступ по ролям; backend проверяет права независимо.

### `/play/**` — кабинет игрока (любая авторизованная роль)

Каталог, детали игры, запись/отмена, мои игры, создание игры, личные залы, уведомления, профиль,
настройки, подписка (тарифы, симулятор оплаты, статусы, отмена автопродления).

**Требования:** дизайн-система (primary `#2563EB`, ink `#0F172A`, success/warning/danger, радиусы
12/16 px, тени, Inter/system), темы light/dark/system через CSS-переменные, i18n ru/ky/en, состояния
skeleton/empty/error+retry, доступность (контраст ≥ 4.5:1, focus-visible, aria-label, тап ≥ 44 px),
адаптивность desktop/tablet. В dev Vite проксирует `/api` на HTTPS-API; production —
`VITE_API_BASE_URL` (абсолютный https).

---

## 22. Модель данных PostgreSQL

Таблицы (EF Core, миграции в репозитории, PG-специфика: `uuid`, `timestamptz`, `jsonb`, `numeric`):

`Users`, `Roles`, `UserRoles`, `UserSessions`, `UserTokens`;
`Cities`, `Sports`, `SportLevels`, `UserSports`, `Venues`;
`GameTemplates`, `Games`, `GameParticipants`, `GameParticipantHistory`, `GameAttendance`, `GameHistory`;
`Ratings`, `Reviews`, `BlacklistEntries`, `Complaints`, `ModerationActions`, `AuditLogs`;
`SubscriptionPlans`, `Subscriptions`, `Entitlements`, `PlanEntitlements`, `SubscriptionUsage`;
`Notifications`, `NotificationPreferences`, `PushDevices`, `SystemSettings`.

Ключевые ограничения/индексы:
- PK — UUID; FK и индексы обязательны; `NormalizedEmail` уникален.
- Участие: unique `(GameId, UserId)`; индекс очереди `(GameId, Status, QueuePosition)`.
- Игры: индексы по времени/статусу/спорту/городу/организатору; площадка — по владельцу/городу.
- Подписки: индексы `(UserId, Status)`, `(Status, CurrentPeriodEnd)`, `ExternalId`,
  `(Status, PaidAt)` для очереди подтверждения; `ConfirmedByUserId` FK на `Users`.
- Настройки: `SystemSettings` ключ-значение; `NotificationPreferences` unique `(UserId, Type, Channel)`.
- Деньги — `decimal(12,2)` + `Currency`; время — UTC + `TimeZoneId`; JSON — `jsonb`.
- Миграции — в репозитории, обязательны для каждого изменения схемы (в т.ч. `SubscriptionPaymentApproval`).

---

## 23. REST API

**Общие форматы:** JSON camelCase; enum-ы PascalCase-строками; ошибки — RFC 7807 ProblemDetails
(`title` = стабильный код, `detail` локализован); пагинация `{items,page,pageSize,totalCount,totalPages}`;
авторизация `Authorization: Bearer <access>`; OpenAPI `/openapi/v1.json`, Scalar `/scalar`.

**Группы эндпоинтов:** Auth (`/api/auth/*`: register, login, refresh, logout, logout-all,
forgot-password, reset-password, sessions); Users/Profile (`/api/users/*`); Reference (`/api/sports`,
levels, cities, venues); Map (tiles, geocode); Games (`/api/games/*`, join/leave, participants,
cancel, history, manage); Templates (`/api/game-templates/*`, pause, generate, games); Attendance/
Ratings/Blacklist/Complaints; Subscriptions (`plans`, `me`, `checkout`, `{id}/simulate-payment`,
`cancel`); Billing webhook; Notifications (+preferences, push devices); Admin (`/api/admin/*`:
dashboard, users, games, templates, complaints, blacklist, subscriptions/plans/entitlements, sports,
cities, venues, notifications/broadcast, settings, stats, audit, plans); Technical (`/health`,
`/health/ready`, `/openapi/v1.json`, `/scalar`).

Полный каталог — `docs/API.md`; машинный контракт — `docs/openapi.json`.

**Требования:** DTO + FluentValidation; единый обработчик исключений; пагинация и фильтрация на
сервере; идемпотентность критичных POST; версионирование контракта через OpenAPI; file upload
(аватары) с ограничением размера/типа и безопасной проверкой.

---

## 24. Ключевые серверные сценарии (обязательные)

1. **Join Game:** пользователь из JWT; проверки статуса аккаунта/игры/времени/blacklist/дубля/
   доступности; транзакция + advisory lock; назначение `Main` или `Waitlist` (FIFO); история;
   уведомления; устойчивость к гонке за последнее место.
2. **Leave Game:** проверка права и дедлайна; транзакция; `Cancelled`; продвижение первого
   подходящего из `Waitlist` ровно один раз; пересчёт позиций; история и уведомления
   (`ParticipantLeft` организатору, `PromotedFromWaitlist` участнику).
3. **Create/Update/Cancel Game:** entitlement; `OrganizerId` из JWT; валидация; конфликт площадки
   `VENUE_TIME_CONFLICT`; история и уведомления (`GameChanged`/`GameCancelled`).
4. **Template Generation:** валидация правила повторения; идемпотентная генерация; без дублей.
5. **Premium Checkout (демо, Development/Test):** checkout → `Pending`; simulate → `PendingApproval`;
   admin confirm → `Active` + права; admin reject → `Cancelled`; права только после подтверждения.
   **Production:** оплата через внешний реальный провайдер (TBD); пока он не подключён — временный
   `Disabled` → checkout `503` и ручная активация администратором (ADR-0004).
6. **Admin manual subscription management:** activate (`Manual`, срок) / pause (`Suspended`) /
   resume / delete; только Administrator; аудит; права меняются сразу.
7. **Reminder 12h:** каждый запуск `GameReminderJob` выбирает игры в окне до 12 ч, отправляет
   участникам `Reminder12h` один раз; не отправляет для отменённых/начавшихся игр.
8. **Registration/Login/Refresh/Logout-all:** безопасные токены, ротация refresh, отзыв сессий.
9. **Delete account:** анонимизация с сохранением обязательных записей (игры/рейтинги/аудит).

Все сценарии покрываются unit- и integration-тестами на реальной PostgreSQL.

---

## 25. Безопасность и приватность

- HTTPS-only; HSTS; CORS по списку доменов; rate limiting (auth и API); защита от brute force.
- JWT: короткий access (≤15 мин), refresh ≤30 дней, хеширование refresh в БД, ротация/отзыв,
  отзыв при выходе со всех устройств; ключ подписи ≥32 символов (в Production — из окружения).
- Пароли — PBKDF2; пароли/токены не логируются; refresh-токены только хешем.
- Валидация всех входных данных (FluentValidation), ограничение размера/типа файлов; клиент не может
  прислать `Role`, `OrganizerId`, `Price`, `Status`, `SubscriptionStatus`, entitlements и расчётные
  поля как истину.
- Идемпотентность платёжных callback (HMAC-подпись + `eventId`), уникальные индексы, транзакции.
- Секреты только из окружения; dev-сертификаты не коммитятся; `.local/` в `.gitignore`.
- Аудит: каждое административное/модераторское действие — `AuditLog` (кто/что/когда/детали).
- Логи — Serilog, структурированные, с `TraceId`, без секретов/PII.
- Минимизация персональных данных, экспорт/удаление аккаунта по запросу, юридические требования.

---

## 26. Нефункциональные требования

- **Платформы:** Android и iOS (мобильный клиент), современные браузеры (веб).
- **Локализация:** ru/ky/en (веб и mobile), серверные уведомления/ошибки по языку пользователя.
- **Время:** UTC в БД, IANA `TimeZoneId`, DST-safe; отображение в часовом поясе пользователя.
- **Производительность:** пагинация всех списков (pageSize ≤ 100), индексы под фильтры/сортировки;
  быстрые каталог/детали/уведомления (ориентир p95 < 300 мс для чтения на dev-данных).
- **Надёжность:** идемпотентность фоновых задач/платежей/записи; транзакции и advisory locks.
- **Наблюдаемость:** `/health` (liveness), `/health/ready` (PostgreSQL), Serilog, `TraceId`.
- **Инфраструктура (старт):** Ubuntu 24.04 LTS x86_64, **2 vCPU / 4 ГБ RAM / 80 ГБ NVMe**
  (+ swap 2 ГБ), nginx TLS + Kestrel + PostgreSQL на одном VPS; рост — 4 vCPU/8 ГБ/160 ГБ
  или вынос БД на отдельный сервер (см. `docs/DEPLOYMENT.md` §1.1).
- **Производительность/публикация:** backend публикуется self-contained `linux-x64` + ReadyToRun
  (+ Server GC, без trimming); **Native AOT не используется** (ADR-0003: EF Core 10 AOT
  экспериментальный, архитектура с рефлексией/сканированием модулей, кросс-компиляция AOT
  Linux с Windows не поддерживается).
- **Эксплуатация:** ежедневный бэкап PostgreSQL (`scripts/db-backup.sh`, systemd-таймер/cron,
  ротация, копия вне сервера) и проверка восстановления; копия Production-БД в тестовую
  `GroupeGameBase` → `GroupeGameBaseTest` (`scripts/db-sync.sh`) — при необходимости или по расписанию
  (destructive: цель пересоздаётся, только БД с «Test»); конфигурация
  Development/Test/Production (раздел 5); секреты через env/secret manager.
- **CI:** restore → build → unit → PostgreSQL → integration → сборка веб → проверка миграций
  (`dotnet ef migrations has-pending-model-changes`).
- **Доступность:** понятные пустые/ошибочные состояния, retry в UI, доступность (a11y) в веб/mobile.

---

## 27. Тестирование и критерии приёмки

**Пирамида:**
- Unit (xUnit): доменные правила (статус набора, FIFO, дедлайны, рейтинг, entitlements),
  валидаторы, мапперы, выбор платёжного провайдера по режиму.
- Integration (xUnit + WebApplicationFactory + реальная PostgreSQL): auth-флоу, игры, join/leave/
  конкурентность, шаблоны, уведомления, подписки/платежи, admin-подписки, jobs.
- Frontend: Vitest (admin-web) — API-слой, мапперы, guards, i18n-паритет; Jest (mobile) — статусы,
  фильтры, datetime, уведомления, подписка.
- E2E/смоук: `scripts/verify-*.mjs` (admin UI, player UI, mobile web, HTTPS, темы, карта, i18n,
  deeplink уведомлений) + Playwright-проверки критичных flow.

**Актуальный результат:** backend **379 unit + 237 integration**; admin-web **110 Vitest**;
mobile **73 Jest**; E2E-сценарии оплаты Premium и мобильного веба пройдены.

**Критерии приёмки:**

| # | Сценарий |
|---|---|
| A1 | Регистрация → вход → refresh (ротация) → выход; отзыв сессий |
| A2 | Создание игры без entitlement → 403; с Premium → 201 |
| A3 | Заполнение Main → следующий участник в Waitlist с корректной позицией |
| A4 | 10 параллельных join за последнее место → ровно один Main |
| A5 | Отмена Main → ровно одно продвижение из Waitlist |
| A6 | Конкурентные отмены не создают дублей |
| A7 | Запись в отменённую/завершённую игру, дубль, blacklist → запрещены |
| A8 | Изменения игры/продвижение очереди → история и уведомления |
| A9 | Шаблон: повторная генерация без дублей |
| A10 | Миграции разворачивают схему с нуля; SQLite отсутствует |
| A11 | Роли админки: модератор не может менять роли, администратор может |
| A12 | Посещаемость/рейтинги: только организатор после завершения, только участники |
| A13 | Админ вручную активирует/приостанавливает/возобновляет/удаляет подписку; модератор — 403; аудит |
| A14 | Checkout → `Pending` + платёж; simulate → `PendingApproval`; admin confirm → `Active` + права; reject → `Cancelled` |
| A15 | Напоминание `Reminder12h` за 12 часов, без повторов |
| A16 | Режимы: Development/Test — `GroupeGameBaseTest` + демо-оплата; Production — `GroupeGameBase`, оплата через внешний реальный провайдер (TBD; пока `Disabled` → checkout `503`, ручная активация), симулятор запрещён (fail-fast) |
| A17 | APK собирается вручную скриптом, устанавливается на телефон, работает против API (adb reverse) |
| A18 | Мобильный веб открывается по `https://localhost:8082`, вход и лента работают |

---

## 28. Документация и команды запуска

**Адреса (Dev):** API `https://127.0.0.1:5443`, админка/кабинет `https://127.0.0.1:5173`,
мобильный веб `https://localhost:8082` (Metro `http://127.0.0.1:8081`), health `/health/ready`,
Scalar `/scalar`, OpenAPI `/openapi/v1.json`.

```powershell
# БД (локальная служба PostgreSQL 14 или scripts\db.ps1)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db.ps1

# сборка / тесты
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1            # unit + integration
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1 -Unit

# бэкап и синхронизация БД
sudo -u groupgame /opt/groupgame/scripts/db-backup.sh          # backup (systemd timer)
sudo -u groupgame /opt/groupgame/scripts/db-sync.sh            # GroupeGameBase -> GroupeGameBaseTest
# Windows local dev: scripts\db-backup.ps1 / scripts\db-sync.ps1

# API в режиме (создаёт нужную БД, печатает режим/базу/оплату)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Development
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Test
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Production -Migrate

# веб-панель
cd apps\admin-web; npm install; npm run dev      # https://localhost:5173
# мобильный веб
cd apps\mobile; npx expo start --web --port 8081
node scripts\https-proxy.mjs                      # https://localhost:8082

# Production-артефакты: backend linux-x64 self-contained + web (см. docs/DEPLOYMENT.md)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish-production.ps1 -ApiBaseUrl https://api.<домен> -ForceStopApi

# OpenAPI
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\export-openapi.ps1

# APK — только вручную
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-apk.ps1
```

**Документы:** `README.md` (обзор, запуск, режимы, APK), `docs/API.md` (контракт), `docs/ARCHITECTURE.md`
(слои, безопасность, эксплуатация), `docs/DATABASE.md` + `docs/ER_DIAGRAM.md` (схема БД),
`docs/BUSINESS_RULES.md` (правила R1–R62), `docs/TESTING.md` (пирамида и критерии),
`docs/adr/0001-background-jobs-quartz.md`, `docs/adr/0002-cqrs.md`,
`docs/adr/0003-native-aot-not-used.md`, `docs/openapi.json`.

---

## 29. Известные ограничения и следующий этап

**Ограничения (осознанные):**
- Реальный внешний платёжный провайдер ещё не выбран/не подключён. В Development/Test — демо-симулятор
  с подтверждением администратора; в Production — временный `Disabled` (checkout 503, активация
  администратором), хотя целевая схема Production — внешний реальный сервис. Архитектура готова:
  `IPaymentGateway` + `Payments:Provider` (ADR-0004); это временное состояние, а не «оплата отключена».
- Push в локальном окружении — no-op без `Push__ExpoAccessToken`; in-app уведомления полностью
  работают. E-mail — заглушка (`LogEmailSender`).
- APK подписан debug-ключом (ручная установка), не для Google Play/App Store.
- Native AOT для backend не используется (ADR-0003): ограничения EF Core 10 (compiled model,
  предкомпилированные запросы) и рефлексия/DI-сканирование; выбран вариант self-contained
  linux-x64 + ReadyToRun. Триггеры пересмотра — GA-поддержка AOT в EF Core/Npgsql, требования
  к cold start/памяти или Linux-сборка в CI.
- Масштабирование Quartz на несколько инстансов потребует `AdoJobStore` (код задач не меняется).
- Реальный провайдер картографических/гео-сервисов не гарантирует SLA; при недоступности карта/адрес
  деградируют без блокировки записи.

**Следующие этапы (🔜):**
1. Выбор и подключение внешнего реального платёжного провайдера (ЮKassa/Stripe и/или Google Play
   Billing/Apple IAP) через `IPaymentGateway` + подтверждение оплаты/вебхуки; после этого в Production
   `Payments:Provider=<провайдер>`, временный `Disabled` снимается.
2. Реальная отправка e-mail и push (FCM/APNs) с шаблонами и локализацией.
3. Публикация мобильного приложения в сторах: собственный keystore, CI/EAS-подпись, store-иконки.
4. Экспорт данных/юридические требования (GDPR/локальное законодательство), расширенная аналитика.
5. Горизонтальное масштабирование Quartz, кэширование каталога, observability (метрики/трейсинг).

---

## 30. Приложение A. Переменные окружения

| Переменная | Назначение |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | режим: `Development` / `Test` / `Production` |
| `ConnectionStrings__Default` | PostgreSQL; Dev/Test — `GroupeGameBaseTest`, Production — `GroupeGameBase` |
| `GROUPGAME_TEST_CONNECTION` | отдельная БД интеграционных тестов (`GroupeGame_test`) |
| `Jwt__SigningKey` | ключ подписи JWT, ≥32 символов (Production — только env) |
| `Jwt__AccessTokenMinutes`, `Jwt__RefreshTokenDays` | сроки жизни токенов |
| `Payments__Provider` | `Simulated` (только Dev/Test) / `Disabled` (Production, временно пока внешний провайдер не выбран) / `<провайдер>` (Production после подключения) |
| `Database__AutoMigrate` | авто-миграции (Dev/Test — true; Production — только вручную) |
| `Seed__AdminEmail`, `Seed__AdminPassword` | bootstrap администратора в Production |
| `Cors__AllowedOrigins__*` | разрешённые https-origin |
| `Push__ExpoAccessToken`, `Push__ExpoEndpoint` | push через Expo (пусто = no-op) |
| `VITE_API_BASE_URL` | адрес API для production-сборки admin-web (https) |
| `EXPO_PUBLIC_API_URL` | адрес API для мобильного клиента (по умолчанию `https://127.0.0.1:5443`) |

## Приложение B. Глоссарий

- **Main** — основной состав игры; **Waitlist** — резервная очередь (FIFO).
- **Entitlement** — именованное право плана (`CREATE_GAME` и т.д.); проверяется на сервере.
- **Pending / PendingApproval** — подписка ожидает оплаты / подтверждения администратора.
- **Organizer** — владелец игры; **Participant** — участник.
- **AuditLog** — неизменяемый журнал административных/модераторских действий.
- **ADR** — Architecture Decision Record (`docs/adr`).
- **CQRS** — разделение команд (запись) и запросов (чтение), ADR-0002.
- **Tenant-режимы** — Development / Test / Production (раздел 5).

## Приложение C. Указания ИИ-разработчику

1. Не менять стек и ограничения без согласования (SQLite запрещён; клиенты — только через REST API).
2. Работать вертикальными срезами: миграция + handler/endpoint + тесты + клиентский экран.
3. Не пропускать миграции, тесты и обновление документации (`API.md`, `openapi.json`,
   `BUSINESS_RULES.md` при изменении правил).
4. Секреты — только в окружении; не коммитить `.local/`, сертификаты, ключи.
5. Production-изменения (режимы, платёжный провайдер) проверять на реальной БД и с fail-fast защитами.
6. APK собирать **только вручную**; автосборку в CI не добавлять без отдельного согласования.
7. При конфликте требований приоритет: безопасность → раздел 0.3 → остальные разделы v4 → v3.
8. После каждого этапа: изменённые файлы, команды, миграции, тесты, известные ограничения,
   следующий шаг.

## Приложение D. Решения, которые нельзя менять без согласования

1. Backend: ASP.NET Core Web API / C# / .NET 10.
2. БД: только PostgreSQL; SQLite запрещён.
3. Web: React + TypeScript; Mobile: React Native + TypeScript + Expo.
4. Клиенты работают только через REST API; backend — источник истины.
5. HTTPS-only; JWT + refresh-ротация; секреты только из окружения.
6. CQRS-архитектура backend и модульная регистрация сервисов.
7. Режимы Development/Test/Production с базами `GroupeGameBaseTest`/`GroupeGameBase`; симулятор
   оплаты запрещён в Production.
8. Платёжный слой — заменяемый `IPaymentGateway`. Production — внешний реальный провайдер (пока не
   выбран: временный `Disabled` и ручная активация администратором, ADR-0004); симулятор — только
   Development/Test.
9. APK — только ручная сборка; автосборка не добавляется без согласования.
