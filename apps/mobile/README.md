# Group Game — мобильный клиент (Expo / React Native)

Мобильное приложение платформы групповых спортивных игр: каталог игр, запись и резерв,
создание игр и повторяющихся шаблонов, посещаемость, рейтинги, подписка, уведомления и профиль.

## Стек

* Expo SDK 58 (`expo ~58.0.26`), React Native 0.88, React 19, TypeScript strict.
* Навигация: `expo-router` 58 (file-based routes, кастомная нижняя таб-панель).
* Данные: `@tanstack/react-query` 5 + единый API-слой `src/api`.
* Токены: `expo-secure-store` (только они). Настройки: `@react-native-async-storage/async-storage`.
* Иконки: `lucide-react-native`; градиенты: `expo-linear-gradient`.
* Языки: русский (по умолчанию), английский, кыргызский (`src/i18n`).

## Запуск

```powershell
# из корня репозитория
cd apps\mobile

# 1) зависимости (npm, не pnpm). Кэш и прокси — как в AGENTS.md
npm install

# 2) адрес API (по умолчанию https://127.0.0.1:5443 / https://10.0.2.2:5443 для Android-эмулятора)
Copy-Item .env.example .env.local

# 3) dev-сервер Expo (Metro на http://127.0.0.1:8081)
npx expo start

# Android (нативный запуск, каталог android/ уже сгенерирован prebuild)
npm run android

# Web-превью (в браузере клиент открывается по HTTPS через scripts/https-proxy.mjs)
npx expo start --web
```

API работает **только по HTTPS** (`https://127.0.0.1:5443`). Dev-сертификат выпускается
`scripts\certs.ps1`; устройство/эмулятор должен доверять этому сертификату, иначе запросы
будут падать на TLS. Для физического устройства задайте в `.env.local` LAN-адрес машины с API.

Демо-доступ: `player1@groupgame.local` / `Player123!` (кнопка «Подставить демо-данные» на экране входа).

## Проверки

```powershell
npm run typecheck   # tsc --noEmit (strict)
npm test            # jest --runInBand: 10 suites, 73 теста
npm run test:ci     # jest --ci --runInBand
npm run export:web  # сборка web-бандла
```

Покрыто тестами (критичная логика, без рендера экранов):

* `src/lib/__tests__/datetime.test.ts` — часовые пояса (IANA), DST, «сегодня/завтра», деньги/длительности;
* `src/lib/__tests__/participation.test.ts` — статусы участия Main/Waitlist/Cancelled/Removed, запись, резерв, дедлайн отмены;
* `src/lib/__tests__/filters.test.ts` — построение query каталога, даты локальные→UTC, сортировки;
* `src/api/__tests__/client.test.ts` — Bearer, авто-refresh (single-flight), ProblemDetails, сеть;
* `src/lib/__tests__/validators.test.ts` — валидаторы входа/регистрации/игры/шаблона/жалобы/оценок;
* `src/lib/__tests__/attendance.test.ts`, `notifications.test.ts`, `subscription.test.ts`, `template.test.ts`;
* `src/i18n/__tests__/locales.test.ts` — паритет ключей ru/en/ky.

## Структура

```
app/                        маршруты expo-router
  _layout.tsx               QueryClient + AuthProvider + FilterProvider + Stack
  index.tsx                 Splash / редирект по сессии и онбордингу
  onboarding.tsx            онбординг (3 слайда)
  (auth)/                   login, register, forgot, reset
  (tabs)/                   Лента, Мои игры, Создать, Уведомления, Профиль
  search.tsx                поиск и фильтры (с предпросмотром результатов)
  game/[id].tsx             детали игры + запись/резерв/отмена (bottom sheets)
  game/[id]/manage.tsx      управление игрой организатором (+история изменений)
  game/[id]/participants.tsx  основные/резерв, исключение и повышение
  game/[id]/attendance.tsx  отметка посещаемости
  game/create.tsx           создание игры
  template/create.tsx       создание шаблона повторяющейся игры
  template/[id].tsx         шаблон: пауза/удаление, сгенерированные игры
  review/[id].tsx           оценки участников и отзывы об игре
  subscription.tsx          тарифы, статусы подписки, демо-платёжный симулятор
  notification-settings.tsx уведомления (push/email/по типам)
  settings.tsx              настройки, выход со всех устройств, удаление аккаунта
  help.tsx                  помощь и правила
  complaint.tsx             жалоба на игру/пользователя
  profile/                  edit, sports, reviews
src/
  api/                      client.ts (fetch+Bearer+refresh+ProblemDetails), endpoints.ts, types.ts, queryKeys.ts
  auth/AuthContext.tsx      сессия, login/register/logout/restore
  components/               ui (Button, Card, Chip, Badge, Avatar, BottomSheet, Date/Time pickers, Skeleton, states…),
                            domain (GameCard, ParticipantRow, NotificationRow, PlanCard), navigation/TabBar
  design/tokens.ts          сине-белая дизайн-система (цвета, радиусы, тени, типографика)
  hooks/                    queries.ts, mutations.ts (React Query)
  i18n/                     ru.ts (источник) + locales/{en,ky}.ts (плоские каталоги 1:1) + хук языка
  lib/                      datetime, participation, filters, validators, attendance, notifications,
                            errors, subscription, template, rating, sport
  state/FilterContext.tsx   общие фильтры каталога
  storage/preferences.ts    AsyncStorage (онбординг, город) — не токены
```

## Демо-подписка (новый флоу)

1. «Подключить» у тарифа → `POST /api/subscriptions/checkout {planCode}` создаёт подписку
   в статусе **Pending** (права не выдаются) → открывается bottom-sheet «Демо-платёжный сервис /
   GroupPay (симулятор)» с тарифом, суммой и демо-картой.
2. «Оплатить» → `POST /api/subscriptions/{id}/simulate-payment` → статус **PendingApproval**
   («Ожидает подтверждения администратора»); показывается успех оплаты.
3. Администратор подтверждает оплату в веб-панели → подписка становится **Active**, права
   начинают действовать; мобильный клиент показывает актуальный статус после обновления.

## Известные ограничения

* Проверка на живом backend не выполнена: на момент сдачи `https://127.0.0.1:5443` был недоступен;
  контракт реализован по `docs/API.md` и заданию Lead, `tsc`/`jest` зелёные offline.
* Push-уведомления не подключены (только in-app + настройки предпочтений); для продакшена нужен
  Expo Notifications/FCM/APNs и регистрация токена на сервере.
* В настройках нет отдельного экрана активных сессий (API `GET /api/auth/sessions` в слое готов);
  чёрный список организатора также не выведен в UI.
* Часть строк en/ky наследует русский текст до полного перевода (паритет ключей обеспечен тестом).
* Скриншоты/визуальная проверка на устройстве не приложены — проверялись типы и логика.
