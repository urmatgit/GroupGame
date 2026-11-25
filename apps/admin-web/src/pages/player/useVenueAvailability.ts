import { useQuery } from '@tanstack/react-query';
import { playerApi } from '@/api/endpoints';

/**
 * Проверка занятости зала на интервале [startUtc, startUtc + duration).
 * UI блокирует сохранение игры, если на площадке уже есть игра (сервер всё равно проверяет сам).
 */
export function useVenueAvailability(
  venueId: string | null | undefined,
  startUtc: string | null | undefined,
  durationMinutes: number,
  excludeGameId?: string,
) {
  return useQuery({
    queryKey: ['player', 'venue-availability', venueId, startUtc, durationMinutes, excludeGameId],
    queryFn: () =>
      playerApi.venues.availability(venueId as string, startUtc as string, durationMinutes, excludeGameId),
    enabled: Boolean(venueId && startUtc && durationMinutes > 0),
    staleTime: 15_000,
    retry: false,
  });
}
