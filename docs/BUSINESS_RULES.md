# Бизнес-правила Group Game и точки их принудительного применения

Каждое правило реализовано **на сервере**. Наличие/скрытие элемента в UI защитой не считается.
Формат: правило → где применяется → как проверяется тестом.

## 1. Аккаунт и доступ

| # | Правило | Где применяется | Тест |
|---|---|---|---|
| R1 | Регистрация: email уникален (нормализованный), пароль ≥ 8 символов, содержит буквы и цифры | `RegisterHandler` + unique index `Users.NormalizedEmail` | `AuthTests.Register_DuplicateEmail_Returns409` |
| R2 | Статусы аккаунта `Active/Suspended/Blocked/Deleted`; вход и запись разрешены только `Active` | `LoginHandler`, `JoinGameHandler` (`IAccountGuard`) | `AuthTests.Login_BlockedAccount_Returns403` |
| R3 | Access token ≤ 15 мин, refresh ≤ 30 дней; refresh хранится только хешем, при обновлении ротируется | `JwtTokenService`, `RefreshTokenHandler` | `AuthTests.Refresh_RotatesAndRevokesOldSession` |
| R4 | Пароль/refresh-токен никогда не логируются и не возвращаются в списках сессий | DTO не содержат полей, логи без PII | `ArchitectureTests`/ревью |
| R5 | Список и отзыв активных сессий доступны пользователю; `logout-all` отзывает все | `UserSession` + endpoints `/api/auth/sessions` | `AuthTests.LogoutAll_RevokesEverySession` |
| R6 | Удаление аккаунта — анонимизация с сохранением минимально необходимых записей | `DeleteMyAccountHandler` | `AuthTests.DeleteAccount_Anonymizes` |
| R7 | Роли системы: `User`, `Moderator`, `Administrator`; менять роли может только `Administrator` | policy `RequireAdministrator` + `UpdateUserRolesHandler` | `AdminUsersTests.NonAdmin_CannotChangeRoles_403` |

## 2. Игры: создание и жизненный цикл

| # | Правило | Где применяется | Тест |
|---|---|---|---|
| R8 | Создание игры требует entitlement `CREATE_GAME` (Premium) — прямой API-вызов без права возвращает 403 | `CreateGameHandler` → `IEntitlementService.EnsureEntitlementAsync` | `GamesTests.CreateGame_WithoutEntitlement_403`, `..._WithPremium_201` |
| R9 | `OrganizerId` берётся только из JWT, из тела запроса игнорируется | `CreateGameHandler` | `GamesTests.CreateGame_IgnoresOrganizerIdFromBody` |
| R10 | Статус набора (`Open/Full`) и число свободных мест рассчитывает сервер | `Game.CalculateStatus`, агрегаты в DTO | `GameRulesTests.CalculateStatus_*` |
| R11 | Существенные изменения (время/место/цена) пишут `GameHistory` и уведомляют участников | `UpdateGameHandler` | `GamesTests.UpdateGame_WritesHistoryAndNotifies` |
| R12 | Отмена игры: статус `Cancelled`, набор закрыт, история сохранена, уведомлены main + waitlist | `CancelGameHandler` | `GamesTests.CancelGame_NotifiesAllParticipants` |
| R13 | Статусы `InProgress/Completed` выставляются сервером по времени (фоновая задача), клиент их не задаёт | `GameStatusJob` | `JobsTests.GameStatusTransitions` |

## 3. Участие и резервная очередь (критично)

| # | Правило | Где применяется | Тест |
|---|---|---|---|
| R14 | Первые `MaxPlayers` допустимых участников → `Main`; следующие → `Waitlist` с FIFO `QueuePosition` | `JoinGameHandler` + `ParticipationRules` | `JoinTests.FirstN_AreMain_RestAreWaitlist` |
| R15 | Один пользователь — одно участие на игру (повторный join → 409) | unique `(GameId, UserId)` + handler | `JoinTests.DuplicateJoin_409` |
| R16 | Нельзя одновременно быть в `Main` и `Waitlist` | единственная строка участия на пару | `JoinTests.NoDuplicateRows` |
| R17 | Запись в `Cancelled/Completed/InProgress` игру или после начала → 422 | `Game.AcceptsParticipants` | `JoinTests.JoinCancelled_422` |
| R18 | Участник личного blacklist организатора не может записаться и попасть в резерв → 403 | `JoinGameHandler` | `JoinTests.Blacklisted_403` |
| R19 | При освобождении места первый по очереди переводится в `Main` **ровно один раз**, даже при конкурентных запросах | транзакция + `pg_advisory_xact_lock` + `SelectNextForPromotion` | `LeaveTests.ConcurrentLeave_SinglePromotion` |
| R20 | Одновременные запросы за последнее место: ровно один `Main`, остальные `Waitlist` | advisory lock + unique index | `ConcurrencyTests.LastSlot_OnlyOneMain` |
| R21 | После продвижения/отмены позиции очереди пересчитываются (1..N без дыр) | `NormalizeQueuePositions` | `ParticipationRulesTests.NormalizeQueue` |
| R22 | Каждое изменение участия пишется в `GameParticipantHistory` с временем | handlers Join/Leave/Promote/Remove | `JoinTests.WritesHistory` |
| R23 | Пользователь из blacklist пропускается при автопродвижении | `SelectNextForPromotion(blockedIds)` | `ParticipationRulesTests.SkipBlocked` |

## 4. Отмена участия

| # | Правило | Где применяется | Тест |
|---|---|---|---|
| R24 | Самостоятельная отмена не позднее чем за `CancellationDeadlineHours` (по умолчанию 3 ч, значение из настроек/игры) | `LeaveGameHandler` | `LeaveTests.AfterDeadline_422` |
| R25 | После дедлайна отменить может организатор/администратор с указанием причины (`force`), факт поздней отмены фиксируется (`IsLateCancellation`) | `LeaveGameHandler` | `LeaveTests.OrganizerForceCancel_Allowed` |
| R26 | Правило продвижения после поздней отмены параметризуемо; по умолчанию место передаётся первому из резерва до начала игры | настройка + `PromoteFromWaitlistHandler` | `LeaveTests.LateCancel_PromotesByDefault` |

## 5. Посещаемость и рейтинги

| # | Правило | Где применяется | Тест |
|---|---|---|---|
| R27 | Отметки `Attended/NoShow/Excused` ставит только организатор (или админ), только после `Completed` | `MarkAttendanceHandler` | `AttendanceTests.*` |
| R28 | Хранится `GameId, UserId, MarkedByUserId, Status, MarkedAt` | сущность `GameAttendance` + unique `(GameId,UserId)` | `AttendanceTests.Upsert` |
| R29 | Показатели посещаемости/неявок в профиле; порог ограничений настраивается, а не зашит | `AttendanceSummaryHandler` + `SystemSettingKeys.NoShowLimitPerMonth` | `AttendanceTests.Summary` |
| R30 | Оценивать может только подтверждённый участник игры (по посещаемости), не себя, не повторно | `CreateRatingsHandler` + unique `(GameId,FromUserId,ToUserId)` | `RatingsTests.*` |
| R31 | Оценки 1–5, отзыв необязателен; оценки скрыты до раскрытия (по умолчанию 48 ч, настройка) | `Rating.IsVisible/VisibleAt`, `Game.RatingsAreOpen` | `RatingRulesTests.Window` |

## 6. Blacklist, жалобы, модерация

| # | Правило | Где применяется | Тест |
|---|---|---|---|
| R32 | Организатор ведёт личный blacklist (дата + необязательная причина), может снять блокировку | endpoints `/api/blacklist` | `BlacklistTests.*` |
| R33 | Глобальную блокировку выполняют `Moderator/Administrator`; решение фиксируется в `ModerationAction` | `ResolveComplaintHandler` | `ModerationTests.*` |
| R34 | Жалобы: категории `NoShow/Insult/AggressiveBehavior/Fraud/InappropriateContent/Other`, статусы `New/InReview/Resolved/Rejected` | `Complaint` + endpoints | `ComplaintTests.*` |
| R35 | Все действия модерации/администрирования пишутся в `AuditLog` | `IAuditLogger` во всех админ-хендлерах | `AuditTests.AdminAction_IsAudited` |

## 7. Подписки и права

| # | Правило | Где применяется | Тест |
|---|---|---|---|
| R36 | Права не сводятся к флагу `IsPremium`: `SubscriptionPlan`, `Subscription`, `Entitlement`, `PlanEntitlement`, `SubscriptionUsage` | модель БД + `IEntitlementService` | `EntitlementTests.*` |
| R37 | На каждом защищённом действии право проверяется на сервере | `EnsureEntitlementAsync` в handler'ах | `GamesTests.CreateGame_WithoutEntitlement_403` |
| R38 | Free: просмотр/поиск/запись/отмена в рамках правил. Premium: создание игр и доп. функции | сиды планов + handler'ы | `EntitlementTests.Free_CannotCreateGame` |
| R39 | Платёжные callback идемпотентны, привязка к провайдеру (`Manual/GooglePlay/Apple/Web/Simulated/Disabled`); оплата идёт через заменяемый `IPaymentGateway`: симулятор — только Development/Test, Production — внешний реальный провайдер (TBD), до его подключения временный `Disabled` | `BillingWebhookHandler`, `CheckoutCommandHandler`, `PaymentsModule` | `SubscriptionsTests.Webhook_*`, `PaymentGatewayTests.*` |

## 8. Уведомления

| # | Правило | Где применяется | Тест |
|---|---|---|---|
| R40 | In-app уведомления обязательны для событий: запись, резерв, продвижение, отмена игры, изменения, напоминания 24/12/3 ч, открытие оценок, подписка, модерация | `INotificationService` вызывается из handlers/jobs | `NotificationTests.*` |
| R41 | Push отправляется асинхронно, с ретраями; учитываются пользовательские настройки по типам | `NotificationPreference` + Quartz job | `NotificationTests.RetryAndPreferences` |
| R42 | Пользователь может отключить push/e-mail по типам, не теряя in-app | `/api/notification-preferences` | `NotificationTests.Preferences` |
| R51 | Организатор получает in-app уведомление о каждой записи в игру (`ParticipantJoined`, в т.ч. резерв) и об отмене участия (`ParticipantLeft`, с указанием, кто занял место из резерва) | `ParticipationService.JoinAsync/LeaveAsync` | `ParticipationTests.Join_NotifiesOrganizer_*`, `Leave_NotifiesOrganizer_*` |
| R52 | Уведомление содержит `data.gameId`, по которому клиент открывает карточку соответствующей игры (колокольчик и экран уведомлений) | `Notification.DataJson` → `NotificationDto.Data` | веб/мобильный E2E уведомлений |
| R53 | Организатор может вести личные залы (`Venue.OwnerUserId`); они видны только владельцу и администраторам и недоступны в чужих играх | `VenueService`, `CatalogQueries`, `VenueRules.CanUse` | `PersonalVenuesTests.PersonalVenue_VisibleOnlyToOwner`, `ForeignPersonalVenue_CannotBeUsed` |
| R54 | На одной площадке нельзя провести две игры с пересечением интервалов `[start, start+duration)`; проверка выполняется сервером при создании и изменении игры (409 `VENUE_TIME_CONFLICT`), касание границами допустимо | `VenueAvailabilityGuard`, `CreateGameHandler`, `UpdateGameHandler` | `PersonalVenuesTests.CreateGame_OnBusyVenue_*`, `UpdateGame_ToBusyTime_*`, `VenueRulesTests` |
| R55 | Изменение игры организатором фиксируется в истории и уведомляет всех участников (`GameChanged`, основной состав и резерв), отмена — `GameCancelled`; оба уведомления содержат `data.gameId` | `UpdateGameHandler`, `CancelGameHandler` | `PersonalVenuesTests.UpdateGame_NotifiesAllParticipants` |
| R56 | Координаты площадки опциональны; при создании/редактировании площадки их можно указать кликом по карте. Если координаты заданы, они валидируются диапазоном широты/долготы и используются только для отображения карты (не влияют на доступность зала); карта — визуализация, бронирование остаётся по интервалам `[start, start+duration)` (R54) | `UpsertVenueRequest`/`VenueService`, веб `MapPickerModal` | `verify-map.mjs`, web `map.test.ts` |
| R57 | Создание личного зала организатора требует подписки Premium (entitlement `CREATE_GAME`), как и создание игры; Free-пользователь получает 403 `ENTITLEMENT_REQUIRED`. Редактирование/удаление ранее созданных залов остаётся доступным владельцу | `VenueService.CreateAsync` | `PersonalVenuesTests.CreateVenue_FreeUser_ReturnsEntitlementRequired`, веб E2E `verify-theme.mjs` |
| R58 | Если у площадки/игры задан только адрес, точка для карты определяется серверным геокодированием (Nominatim через прокси, кэш); при недоступности геокодера карта показывает координатную сетку/сообщение, запись в игру не блокируется | `MapGeocodeService`, веб `useGeocode` | `MapGeocodeTests`, веб E2E `verify-map.mjs` |
| R59 | Администратор вручную управляет подписками пользователя: активация без оплаты (`provider: Manual`, срок в месяцах), приостановка (`Suspended` — права не действуют, период сохраняется), возобновление (при истёкшем периоде начинается новый) и удаление; доступно только роли Administrator, каждое действие пишется в `AuditLog` | `AdminSubscriptionCommands`, `/api/admin/subscriptions/*` | `AdminSubscriptionsTests.*` |
| R60 | За 12 часов до начала игры каждому участнику основного состава отправляется напоминание `Reminder12h` (часы задаются настройкой `notifications.reminder_hours`, по умолчанию `24,12,3`); повторно не отправляется, для отменённых/начавшихся игр не создаётся | `GameReminderProcessor`/`GameReminderJob` | `GameJobsTests.Reminders_Send12hNoticeWhenGameStartsInTenHours` |
| R61 | Оплата Premium — двухшаговый демо-флоу: checkout создаёт подписку `Pending`; клиент «оплачивает» на странице-симуляторе внешнего сервиса (`simulate-payment` → `PendingApproval`, деньги не списываются); администратор подтверждает оплату (`confirm-payment` → `Active` и права выдаются) или отклоняет (`reject-payment` → `Cancelled`). До подтверждения администратором права не действуют; решение администратора пишется в `AuditLog` и уведомляет игрока | `CheckoutCommandHandler`, `SimulateSubscriptionPaymentCommand`, `ConfirmSubscriptionPaymentCommand`, `/api/subscriptions/{id}/simulate-payment`, `/api/admin/subscriptions/{id}/confirm-payment` | `SubscriptionsTests.Checkout_CreatesPendingPayment_SimulatedPaymentAwaitsAdminApproval`, `AdminSubscriptionsTests.PaymentFlow_*` |
| R62 | Три режима запуска: Development и Test работают с базой `GroupeGameBaseTest`, демо-оплата через симулятор разрешена; Production работает только с `GroupeGameBase`, демо-данные не создаются, оплата — через внешний реальный провайдер (симулятор запрещён; пока провайдер не выбран — временный `Payments:Provider=Disabled`: checkout 503, подписку активирует администратор вручную; ADR-0004) | `appsettings.{Development,Test,Production}.json`, `PaymentsModule`/`PaymentGatewayResolver`, `scripts/run-api.ps1` | `PaymentGatewayResolverTests.*`, проверка режимов `run-api.ps1 -Mode` |

## 9. Безопасность и приватность (сквозные)

| # | Правило | Где применяется |
|---|---|---|
| R43 | Клиент не может прислать роль, цену, статус подписки, любое расчётное поле как истину | DTO не содержат этих полей для записи |
| R44 | Валидация всех входных данных (FluentValidation), ограничение размера/типа файлов | `ApiExceptionHandler` → 400 |
| R45 | HTTPS, CORS по списку доменов, rate limiting, защита от brute force | `ServiceRegistration` |
| R46 | Секреты только из окружения; `.env.example` без значений; `.local/` в `.gitignore` | репозиторий |
| R47 | Запрет SQLite на любом уровне | `ArchitectureTests.NoSqlite` |
| R48 | Часовые пояса: хранение UTC, расчёт локального времени и DST-safe генерация | `RecurrenceRules`, DTO `startLocal` |
| R49 | Пагинация, фильтрация и сортировка выполняются на сервере (в SQL) | handlers каталога |
| R50 | Миграции EF Core в репозитории, схема разворачивается с нуля | `dotnet ef database update` |


## Минимум участников

Организатор может задать `minParticipants` (0 — не проверять). В момент дедлайна отмены
(`start - cancellationDeadlineHours`) фоновая задача отменяет игру, если в основном списке
записано меньше `minParticipants` участников (гости учитываются как места). Всем записавшимся
(Main/Waitlist) и организатору отправляется уведомление `GameCancelled`.


## Надёжность игрока

- Старт: `Reliability = 100`, хранится в `Users.Reliability`. Миграция `ReliabilityDefault100` выставляет
  `Reliability = 100` существующим пользователям (у которых было 0) и задаёт дефолт колонки `100`;
  это проверяется тестом `ReliabilityTests.Migration_ReliabilityDefaultAndBackfill_AreApplied`.
- Неявка (`AttendanceStatus.NoShow`): −10, серия посещений сбрасывается.
- Каждые 3 посещения подряд (`Attended`): +10, максимум 100; серия сбрасывается.
- `Excused` не меняет надёжность и серии.
- Если на новой неявке 3 неявки подряд или надёжность < 71 — пользователь автоматически попадает в чёрный список
  (`Users.IsBlacklisted = true` + запись `BlacklistEntries` с `OwnerUserId = null`, `IsAutomatic = true`).
  Автоблокировка срабатывает только на новой отметке `NoShow`; при других отметках надёжность и серии
  пересчитываются, но блокировка не создаётся. Это проверяется тестами
  `ReliabilityRulesTests.RecoveredReliability_DoesNotTriggerBlacklistAgain`,
  `ReliabilityRulesTests.NewNoShowAfterRecovery_TriggersBlacklistAgain` и
  `ReliabilityTests.UnblockedAfterRecovery_IsNotAutoBlacklistedAgain`.
- Автоматическая блокировка видна в админ-журнале «Блокировки» (владелец «Система») и снимается там же;
  после снятия пользователь снова может записываться, а надёжность продолжает пересчитываться по истории;
  восстановление посещениями не блокирует игрока повторно, новая неявка с условием блокировки — блокирует.
- `NoShow`/`Attended` пересчитываются по полной истории посещаемости при каждой отметке (исправление
  отметки организатором даёт корректный результат).


## Очередь резерва и замена по надёжности

- Если игра заполнена и записывается новый игрок с надёжностью **100**, а в основном списке есть
  участник с надёжностью ниже 100, то участник с самой низкой надёжностью переводится в резерв,
  а новый игрок занимает его место в основном списке. Организатор и участники с гостями не вытесняются.
- Если надёжность нового игрока ниже 100 или более низкого участника нет — новый игрок идёт в резерв.
- Резерв сортируется: **надёжность по убыванию**, затем **время записи по возрастанию** (кто раньше
  записался — выше; при равной надёжности раньше записавшийся получает место первым).
- Продвижение из резерва при освобождении места использует тот же порядок.


## Аренда, оплата участия и аналитика организатора

- В личной площадке можно указать «Сумму за аренду» за игру (`Venue.RentalCost`).
- При отметке посещаемости организатор указывает, оплатил ли участник (`IsPaid`, по умолчанию да).
- Доход организатора за период = сумма `цена игры × (1 + гости)` по участникам со статусом
  `Attended` и `IsPaid = true`.
- Расход = `RentalCost` площадки за каждую завершённую игру в периоде, если аренда задана.
- Чистая прибыль = доход − расходы на аренду.
- Аналитика доступна организатору в разделе «Аналитика заработка»: KPI, графики по дням и таблица игр.


## Аналитика заработка — только Premium

Пункт меню «Аналитика заработка» отображается в веб- и мобильном приложении только пользователям
с активным entitlement `CREATE_GAME` (Premium). Прямой заход на страницу/экран без Premium показывает
предложение оформить подписку; API `GET /api/organizer/analytics` возвращает `403 ENTITLEMENT_REQUIRED`.

Исключение для администратора: в веб-админке «Пользователи → Аналитика заработка» (маршрут
`/admin/analytics?userId=...`) и в API с параметром `userId` администратор может открыть аналитику
любого пользователя, включая пользователей без активного Premium. Для не-администратора запрос
чужой аналитики возвращает `403 FORBIDDEN`. Обычная страница `/play/analytics` по-прежнему показывает
только аналитику самого пользователя.


## Пользовательское соглашение и Соглашение организатора

- При регистрации обязательна галочка принятия Пользовательского соглашения
  (`acceptTerms=true`); кнопка «Показать Пользовательское соглашение» открывает документ
  `GET /api/legal/documents/user-agreement`.
- При оформлении Premium обязательна отдельная галочка принятия Соглашения организатора
  (`acceptOrganizerAgreement=true`); кнопка открывает `GET /api/legal/documents/organizer-agreement`.
- Факт принятия записывается в AuditLog: `legal.user_agreement.accepted` и
  `legal.organizer_agreement.accepted` с версией документа `1.0`.
- Соглашение организатора закрепляет, что всю ответственность за организацию и проведение
  Игр, площадку, участников, расчёты, безопасность и последствия несёт Организатор;
  Платформа является техническим посредником с минимальной ответственностью в пределах,
  допускаемых законодательством.
- Тексты документов: `docs/legal/user-agreement.md`, `docs/legal/organizer-agreement.md`.
