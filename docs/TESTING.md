# Тестирование Group Game

## Принципы

1. **Реальная PostgreSQL.** Интеграционные тесты работают с настоящим PostgreSQL (`groupgame_test`),
   а не с in-memory провайдером. SQLite запрещён ТЗ и проверяется отдельным тестом.
2. **Изоляция.** Каждый тест получает чистую схему/данные: фабрика применяет миграции и очищает
   таблицы (`TRUNCATE ... RESTART IDENTITY CASCADE`) перед тестом.
3. **Бизнес-правила проверяются через API**, а не через внутренние методы: тест не может «обойти»
   проверку прав, если она реализована на сервере.
4. **Конкурентность — обязательный класс тестов.** Критичные сценарии (последнее место в основном
   списке, одновременные отмены, генерация шаблонов) проверяются параллельными запросами.

## Уровни

| Уровень | Проект | Что проверяет | Скорость |
|---|---|---|---|
| Unit | `tests/GroupGame.UnitTests` | доменные правила, валидаторы, форматтеры, мапперы | миллисекунды |
| Integration | `tests/GroupGame.IntegrationTests` | endpoint'ы, авторизация, транзакции, БД | секунды |
| Smoke | `scripts/smoke.ps1` | сквозные сценарии по живому API | секунды |
| Frontend unit | `apps/admin-web` (vitest), `apps/mobile` (jest) | логика API-слоя, роут-гарды, мапперы, форматтеры | миллисекунды |
| Architecture | `tests/GroupGame.IntegrationTests/ArchitectureTests.cs` | запрет SQLite, чистота Domain, отсутствие БД в клиентах | миллисекунды |

## Обязательные сценарии (критерии приёмки ТЗ §25)

| # | Сценарий | Где |
|---|---|---|
| A1 | Регистрация → вход → refresh (ротация) → выход | `IntegrationTests/Auth` |
| A2 | Создание игры без entitlement → 403; с Premium → 201 | `IntegrationTests/Games` |
| A3 | Заполнение основного списка → следующий участник в резерв с корректной позицией | `IntegrationTests/Games` |
| A4 | 10 параллельных join за последнее место → ровно один `Main` | `IntegrationTests/Games/ConcurrencyTests` |
| A5 | Отмена участника → ровно одно продвижение из резерва | `IntegrationTests/Games` |
| A6 | Конкурентные отмены не создают дублей в основном списке | `IntegrationTests/Games/ConcurrencyTests` |
| A7 | Запись в отменённую/завершённую игру, дубль участия, blacklist → запрещены | `IntegrationTests/Games` |
| A8 | Изменения игры и продвижение очереди отражаются в истории и уведомлениях | `IntegrationTests/Games` |
| A9 | Шаблон: повторная генерация не создаёт дублей | `IntegrationTests/Games/Templates` |
| A10 | Миграции разворачивают схему с нуля; SQLite отсутствует | CI + `ArchitectureTests` |
| A11 | Роли админ-панели: модератор не может менять роли, администратор может | `IntegrationTests/Auth`/`Admin` |
| A12 | Посещаемость и рейтинги: только организатор после завершения, только участники | `IntegrationTests/Games` |
| A13 | Администратор вручную активирует / приостанавливает / возобновляет / удаляет подписку пользователя; модератор получает 403; действия попадают в аудит | `IntegrationTests/Admin/AdminSubscriptionsTests` |
| A14 | Оплата подписки проходит через заменяемый `IPaymentGateway`: checkout создаёт `Pending`-подписку и платёж симулятора (`provider: Simulated`, `externalId: sim_*`); активация — только после подтверждения администратора | `UnitTests/Subscriptions/PaymentGatewayTests`, `SubscriptionsTests.Checkout_CreatesPendingPayment_SimulatedPaymentAwaitsAdminApproval` |
| A15 | За 12 часов до игры участнику основного состава приходит `Reminder12h`; повторно не отправляется | `IntegrationTests/Games/GameJobsTests.Reminders_Send12hNoticeWhenGameStartsInTenHours` |
| A16 | Premium: checkout → `Pending`, оплата на странице-симуляторе → `PendingApproval`, подтверждение администратором → `Active` и права; отклонение → `Cancelled`; до подтверждения прав нет | `IntegrationTests/Admin/AdminSubscriptionsTests.PaymentFlow_*`, `SubscriptionsTests.Checkout_CreatesPendingPayment_SimulatedPaymentAwaitsAdminApproval` |
| A17 | Режимы: Development/Test — `GroupeGameBaseTest` + демо-оплата; Production — `GroupeGameBase`, оплата через внешний реальный провайдер (TBD; пока `Disabled` → checkout `503`, ручная активация), симулятор запрещён (fail-fast) | `PaymentGatewayResolverTests`, `scripts\run-api.ps1 -Mode` |

## Запуск

```powershell
# подготовка БД (один раз)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db.ps1

# все тесты (используют отдельную базу GroupeGame_test, а не GroupeGameBaseTest режимов запуска)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1

# только unit / только integration
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1 -Unit
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1 -Integration

# фильтр по имени
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1 -Integration -Filter "FullyQualifiedName~JoinGame"

# сквозной smoke по живому API (сам поднимает API при необходимости)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\smoke.ps1
```

Переменная `GROUPGAME_TEST_CONNECTION` задаёт тестовую БД (по умолчанию
`Host=127.0.0.1;Port=55432;Database=groupgame_test;Username=postgres;Password=postgres`).

### Frontend (веб-приложение)

```powershell
cd apps\admin-web
npm run typecheck          # tsc --noEmit, strict
npm test -- --run          # vitest: нормализация API, гарды, страницы
npm run build              # production-сборка

# E2E в реальном браузере (Playwright): API на :5080, dev-сервер на :5173
node scripts\verify-admin-ui.mjs    # 14 разделов админки
node scripts\verify-player-ui.mjs   # кабинет игрока: каталог, запись/отмена, создание игры, профиль
node scripts\verify-mobile-web.mjs  # мобильный клиент в браузере (Expo web, :8081): онбординг, вход, лента

# уведомления: колокольчик/экран уведомлений открывает карточку связанной игры
node scripts\verify-notification-deeplink.mjs   # веб, :5173
node scripts\verify-map.mjs                    # карта: выбор точки, геокодирование адреса, карточка игры
node scripts\verify-theme.mjs                  # темы light/dark/system, город каталога из профиля, Premium-залы
node scripts\verify-https.mjs                  # HTTPS-only: закрытые http-листенеры, вход по https, CORS
node scripts\verify-venues.mjs                 # личные залы, запрет двойного бронирования, редактирование игры
node scripts\verify-i18n.mjs                   # переключение ru/ky/en в вебе (вход, админка, кабинет)`r`nnode scripts\verify-https.mjs                  # HTTPS-only: http-листенеры закрыты, вход по https, CORS для https-origin
node scripts\verify-mobile-notification.mjs     # Expo web, :8081
```

Многоязычность: unit-тесты LocalizationTests (Application) + интеграционные LocalizationEndpointsTests;
веб src/i18n/locales/locales.test.ts и мобайл src/i18n/__tests__/locales.test.ts проверяют паритет
ключей ru/en/ky и отсутствие пустых переводов.

E2E-скрипты собирают ошибки страницы, консоли и неуспешные API-запросы. Локальный dev-сертификат`r`nсамоподписанный: скрипты запускают браузер с `ignoreHTTPSErrors` и выставляют`r`n`NODE_TLS_REJECT_UNAUTHORIZED=0` только внутри проверки. прогон считается
успешным, только если все три списка пусты. Скриншоты сохраняются в `docs/screenshots/`.

## Browserless (удалённый браузер Playwright)

Один существующий Playwright-workflow — `scripts/verify-https.mjs` — может запускать браузер в Browserless
(управляемый облачный Chromium). Режим включается переменной окружения `BROWSERLESS_TOKEN`; без неё скрипт,
как и раньше, запускает локальный Chromium.

1. Создайте аккаунт на https://browserless.io/ и скопируйте API-токен из личного кабинета
   (https://browserless.io/account/). Токен — секрет: не коммитьте его и не пишите в файлы проекта,
   задавайте только через переменную окружения (в `.env.example` переменная `BROWSERLESS_TOKEN` объявлена пустой).
2. Задайте переменную в текущей сессии PowerShell:

   ```powershell
   $env:BROWSERLESS_TOKEN = '<ваш токен>'
   ```

3. Минимальный пример против публичной страницы (https://example.com):

   ```powershell
   node scripts\browserless-example.mjs
   ```

   Ожидаемый вывод: `Browserless ответил. Заголовок страницы: Example Domain`.

4. Прогон workflow через Browserless:

   ```powershell
   node scripts\verify-https.mjs
   ```

   Скрипт подключается к `wss://production-sfo.browserless.io` (см. https://docs.browserless.io/baas/quick-start);
   регион можно сменить переменной `BROWSERLESS_ENDPOINT`. Удалённый браузер ходит по сети Browserless,
   поэтому целевые адреса (`WEB_URL`, `API_URL`) должны быть доступны из интернета: локальные
   `https://127.0.0.1:...` из Browserless не открываются — для них оставьте `BROWSERLESS_TOKEN` пустым.

## Добавление теста

```csharp
public sealed class JoinGameTests : ApiTestBase
{
    [Fact]
    public async Task Join_WhenFull_PutsUserInWaitlist()
    {
        var organizer = await RegisterOrganizerWithPremiumAsync();
        var game = await CreateGameAsync(organizer, maxPlayers: 1);
        var player = await RegisterPlayerAsync();

        var response = await Client.PostAsync($"/api/games/{game.Id}/join", null, player.Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var participation = await response.ReadAsAsync<ParticipationDto>();
        participation.Status.Should().Be("Waitlist");
        participation.QueuePosition.Should().Be(1);
    }
}
```

Инфраструктура (`GroupGameApiFactory`, `ApiTestBase`) находится в
`tests/GroupGame.IntegrationTests/Harness`.

## CI

`.github/workflows/ci.yml` поднимает PostgreSQL-сервис и выполняет:
restore → build → unit-тесты → integration-тесты → проверку отсутствия pending-миграций →
`npm ci/build/test` для admin-web → `tsc`/`jest` для mobile → guard «SQLite запрещён».
