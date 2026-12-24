# Group Game API — контракт REST/JSON

Базовая точка: `/api`. Кодировка JSON — camelCase, enum'ы — строками, даты — ISO 8601 UTC
(`2026-11-25T10:00:00Z`), длительности — минутами, деньги — `priceAmount` (decimal) + `currency` (ISO 4217).
Аутентификация: `Authorization: Bearer <accessToken>`. Идентификаторы — GUID строками.

Документация генерируется автоматически: `GET /openapi/v1.json`, интерактивно — `/scalar`.
Файл `docs/openapi.json` — снимок контракта для генерации TypeScript-типов (`npm run gen:api`).

## Общие форматы

**Транспорт:** только HTTPS. HTTP-листенеры не запускаются; Kestrel отдаёт HSTS и перенаправление`r`nна HTTPS (`Https:Port`, по умолчанию 5443). Клиенты используют только https-адреса API.`r`n`r`n**Язык и локализация.** Ошибки (`ProblemDetails.detail`) локализуются по заголовку `Accept-Language`
(`ru`, `ky`, `en`); `title` — machine-readable код. In-app уведомления создаются на языке получателя
(`User.PreferredLanguage`) по шаблонам типа события: `data.gameId` используется для названия игры.
Язык профиля меняется через `PUT /api/users/me {preferredLanguage}`.

Пагинированный ответ:
```json
{ "items": [], "page": 1, "pageSize": 20, "totalCount": 42, "totalPages": 3 }
```
Ошибка (RFC 7807 ProblemDetails):
```json
{ "type": "https://httpstatuses.io/409", "title": "SLOT_UNAVAILABLE",
  "status": 409, "detail": "Место уже занято", "errors": { "field": ["msg"] }, "traceId": "..." }
```
Коды ошибок (`title`): `VALIDATION_ERROR` 400, `UNAUTHORIZED` 401, `FORBIDDEN` 403,
`NOT_FOUND` 404, `CONFLICT`/`SLOT_UNAVAILABLE`/`ALREADY_JOINED`/`BLACKLISTED`/`CANCELLATION_DEADLINE_PASSED`
409/422, `ENTITLEMENT_REQUIRED` 403, `RATE_LIMITED` 429, `GAME_NOT_JOINABLE` 422, `INTERNAL` 500.

## Аутентификация и профиль

| Метод | Путь | Описание |
|---|---|---|
| POST | `/api/auth/register` | регистрация `{email,password,firstName,lastName,cityId?,preferredLanguage?,acceptTerms:true}` → `AuthResponse`; без `acceptTerms=true` → `400 VALIDATION_ERROR`; принятие фиксируется в AuditLog `legal.user_agreement.accepted` |
| POST | `/api/auth/login` | `{email,password}` (+ устройство) → `AuthResponse` |
| POST | `/api/auth/refresh` | `{refreshToken}` → `AuthResponse` (ротация токена) |
| POST | `/api/auth/logout` | `{refreshToken}` — отзыв текущей сессии |
| GET | `/api/legal/documents/{code}` | анонимный: правовой документ `{code,title,version,effectiveDate,content}`; `code` = `user-agreement` или `organizer-agreement` |
| GET | `/api/system/info` | анонимный: режим API `{environment, demoAccessEnabled, demoAccounts[]}`; демо-учётки отдаются только в Development при `Demo__ExposeCredentials=true`; в Test и Production `demoAccessEnabled=false`, список пуст |
| POST | `/api/auth/logout-all` | отзыв всех сессий |
| POST | `/api/auth/forgot-password` | `{email}` → всегда 202 |
| POST | `/api/auth/reset-password` | `{email,token,newPassword}` |
| POST | `/api/auth/confirm-email` | `{userId,token}` |
| POST | `/api/auth/resend-confirmation` | `{email}` |
| GET | `/api/auth/sessions` | активные сессии пользователя |
| DELETE | `/api/auth/sessions/{id}` | отзыв сессии |

`AuthResponse`:
```json
{ "accessToken":"...", "refreshToken":"...", "expiresIn":900,
  "user": { "id":"...", "email":"...", "firstName":"...", "lastName":"...", "photoUrl":null,
            "cityId":null, "cityName":null, "accountStatus":"Active", "roles":["User"],
            "preferredLanguage":"ru", "emailConfirmed":true, "createdAt":"...",
            "attendanceRate":1.0, "noShowCount":0, "gamesPlayed":0 } }
```

| Метод | Путь | Описание |
|---|---|---|
| GET | `/api/users/me` | профиль с видами спорта и рейтингом |
| PUT | `/api/users/me` | `{firstName,lastName,photoUrl,phoneNumber,cityId,preferredLanguage}` |
| PUT | `/api/users/me/sports` | `{sports:[{sportId,levelId}]}` |
| POST | `/api/users/me/photo` | multipart, ≤5 МБ, jpeg/png/webp |
| GET | `/api/users/{id}` | публичный профиль + рейтинг + показатели посещаемости |
| GET | `/api/users/{id}/ratings` | пагинация отзывов/оценок о пользователе |
| GET | `/api/users/me/games` | `?role=organizer|player&scope=upcoming|past` → список моих игр |
| DELETE | `/api/users/me` | запрос удаления аккаунта (анонимизация) |

## Справочники

> Личные залы (`POST/PUT /api/venues`) создаются только с entitlement `CREATE_GAME` (Premium): иначе `403 ENTITLEMENT_REQUIRED`. Площадки платформы (`OwnerUserId = null`) управляются администратором.


| Метод | Путь | Описание |
|---|---|---|
| GET | `/api/sports` | активные виды спорта |
| GET | `/api/sports/{id}/levels` | уровни вида спорта |
| GET | `/api/cities` | `?search=` активные города |
| GET | `/api/venues` | `?cityId=&search=` площадки: платформенные всем, личные — только владельцу |
| GET | `/api/venues/{id}` | площадка (личная чужая → 404) |
| GET | `/api/venues/my` | личные залы текущего организатора (только авторизованным) |
| POST | `/api/venues` | создать личный зал `{cityId,name,address,latitude?,longitude?,description?,contactInfo?}` |
| PUT | `/api/venues/{id}` | изменить свой зал (владелец; администратор может любой) |
| DELETE | `/api/venues/{id}` | мягко удалить свой зал; 409 `VENUE_IN_USE`, если есть будущие игры |
| GET | `/api/venues/{id}/availability` | `?startUtc=&durationMinutes=&excludeGameId=` → `{isAvailable,conflicts:[{gameId,gameName,startUtc,endUtc}]}` |
| GET | `/api/entitlements` | каталог прав |

Личные залы (`Venue.OwnerUserId != null`) не видны другим организаторам и не могут быть выбраны
в чужой игре: `POST/PUT /api/games` вернёт 403. Пересечение игр на одной площадке запрещено:
создание/изменение игры на занятый интервал → 409 `VENUE_TIME_CONFLICT` (интервалы проверяются
сервером в транзакции с advisory-lock игры; касание границами конфликтом не считается).

## Карта

Тайловый прокси для карты площадок: клиенты грузят PNG с нашего API, внешние запросы делает сервер.

| Метод | Путь | Доступ | Описание |
|---|---|---|---|
| GET | `/api/map/tiles/{z}/{x}/{y}` | анонимный | PNG-тайл OpenStreetMap; `404`, если тайл вне диапазона `Map:MinZoom..MaxZoom` или внешняя сеть недоступна |
| GET | `/api/map/geocode?query=…` | RequireUser | Геокодирование адреса через Nominatim: `{items:[{displayName,lat,lng}]}`; пустой список, если адрес не найден/внешняя сеть недоступна |

Поведение:
- тайлы кэшируются в памяти и на диске (`Map:CacheDirectory`, по умолчанию `map-cache`), браузеру отдаётся `Cache-Control: public,max-age=604800`;
- запросы к OSM идут через `HTTPS_PROXY` из окружения, если он задан; при ошибке сети endpoint отвечает `404` — клиент показывает координатную сетку с меткой;
- endpoint анонимный, т.к. изображения грузятся тегом `<img>` без `Authorization`; ограничен общей rate-limiting-политикой API;
- координаты площадок хранятся в `Venue.Latitude/Longitude` (опционально) и отдаются в `VenueDto` и `GameDto` (`latitude`, `longitude`);
- если координат нет, но есть адрес, клиент запрашивает геокодирование и показывает точку на карте; результаты кэшируются (`Map:GeocodeCacheMinutes`).

## Игры

`GameDto`:
```json
{ "id":"...", "name":"Волейбол на закате", "sportId":"...", "sportName":"Волейбол",
  "levelId":null, "levelName":null, "venueId":"...", "venueName":"...", "address":"...",
  "cityId":"...", "cityName":"...", "latitude":59.93, "longitude":30.31,
  "startDateTimeUtc":"2026-11-25T15:00:00Z", "endDateTimeUtc":"2026-11-25T17:00:00Z",
  "timeZoneId":"Europe/Moscow", "startLocal":"2026-11-25T18:00:00", "durationMinutes":120,
  "maxPlayers":12, "minParticipants":2, "occupiedPlaces":10, "waitlistCount":2, "freePlaces":2,
  "priceAmount":500.00, "currency":"RUB", "description":"...", "rules":"...",
  "visibility":"Public", "status":"Open", "organizer": { "id":"...", "displayName":"...",
  "photoUrl":null, "rating":4.8, "ratingCount":12 }, "cancellationDeadlineHours":3,
  "myParticipation": { "status":"Main", "queuePosition":null } | null,
  "createdAt":"...", "updatedAt":"..." }
```
Статусы игры: `Draft|Open|Full|InProgress|Completed|Cancelled`. Видимость: `Public|Unlisted|Private`.
Статус участника: `Main|Waitlist|Cancelled|Removed`.

| Метод | Путь | Описание |
|---|---|---|
| GET | `/api/games` | каталог: `page,pageSize,cityId,sportId,levelId,venueId,dateFrom,dateTo,timeFrom,timeTo,minFreePlaces,maxPrice,freeOnly,status,format(Game|Training|Leisure|Meetup),sort(startAt|distance|createdAt|popularity — регистронезависимо),lat,lng,radiusKm,search` |
| POST | `/api/games` | создание (нужен entitlement `CREATE_GAME`) — `CreateGameRequest` (включая `format` и опционально `coverImageUrl`) → 201 `GameDto` |
| GET | `/api/games/{id}` | детали (доступ по видимости) |
| PUT | `/api/games/{id}` | редактирование организатором/админом; существенные изменения → история + уведомления |
| POST | `/api/games/{id}/cancel` | `{reason}` → отмена, уведомления участникам |
| POST | `/api/games/{id}/photo` | multipart `file` (jpeg/png/webp/gif ≤5 МБ), организатор/администратор → `{url}`; добавляет фото площадки в галерею, первое становится обложкой |
| POST | `/api/games/{id}/photos/{photoId}/cover` | выбрать фото обложкой каталога → `{url}` |
| DELETE | `/api/games/{id}/photos/{photoId}` | удалить фото галереи |
| GET | `/api/games/{id}/participants` | `{main:[], waitlist:[]}`; участник: фото, рейтинг, `levelName`, `reliability` (0..100) |
| GET | `/api/games/{id}/history` | история изменений игры |
| POST | `/api/games/{id}/join` | запись: 201 `ParticipationDto` (Main или Waitlist) |
| POST | `/api/games/{id}/leave` | отмена участия `{reason?}`; после дедлайна — 422 (кроме организатора: `force=true`) |
| POST | `/api/games/{id}/participants/{userId}/remove` | организатор исключает участника `{reason}` |
| POST | `/api/games/{id}/participants/{userId}/promote` | организатор вручную поднимает из резерва |
| POST | `/api/games/{id}/attendance` | `{marks:[{userId,status:Attended|NoShow|Excused}]}` |
| POST | `/api/games/{id}/ratings` | `{ratings:[{toUserId,score:1..5,comment?}]}` (после завершения) |
| GET | `/api/games/{id}/ratings` | оценки игры (после раскрытия) |
| POST | `/api/games/{id}/reports` | жалоба на игру |

`GameDto` содержит `coverImageUrl` (обложка каталога) и `photos[]` (галерея площадки: id/url/isCover).

`CreateGameRequest`: `{sportId,format?,name,levelId?,venueId?,customAddress?,startDateTimeUtc,durationMinutes,
timeZoneId,maxPlayers,minParticipants?,priceAmount,currency,description?,rules?,visibility,cancellationDeadlineHours}`.

`minParticipants` (0..maxPlayers, по умолчанию 0 — не проверять): если к дедлайну отмены записано меньше
участников (основной список, с учётом гостей), игра автоматически отменяется; уведомление `GameCancelled`
получают все записавшиеся (Main/Waitlist) и организатор.

Правила площадки при создании/изменении: `venueId` — площадка платформы или собственный личный зал
(чужая личная → 403); если на площадке уже есть игра на пересекающемся интервале
`[start, start+duration)` — 409 `VENUE_TIME_CONFLICT`. При изменении игры на занятое время —
тот же код; сама изменяемая игра (и её отменённые/завершённые записи) конфликтом не считается.

## Шаблоны повторяющихся игр

| Метод | Путь | Описание |
|---|---|---|
| GET | `/api/game-templates` | шаблоны организатора (админ видит все) |
| POST | `/api/game-templates` | создание (entitlement `CREATE_RECURRING_GAME`) |
| GET/PUT/DELETE | `/api/game-templates/{id}` | чтение/изменение/удаление |
| POST | `/api/game-templates/{id}/pause` | `{paused:true|false}` — влияет только на будущие экземпляры |
| GET | `/api/game-templates/{id}/games` | сгенерированные игры |

`GameTemplateDto`: `{id,name,sportId,venueId,levelId,durationMinutes,startTimeLocal:"18:00:00",
recurrence:"Daily|Weekly|SelectedDays",daysOfWeek:[1,3,5],startDate,endDate?,occurrences?,
maxPlayers,priceAmount,currency,timeZoneId,status:"Active|Paused|Archived",generatedCount,nextOccurrenceUtc}`.

## Посещаемость, оценки, blacklist, жалобы

| Метод | Путь | Описание |
|---|---|---|
| GET | `/api/users/me/attendance-summary` | `{played,attended,noShow,excused,attendanceRate}` |
| GET | `/api/blacklist` | личный чёрный список организатора |
| GET | `/api/admin/blacklist` | журнал всех личных блокировок (Moderator/Administrator), пагинация, `search` |
| DELETE | `/api/admin/blacklist/{id}` | снять блокировку (staff, пишется в AuditLog) |
| POST | `/api/blacklist` | `{blockedUserId,reason?}` |
| DELETE | `/api/blacklist/{id}` | снять блокировку |
| GET | `/api/my-reports` | мои жалобы |
| POST | `/api/complaints` | `{targetType:"User"|"Game",targetUserId?,targetGameId?,category,description}` |

Категории жалоб: `NoShow|Insult|AggressiveBehavior|Fraud|InappropriateContent|Other`.
Статусы: `New|InReview|Resolved|Rejected`.

## Подписки и права

| Метод | Путь | Описание |
|---|---|---|
| GET | `/api/subscriptions/plans` | тарифы с правами |
| GET | `/api/subscriptions/me` | текущая подписка, права, использование |
| POST | `/api/subscriptions/checkout` | создаёт подписку в статусе `Pending` и платёж во внешнем сервисе `{planCode, acceptOrganizerAgreement:true}`; без согласия организатора → `400 VALIDATION_ERROR`; принятие фиксируется в AuditLog `legal.organizer_agreement.accepted` (Development/Test — симулятор `Simulated`; Production — внешний реальный провайдер, пока не выбран → `Disabled`: `503 PAYMENT_UNAVAILABLE`, активация администратором) |
| POST | `/api/subscriptions/{id}/simulate-payment` | «оплата» на странице-симуляторе внешнего сервиса: подписка → `PendingApproval` (ждёт подтверждения администратора) |
| POST | `/api/subscriptions/cancel` | отмена автопродления |
| POST | `/api/billing/webhook` | заглушка платёжного callback (идемпотентно, требует подписи); ответ `{status: "Activated"|"Cancelled"|"Duplicate"|"Ignored", duplicate, subscriptionId}` |

Платёжный слой заменяемый: checkout вызывает `IPaymentGateway`, реализация выбирается в
`appsettings.json` по ключу `Payments:Provider` (по умолчанию `Simulated` — встроенный симулятор
внешнего сервиса). Полный демо-флоу Premium:

1. `POST /api/subscriptions/checkout {planCode, acceptOrganizerAgreement:true}` → подписка `Pending`, платёж создан;
2. клиент открывает страницу-симулятор оплаты и вызывает `POST /api/subscriptions/{id}/simulate-payment`;
   подписка переходит в `PendingApproval` (деньги не списываются);
3. администратор подтверждает оплату `POST /api/admin/subscriptions/{id}/confirm-payment` —
   подписка становится `Active` и права выдаются (или отклоняет оплату
   `POST /api/admin/subscriptions/{id}/reject-payment {reason?}` → `Cancelled`).

До подтверждения администратором права **не действуют**. Повторный checkout того же тарифа
возвращает уже созданную `Pending`/`PendingApproval` подписку (можно снова открыть симулятор).
Для подключения реального провайдера (ЮKassa/Stripe/Google Play) достаточно добавить реализацию
`IPaymentGateway` и зарегистрировать её в `PaymentsModule` — контракты API не меняются.

`SubscriptionPlanDto`: `{id,code,name,description,priceAmount,currency,billingPeriod:"Month|Year",
isActive,entitlements:[{code,name,limitValue,period}]}`.
Права: `CREATE_GAME`, `CREATE_RECURRING_GAME`, `ADVANCED_SEARCH`, `ADVANCED_STATISTICS`.
Статусы подписки: `Pending|PendingApproval|Active|Suspended|Cancelled|Expired`
(`Pending` — ожидает оплаты, `PendingApproval` — оплачена и ждёт подтверждения администратора,
`Suspended` — приостановлена администратором; во всех трёх права не действуют).
Провайдеры: `Manual|GooglePlay|Apple|Web|Simulated`.

## Уведомления

| Метод | Путь | Описание |
|---|---|---|
| GET | `/api/notifications` | `?page=&pageSize=&unreadOnly=` |
| GET | `/api/notifications/unread-count` | `{count}` |
| POST | `/api/notifications/{id}/read` | отметить прочитанным |
| POST | `/api/notifications/read-all` | все прочитаны |
| GET/PUT | `/api/notification-preferences` | настройки: `{pushEnabled, emailEnabled, perType:{...}}` |

Типы уведомлений: `JoinConfirmed|WaitlistJoined|PromotedFromWaitlist|GameCancelled|
GameChanged|Reminder24h|Reminder12h|Reminder3h|RatingsOpen|NewRating|SubscriptionChanged|
ModerationAction|ComplaintResolved|GameFull|RemovedFromGame|AttendanceMarked|
ParticipantJoined|ParticipantLeft`.

Напоминания рассылает Quartz-задача `GameReminderJob` (каждые 10 минут) участникам основного
состава; часы напоминаний задаются настройкой `notifications.reminder_hours` (по умолчанию
`24,12,3`). Уведомление за 12 часов приходит зарегистрированному игроку заранее, никогда не
дублируется и не отправляется, если игра уже началась/отменена.

Уведомление содержит `data` (JSON) для перехода к связанной сущности: для игровых событий —
`{"gameId":"..."}`; для `ParticipantJoined`/`ParticipantLeft` дополнительно
`participantUserId`, `participantName` (уведомление получает организатор игры). Клиенты
(веб и мобильный) открывают по нажатию карточку этой игры.

## Админ-панель (роли Moderator/Administrator)

| Метод | Путь | Описание |
|---|---|---|
| GET | `/api/admin/dashboard` | сводка: пользователи, игры, жалобы, подписки, тренды за 30 дней |
| GET | `/api/admin/users` | `?search=&role=&status=&page=&pageSize=`; в элементе списка есть `cityName`, `gamesPlayed`, `attendanceRate`, `noShowCount` (те же значения, что в карточке пользователя), `planCode` и `subscription` (тариф, статус, срок `currentPeriodEnd`) |
| GET | `/api/admin/users/{id}` | карточка пользователя: роли, сессии, подписка, игры, жалобы |
| PUT | `/api/admin/users/{id}/status` | `{status:Active|Suspended|Blocked, reason}` |
| PUT | `/api/admin/users/{id}/roles` | `{roles:["User","Moderator"]}` (только Administrator) |
| GET | `/api/admin/games` | все игры с фильтрами `?status=&sportId=&cityId=&search=` |
| GET | `/api/admin/games/{id}` | детали игры для модерации |
| POST | `/api/admin/games/{id}/cancel` | отмена игры модератором `{reason}` |
| GET | `/api/admin/game-templates` | все шаблоны |
| GET | `/api/admin/complaints` | `?status=&category=&page=` |
| GET | `/api/admin/complaints/{id}` | жалоба с контекстом |
| PUT | `/api/admin/complaints/{id}` | `{status,resolution:"Warning|Restriction|TemporaryBlock|PermanentBlock|GameCancelled|None",resolutionNote}` |
| GET | `/api/admin/subscriptions` | подписки пользователей `?status=&planId=&userId=&page=&pageSize=` |
| GET | `/api/admin/subscriptions/users/{userId}` | все подписки пользователя (Moderator+) |
| POST | `/api/admin/subscriptions/activate` | вручную активировать подписку `{userId,planCode,durationMonths?,reason?}` (Administrator) |
| POST | `/api/admin/subscriptions/{id}/pause` | приостановить подписку `{reason?}` (Administrator) |
| POST | `/api/admin/subscriptions/{id}/resume` | снять приостановку (Administrator) |
| POST | `/api/admin/subscriptions/{id}/confirm-payment` | подтвердить симулированную оплату и активировать подписку (Administrator) |
| POST | `/api/admin/subscriptions/{id}/reject-payment` | отклонить оплату `{reason?}`, подписка → `Cancelled` (Administrator) |
| DELETE | `/api/admin/subscriptions/{id}` | удалить подписку пользователя (Administrator) |
| GET/POST | `/api/admin/plans`, `PUT/DELETE /api/admin/plans/{id}` | CRUD тарифов |
| PUT | `/api/admin/plans/{id}/entitlements` | набор прав плана |
| GET/POST/PUT/DELETE | `/api/admin/sports{,/{id}}` | виды спорта |
| GET/POST/PUT/DELETE | `/api/admin/sports/{id}/levels{,/{levelId}}` | уровни |
| GET/POST/PUT/DELETE | `/api/admin/cities{,/{id}}` | города |
| GET/POST/PUT/DELETE | `/api/admin/venues{,/{id}}` | площадки |
| GET | `/api/admin/notifications` | журнал отправленных уведомлений |
| POST | `/api/admin/notifications/broadcast` | рассылка `{userIds?,role?,type,title,message}` |
| GET/PUT | `/api/admin/settings` | системные настройки (ключ-значение) |
| GET | `/api/admin/system/info` | окружение, строка подключения (пароль скрыт) и IP-адреса сервера/запроса; только Administrator |
| GET | `/api/admin/audit` | `?actorUserId=&entityType=&action=&page=` |
| GET | `/api/admin/stats` | `?from=&to=&groupBy=day|week` — метрики |

## Технические endpoints

| Метод | Путь | Описание |
|---|---|---|
| GET | `/health` | liveness |
| GET | `/health/ready` | проверка БД |
| GET | `/openapi/v1.json` | OpenAPI-контракт |
| GET | `/scalar` | интерактивная документация |

## Турнирные команды

Формат `Tournament` (`Game.Format`) включает поля `maxTeams`, `maxTeamSize`, `allowPlayerTeams`
и список `teams` в `GameDto`. Команды хранятся в `Game.TeamsJson` (MVP) и управляются через API:

| Метод | Путь | Описание |
|---|---|---|
| POST | `/api/games/{id}/teams` | Создать команду `{ "name": "..." }`; организатор — всегда, игрок — если `allowPlayerTeams` |
| POST | `/api/games/{id}/teams/{teamId}/join` | Вступить в команду (нужно быть участником турнира) |
| POST | `/api/games/{id}/teams/{teamId}/members` | Капитан/организатор добавляет игроков `{ "userIds": [...] }` |

Правила: число команд ≤ `maxTeams`; размер команды ≤ `maxTeamSize`; один игрок — только в одной
команде; добавлять можно только записавшихся в турнир игроков. Настройки турнира задаются при
создании/обновлении игры через `maxTeams`, `maxTeamSize`, `allowPlayerTeams`.

## Демо-данные (создаются сидером в Development)

* Администратор: `admin@groupgame.local` / `Admin123!` (роли User, Administrator). Пароль доступен
  через `/api/system/info` только в Development при явном `Demo__ExposeCredentials=true`.
* Модератор: `moderator@groupgame.local` / `Moderator123!`.
* Игроки: `player1@groupgame.local` … `player6@groupgame.local` / `Player123!` (Premium у `player1`).
* В Test демо-каталог создаётся, но перечисленные выше известные пароли ротируются при старте:
  администратор получает `Seed__AdminPassword` (и синхронизируется с ним при каждом старте), остальные демо-учётки — случайные пароли.
  В Production демо-данные не создаются.
* Справочники: Волейбол / Футбол / Баскетбол, уровни Beginner..Advanced, города Москва и
  Санкт-Петербург, по 2 площадки в каждом, тарифы Free/Premium с правами.
* 6 игр на ближайшие 10 дней (Open/Full/Completed), у одной игры непустой резерв.


## Гостевой режим и подтверждение контакта

Каталог `GET /api/games` и карточка `GET /api/games/{id}` доступны анонимно. Веб-стартовая
страница `/` для гостя — каталог с фильтрами; карточка игры открывается по `/play/games/{id}`.

`POST /api/games/{id}/join` доступен только авторизованному пользователю с подтверждённым
email **или** телефоном. Иначе — `403 CONTACT_NOT_CONFIRMED`.
Телефон подтверждает модератор/администратор: `POST /api/admin/users/{id}/confirm-phone`
(требуется заполненный `phoneNumber`; пишется аудит `admin.user.phone_confirmed`).


## Надёжность и автоматический чёрный список

`User.reliability` (0..100, по умолчанию 100) и `isBlacklisted` доступны в профиле/участниках.
При отметке посещаемости надёжность пересчитывается по истории: NoShow −10, каждые 3 Attended +10
(максимум 100); 3 NoShow подряд или надёжность < 71 → автоматическая запись в `BlacklistEntries`
(`isAutomatic=true`, владелец «Система») и запрет записи (`403 BLACKLISTED`). Снятие — через
`DELETE /api/admin/blacklist/{id}`.


## Замена по надёжности и порядок резерва

- `POST /api/games/{id}/join` при полной игре и надёжности нового игрока 100 вытесняет в резерв
  участника с самой низкой надёжностью (< 100), если он не организатор и без гостей.
- При надёжности нового игрока < 100 или отсутствии более низкого участника — запись в резерв.
- `queuePosition` резерва: надёжность по убыванию, затем `joinedAt` по возрастанию.


## Аренда площадок, оплата участия и аналитика организатора

- `Venue.rentalCost` — сумма аренды зала за игру (0 — не задана). Передаётся в `POST/PUT /api/venues`
  и возвращается в `VenueDto` (`rentalCost`). Личные площадки, как и раньше, видны только владельцу.
- `POST /api/games/{id}/attendance`: элемент `marks` принимает `paid` (по умолчанию `true`).
  `GameAttendance.IsPaid` хранит признак оплаты; `GET /api/games/{id}/attendance` возвращает `paid`.
- `GET /api/organizer/analytics?from=YYYY-MM-DD&to=YYYY-MM-DD` — аналитика только по своим играм;
  endpoint требует Premium (entitlement `CREATE_GAME`): `403 ENTITLEMENT_REQUIRED` для остальных.
  Администратор может передать `&userId=<guid>` и посмотреть аналитику любого пользователя
  (в том числе без Premium): `403 FORBIDDEN` для не-администратора, `404 NOT_FOUND` для неизвестного
  пользователя. Параметры ответа:
  `totals` (gamesCompleted, attendedPlayers, paidPlayers, unpaidPlayers, noShow, excused, revenue,
  rentalExpenses, netProfit, averageRevenuePerGame), `series` по дням и `games` по играм.
  Доход = `priceAmount × оплаченные места (Attended + IsPaid, с гостями)`; расход = `rentalCost`
  площадки за каждую завершённую игру; `netProfit = revenue − rentalExpenses`.
