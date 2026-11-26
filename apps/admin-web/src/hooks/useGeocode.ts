import { useQuery } from '@tanstack/react-query';
import { mapApi } from '@/api/endpoints';

/**
 * Геокодирование адреса через backend (`/api/map/geocode`).
 * Нужно, когда у площадки/игры есть только адрес: карта открывается по найденной точке.
 */
export function useGeocode(query: string) {
  const normalized = query.trim();
  return useQuery({
    queryKey: ['map', 'geocode', normalized],
    queryFn: () => mapApi.geocode(normalized),
    enabled: normalized.length >= 5,
    staleTime: 60 * 60 * 1000,
    retry: false,
  });
}
