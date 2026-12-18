import {
  useInfiniteQuery,
  useQuery,
  type UseInfiniteQueryResult,
  type UseQueryResult,
} from '@tanstack/react-query';
import { useMemo } from 'react';

import {
  blacklistApi,
  catalogApi,
  complaintsApi,
  gamesApi,
  notificationsApi,
  subscriptionsApi,
  templatesApi,
  usersApi,
  type MyGamesRole,
  type MyGamesScope,
} from '@/api/endpoints';
import { queryKeys } from '@/api/queryKeys';
import type {
  AppNotificationDto,
  AttendanceSummaryDto,
  BlacklistEntryDto,
  CityDto,
  ComplaintDto,
  GameDto,
  GameAttendanceDto,
  GameHistoryEntryDto,
  GameParticipantsDto,
  GameTemplateDto,
  MySubscriptionDto,
  NotificationPreferences,
  PagedResult,
  RatingDto,
  SportDto,
  SportLevelDto,
  SubscriptionPlanDto,
  UserDto,
  VenueDto,
} from '@/api/types';
import { useAuth } from '@/auth/AuthContext';
import { buildGamesQuery, type GameFilters } from '@/lib/filters';

const DEFAULT_PAGE_SIZE = 20;

export type GamesInfiniteResult = UseInfiniteQueryResult<
  { pages: PagedResult<GameDto>[]; pageParams: number[] },
  Error
>;

/** Лента игр: серверная пагинация + фильтры. */
export function useGamesInfinite(filters: GameFilters, pageSize: number = DEFAULT_PAGE_SIZE): GamesInfiniteResult {
  return useInfiniteQuery({
    queryKey: queryKeys.games.list(buildGamesQuery(filters, 1, pageSize)),
    queryFn: ({ pageParam }) => gamesApi.list(buildGamesQuery(filters, pageParam, pageSize)),
    initialPageParam: 1,
    getNextPageParam: (lastPage) =>
      lastPage.page < lastPage.totalPages ? lastPage.page + 1 : undefined,
  });
}

export function useGamesPreview(filters: GameFilters, pageSize: number = 5): UseQueryResult<PagedResult<GameDto>, Error> {
  return useQuery({
    queryKey: queryKeys.games.list({ ...buildGamesQuery(filters, 1, pageSize), preview: 'true' }),
    queryFn: () => gamesApi.list(buildGamesQuery(filters, 1, pageSize)),
  });
}

export function useGame(id: string | undefined): UseQueryResult<GameDto, Error> {
  return useQuery({
    queryKey: queryKeys.games.detail(id ?? ''),
    queryFn: () => gamesApi.get(id ?? ''),
    enabled: Boolean(id),
  });
}

export function useGameAttendance(gameId: string | undefined): UseQueryResult<GameAttendanceDto, Error> {
  return useQuery({
    queryKey: ['game', 'attendance', gameId],
    queryFn: () => gamesApi.getAttendance(gameId!),
    enabled: Boolean(gameId),
  });
}

export function useGameParticipants(id: string | undefined): UseQueryResult<GameParticipantsDto, Error> {
  return useQuery({
    queryKey: queryKeys.games.participants(id ?? ''),
    queryFn: () => gamesApi.participants(id ?? ''),
    enabled: Boolean(id),
  });
}

export function useGameHistory(id: string | undefined): UseQueryResult<GameHistoryEntryDto[], Error> {
  return useQuery({
    queryKey: queryKeys.games.history(id ?? ''),
    queryFn: () => gamesApi.history(id ?? ''),
    enabled: Boolean(id),
  });
}

export function useGameRatings(id: string | undefined): UseQueryResult<RatingDto[], Error> {
  return useQuery({
    queryKey: queryKeys.games.ratings(id ?? ''),
    queryFn: () => gamesApi.ratings(id ?? ''),
    enabled: Boolean(id),
  });
}

export function useMyGames(
  role: MyGamesRole,
  scope: MyGamesScope,
): UseQueryResult<GameDto[], Error> {
  const { isAuthenticated } = useAuth();
  return useQuery({
    queryKey: queryKeys.myGames(role, scope),
    queryFn: () => usersApi.myGames(role, scope),
    enabled: isAuthenticated,
  });
}

export function useProfile(): UseQueryResult<UserDto, Error> {
  const { isAuthenticated, user } = useAuth();
  return useQuery({
    queryKey: queryKeys.users.me,
    queryFn: () => usersApi.me(),
    enabled: isAuthenticated,
    initialData: user ?? undefined,
    staleTime: 60_000,
  });
}

export function useUser(id: string | undefined): UseQueryResult<UserDto, Error> {
  return useQuery({
    queryKey: queryKeys.users.detail(id ?? ''),
    queryFn: () => usersApi.user(id ?? ''),
    enabled: Boolean(id),
  });
}

export function useUserRatings(id: string | undefined, page: number = 1): UseQueryResult<PagedResult<RatingDto>, Error> {
  return useQuery({
    queryKey: [...queryKeys.users.ratings(id ?? ''), page],
    queryFn: () => usersApi.userRatings(id ?? '', page, DEFAULT_PAGE_SIZE),
    enabled: Boolean(id),
  });
}

export function useAttendanceSummary(): UseQueryResult<AttendanceSummaryDto, Error> {
  const { isAuthenticated } = useAuth();
  return useQuery({
    queryKey: queryKeys.users.attendanceSummary,
    queryFn: () => usersApi.attendanceSummary(),
    enabled: isAuthenticated,
  });
}

export function useSports(): UseQueryResult<SportDto[], Error> {
  return useQuery({
    queryKey: queryKeys.sports,
    queryFn: () => catalogApi.sports(),
    staleTime: 10 * 60_000,
  });
}

export function useSportLevels(sportId: string | null | undefined): UseQueryResult<SportLevelDto[], Error> {
  return useQuery({
    queryKey: queryKeys.sportLevels(sportId ?? ''),
    queryFn: () => catalogApi.levels(sportId ?? ''),
    enabled: Boolean(sportId),
    staleTime: 10 * 60_000,
  });
}

export function useCities(search: string = ''): UseQueryResult<CityDto[], Error> {
  return useQuery({
    queryKey: queryKeys.cities(search),
    queryFn: () => catalogApi.cities(search || undefined),
    staleTime: 10 * 60_000,
  });
}

export function useVenues(cityId: string | null | undefined, search: string = ''): UseQueryResult<VenueDto[], Error> {
  return useQuery({
    queryKey: queryKeys.venues(cityId ?? null, search),
    queryFn: () => catalogApi.venues(cityId, search || undefined),
    staleTime: 5 * 60_000,
  });
}

export function usePlans(): UseQueryResult<SubscriptionPlanDto[], Error> {
  return useQuery({
    queryKey: queryKeys.subscription.plans,
    queryFn: () => subscriptionsApi.plans(),
    staleTime: 5 * 60_000,
  });
}

export function useMySubscription(): UseQueryResult<MySubscriptionDto, Error> {
  const { isAuthenticated } = useAuth();
  return useQuery({
    queryKey: queryKeys.subscription.me,
    queryFn: () => subscriptionsApi.me(),
    enabled: isAuthenticated,
    staleTime: 60_000,
  });
}

export function useTemplates(): UseQueryResult<GameTemplateDto[], Error> {
  const { isAuthenticated } = useAuth();
  return useQuery({
    queryKey: queryKeys.templates.all,
    queryFn: () => templatesApi.list(),
    enabled: isAuthenticated,
  });
}

export function useTemplate(id: string | undefined): UseQueryResult<GameTemplateDto, Error> {
  return useQuery({
    queryKey: queryKeys.templates.detail(id ?? ''),
    queryFn: () => templatesApi.get(id ?? ''),
    enabled: Boolean(id),
  });
}

export function useTemplateGames(id: string | undefined): UseQueryResult<GameDto[], Error> {
  return useQuery({
    queryKey: queryKeys.templates.games(id ?? ''),
    queryFn: () => templatesApi.games(id ?? ''),
    enabled: Boolean(id),
  });
}

export type NotificationsInfiniteResult = UseInfiniteQueryResult<
  { pages: PagedResult<AppNotificationDto>[]; pageParams: number[] },
  Error
>;

export function useNotificationsInfinite(unreadOnly: boolean): NotificationsInfiniteResult {
  const { isAuthenticated } = useAuth();
  return useInfiniteQuery({
    queryKey: queryKeys.notifications.list(unreadOnly),
    queryFn: ({ pageParam }) => notificationsApi.list(pageParam, 20, unreadOnly),
    initialPageParam: 1,
    getNextPageParam: (lastPage) =>
      lastPage.page < lastPage.totalPages ? lastPage.page + 1 : undefined,
    enabled: isAuthenticated,
  });
}

export function useUnreadNotificationsCount(): UseQueryResult<number, Error> {
  const { isAuthenticated } = useAuth();
  return useQuery({
    queryKey: queryKeys.notifications.unreadCount,
    queryFn: async () => (await notificationsApi.unreadCount()).count ?? 0,
    enabled: isAuthenticated,
    refetchInterval: 60_000,
    staleTime: 30_000,
  });
}

export function useNotificationPreferences(): UseQueryResult<NotificationPreferences, Error> {
  const { isAuthenticated } = useAuth();
  return useQuery({
    queryKey: queryKeys.notifications.preferences,
    queryFn: () => notificationsApi.preferences(),
    enabled: isAuthenticated,
  });
}

export function useBlacklist(): UseQueryResult<BlacklistEntryDto[], Error> {
  const { isAuthenticated } = useAuth();
  return useQuery({
    queryKey: queryKeys.blacklist,
    queryFn: () => blacklistApi.list(),
    enabled: isAuthenticated,
  });
}

export function useMyReports(): UseQueryResult<ComplaintDto[], Error> {
  return useQuery({
    queryKey: queryKeys.myReports,
    queryFn: () => complaintsApi.myReports(),
  });
}

/** Утилита: слить страницы infinite-запроса в плоский список. */
export function flattenPages<T>(pages: Array<{ items: T[] }> | undefined): T[] {
  if (!pages) return [];
  return pages.flatMap((page) => (Array.isArray(page.items) ? page.items : []));
}

export function useFlatGames(result: GamesInfiniteResult): GameDto[] {
  const { data } = result;
  return useMemo(() => flattenPages(data?.pages), [data]);
}

export function useFlatNotifications(result: NotificationsInfiniteResult): AppNotificationDto[] {
  const { data } = result;
  return useMemo(() => flattenPages(data?.pages), [data]);
}
