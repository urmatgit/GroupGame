/** Ключи React Query в одном месте — чтобы инвалидация была предсказуемой. */
export const queryKeys = {
  games: {
    all: ['games'] as const,
    list: (query: Record<string, string>) => ['games', 'list', query] as const,
    detail: (id: string) => ['games', 'detail', id] as const,
    participants: (id: string) => ['games', 'detail', id, 'participants'] as const,
    history: (id: string) => ['games', 'detail', id, 'history'] as const,
    ratings: (id: string) => ['games', 'detail', id, 'ratings'] as const,
  },
  myGames: (role: string, scope: string) => ['games', 'mine', role, scope] as const,
  sports: ['sports'] as const,
  sportLevels: (sportId: string) => ['sports', sportId, 'levels'] as const,
  cities: (search: string) => ['cities', search] as const,
  venues: (cityId: string | null, search: string) => ['venues', cityId ?? 'all', search] as const,
  subscription: {
    plans: ['subscriptions', 'plans'] as const,
    me: ['subscriptions', 'me'] as const,
  },
  notifications: {
    list: (unreadOnly: boolean) => ['notifications', 'list', unreadOnly] as const,
    unreadCount: ['notifications', 'unread-count'] as const,
    preferences: ['notifications', 'preferences'] as const,
  },
  templates: {
    all: ['templates'] as const,
    detail: (id: string) => ['templates', 'detail', id] as const,
    games: (id: string) => ['templates', 'detail', id, 'games'] as const,
  },
  users: {
    me: ['users', 'me'] as const,
    detail: (id: string) => ['users', 'detail', id] as const,
    ratings: (id: string) => ['users', 'detail', id, 'ratings'] as const,
    attendanceSummary: ['users', 'me', 'attendance-summary'] as const,
    sessions: ['users', 'me', 'sessions'] as const,
  },
  blacklist: ['blacklist'] as const,
  myReports: ['my-reports'] as const,
} as const;
