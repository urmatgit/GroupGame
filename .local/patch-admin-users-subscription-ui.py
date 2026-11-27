from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes()
    bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old, new in pairs:
        if old not in text:
            print("WARN", rel, "->", old[:70].replace("\n", " "))
            continue
        text = text.replace(old, new, 1)
        print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# ---------------- types: UserDto.subscription ----------------
patch("apps/admin-web/src/api/types.ts", [(
    """export interface UserDto {
  id: string;""",
    """export interface UserSubscriptionSummary {
  planCode: string;
  planName: string;
  status: SubscriptionStatus;
  currentPeriodEnd: string;
}

export interface UserDto {
  id: string;""",
), (
    """  noShowCount: number;
  gamesPlayed: number;
}

export interface AuthResponse {""",
    """  noShowCount: number;
  gamesPlayed: number;
  /** Активная/приостановленная подписка (для таблицы пользователей в админке). */
  subscription?: UserSubscriptionSummary | null;
}

export interface AuthResponse {""",
)])

# ---------------- endpoints normalization ----------------
patch("apps/admin-web/src/api/endpoints.ts", [(
    """function normalizeAdminUser(raw: unknown): UserDto {
  const item = asRecord(raw);
  return {
    id: toText(item.id),
    email: toText(item.email),
    firstName: toText(item.firstName),
    lastName: toText(item.lastName),
    photoUrl: toNullableText(item.photoUrl),
    cityId: toNullableText(item.cityId),
    cityName: toNullableText(item.cityName),
    accountStatus: (toText(item.accountStatus ?? item.status) || 'Active') as UserDto['accountStatus'],
    roles: asArray(item.roles) as UserDto['roles'],
    preferredLanguage: toText(item.preferredLanguage) || 'ru',
    emailConfirmed: item.emailConfirmed === true,
    createdAt: toText(item.createdAt),
    attendanceRate: toNumber(item.attendanceRate),
    noShowCount: toNumber(item.noShowCount),
    gamesPlayed: toNumber(item.gamesPlayed),
  } as UserDto;
}""",
    """function normalizeAdminUser(raw: unknown): UserDto {
  const item = asRecord(raw);
  const rawSubscription = item.subscription ? asRecord(item.subscription) : null;
  const subscription = rawSubscription
    ? {
        planCode: toText(rawSubscription.planCode),
        planName: toText(rawSubscription.planName) || toText(rawSubscription.planCode),
        status: toText(rawSubscription.status) as UserDto['subscription'] extends { status: infer T } ? T : never,
        currentPeriodEnd: toText(rawSubscription.currentPeriodEnd),
      }
    : toNullableText(item.planCode)
      ? {
          planCode: toText(item.planCode),
          planName: toText(item.planName) || toText(item.planCode),
          status: 'Active' as const,
          currentPeriodEnd: '',
        }
      : null;
  return {
    id: toText(item.id),
    email: toText(item.email),
    firstName: toText(item.firstName),
    lastName: toText(item.lastName),
    photoUrl: toNullableText(item.photoUrl),
    cityId: toNullableText(item.cityId),
    cityName: toNullableText(item.cityName),
    accountStatus: (toText(item.accountStatus ?? item.status) || 'Active') as UserDto['accountStatus'],
    roles: asArray(item.roles) as UserDto['roles'],
    preferredLanguage: toText(item.preferredLanguage) || 'ru',
    emailConfirmed: item.emailConfirmed === true,
    createdAt: toText(item.createdAt),
    attendanceRate: toNumber(item.attendanceRate),
    noShowCount: toNumber(item.noShowCount),
    gamesPlayed: toNumber(item.gamesPlayed),
    subscription,
  } as UserDto;
}""",
)])

# ---------------- UsersPage columns ----------------
patch("apps/admin-web/src/pages/UsersPage.tsx", [(
    """    {
      key: 'city',
      header: ru.pages.users.columnCity,""",
    """    {
      key: 'subscription',
      header: ru.pages.users.columnSubscription,
      sortValue: (user) => user.subscription?.planName ?? '',
      render: (user) =>
        user.subscription ? (
          <div className="stack" style={{ gap: 2 }}>
            <span>{user.subscription.planName}</span>
            <span className="text-xs muted">
              {ru.statuses.subscription[user.subscription.status]}
            </span>
          </div>
        ) : (
          <span className="muted">{ru.pages.users.noSubscription}</span>
        ),
    },
    {
      key: 'subscriptionUntil',
      header: ru.pages.users.columnSubscriptionUntil,
      sortValue: (user) => user.subscription?.currentPeriodEnd ?? '',
      render: (user) =>
        user.subscription?.currentPeriodEnd
          ? formatDate(user.subscription.currentPeriodEnd)
          : '—',
    },
    {
      key: 'city',
      header: ru.pages.users.columnCity,""",
)])

# ---------------- i18n ----------------
patch("apps/admin-web/src/i18n/ru.ts", [(
    """      columnAttendance: 'Посещаемость',
      columnCreated: 'Регистрация',""",
    """      columnAttendance: 'Посещаемость',
      columnCreated: 'Регистрация',
      columnSubscription: 'Подписка',
      columnSubscriptionUntil: 'Действует до',
      noSubscription: 'Нет подписки',""",
)])
patch("apps/admin-web/src/i18n/locales/ky.ts", [(
    "'pages.users.columnCreated': 'Каттоо',",
    "'pages.users.columnCreated': 'Каттоо',\n"
    "  'pages.users.columnSubscription': 'Жазылуу',\n"
    "  'pages.users.columnSubscriptionUntil': 'Мөөнөтү',\n"
    "  'pages.users.noSubscription': 'Жазылуу жок',",
)])
patch("apps/admin-web/src/i18n/locales/en.ts", [(
    "'pages.users.columnCreated': 'Registered',",
    "'pages.users.columnCreated': 'Registered',\n"
    "  'pages.users.columnSubscription': 'Subscription',\n"
    "  'pages.users.columnSubscriptionUntil': 'Valid until',\n"
    "  'pages.users.noSubscription': 'No subscription',",
)])

# ---------------- mock demo users ----------------
patch("apps/admin-web/src/api/mock.ts", [(
    """const users: UserDto[] = [
  makeUser(1, 'admin@groupgame.local', 'Алексей', 'Админов', ['User', 'Administrator'], 'Active', 'Москва'),
  makeUser(2, 'moderator@groupgame.local', 'Мария', 'Модераторова', ['User', 'Moderator'], 'Active', 'Санкт-Петербург'),
  makeUser(3, 'player1@groupgame.local', 'Иван', 'Петров', ['User'], 'Active', 'Москва', { attendanceRate: 0.95 }),""",
    """const inDays = (days: number) => new Date(Date.now() + days * 24 * 60 * 60 * 1000).toISOString();

const users: UserDto[] = [
  makeUser(1, 'admin@groupgame.local', 'Алексей', 'Админов', ['User', 'Administrator'], 'Active', 'Москва', {
    subscription: { planCode: 'premium', planName: 'Premium', status: 'Active', currentPeriodEnd: inDays(20) },
  }),
  makeUser(2, 'moderator@groupgame.local', 'Мария', 'Модераторова', ['User', 'Moderator'], 'Active', 'Санкт-Петербург'),
  makeUser(3, 'player1@groupgame.local', 'Иван', 'Петров', ['User'], 'Active', 'Москва', {
    attendanceRate: 0.95,
    subscription: { planCode: 'premium', planName: 'Premium', status: 'Active', currentPeriodEnd: inDays(14) },
  }),""",
), (
    """  makeUser(4, 'player2@groupgame.local', 'Анна', 'Смирнова', ['User'], 'Active', 'Санкт-Петербург', {
    attendanceRate: 0.72,
    noShowCount: 2,
  }),""",
    """  makeUser(4, 'player2@groupgame.local', 'Анна', 'Смирнова', ['User'], 'Active', 'Санкт-Петербург', {
    attendanceRate: 0.72,
    noShowCount: 2,
    subscription: { planCode: 'premium', planName: 'Premium', status: 'Suspended', currentPeriodEnd: inDays(7) },
  }),""",
)])
print("frontend patched")
