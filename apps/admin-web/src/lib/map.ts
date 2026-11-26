/** Web Mercator-математика для лёгкой карты без внешних библиотек. */

export const TILE_SIZE = 256;
export const MAX_LATITUDE = 85.05112878;
export const DEFAULT_ZOOM = 14;
export const MIN_ZOOM = 2;
export const MAX_ZOOM = 18;

export interface LatLng {
  lat: number;
  lng: number;
}

export interface WorldPoint {
  x: number;
  y: number;
}

export interface TileRef {
  z: number;
  x: number;
  y: number;
  /** Позиция тайла относительно контейнера (px). */
  left: number;
  top: number;
}

export function clampLatitude(latitude: number): number {
  return Math.min(MAX_LATITUDE, Math.max(-MAX_LATITUDE, latitude));
}

export function clampZoom(zoom: number): number {
  return Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, Math.round(zoom)));
}

/** Нормализует долготу в диапазон [-180, 180). */
export function normalizeLongitude(longitude: number): number {
  const value = (((longitude + 180) % 360) + 360) % 360 - 180;
  return value;
}

export function lngLatToWorld(point: LatLng, zoom: number): WorldPoint {
  const scale = TILE_SIZE * 2 ** zoom;
  const lat = clampLatitude(point.lat);
  const lng = normalizeLongitude(point.lng);
  const x = ((lng + 180) / 360) * scale;
  const sin = Math.sin((lat * Math.PI) / 180);
  const y = (0.5 - Math.log((1 + sin) / (1 - sin)) / (4 * Math.PI)) * scale;
  return { x, y };
}

export function worldToLngLat(point: WorldPoint, zoom: number): LatLng {
  const scale = TILE_SIZE * 2 ** zoom;
  const lng = (point.x / scale) * 360 - 180;
  const n = Math.PI - (2 * Math.PI * point.y) / scale;
  const lat = (180 / Math.PI) * Math.atan(0.5 * (Math.exp(n) - Math.exp(-n)));
  return { lat, lng };
}

export function lngLatToTile(point: LatLng, zoom: number): { x: number; y: number } {
  const world = lngLatToWorld(point, zoom);
  const tiles = 2 ** zoom;
  return {
    x: Math.min(tiles - 1, Math.max(0, Math.floor(world.x / TILE_SIZE))),
    y: Math.min(tiles - 1, Math.max(0, Math.floor(world.y / TILE_SIZE))),
  };
}

export function tileToLngLat(x: number, y: number, zoom: number): LatLng {
  return worldToLngLat({ x: x * TILE_SIZE, y: y * TILE_SIZE }, zoom);
}

/** Список видимых тайлов вместе с их позицией относительно верхнего левого угла карты. */
export function tilesForViewport(
  center: LatLng,
  zoom: number,
  width: number,
  height: number,
): TileRef[] {
  const world = lngLatToWorld(center, zoom);
  const left = world.x - width / 2;
  const top = world.y - height / 2;
  const tiles = 2 ** zoom;
  const minX = Math.floor(left / TILE_SIZE);
  const maxX = Math.floor((left + width) / TILE_SIZE);
  const minY = Math.floor(top / TILE_SIZE);
  const maxY = Math.floor((top + height) / TILE_SIZE);

  const result: TileRef[] = [];
  for (let x = minX; x <= maxX; x += 1) {
    for (let y = minY; y <= maxY; y += 1) {
      if (x < 0 || y < 0 || x >= tiles || y >= tiles) continue;
      result.push({
        z: zoom,
        x,
        y,
        left: Math.round(x * TILE_SIZE - left),
        top: Math.round(y * TILE_SIZE - top),
      });
    }
  }
  return result;
}

/** Координата под курсором/пальцем: offset — точка внутри контейнера. */
export function pickLatLng(
  center: LatLng,
  zoom: number,
  offsetX: number,
  offsetY: number,
  width: number,
  height: number,
): LatLng {
  const world = lngLatToWorld(center, zoom);
  return worldToLngLat(
    { x: world.x - width / 2 + offsetX, y: world.y - height / 2 + offsetY },
    zoom,
  );
}

export interface Bounds {
  south: number;
  west: number;
  north: number;
  east: number;
}

export function formatCoordinates(point: LatLng): string {
  return `${point.lat.toFixed(5)}, ${point.lng.toFixed(5)}`;
}

/**
 * Собирает запрос для геокодирования: адрес + город, но без дубля города,
 * если он уже указан в адресе (Nominatim не любит «Москва, Красная площадь, Москва»).
 */
export function composeGeocodeQuery(address: string, cityName?: string | null): string {
  const value = address.trim();
  if (!value) return '';
  const city = cityName?.trim();
  if (!city) return value;
  if (value.toLocaleLowerCase('ru').includes(city.toLocaleLowerCase('ru'))) return value;
  return `${value}, ${city}`;
}
export function isValidLatLng(point: LatLng | null | undefined): point is LatLng {
  return Boolean(
    point &&
      Number.isFinite(point.lat) &&
      Number.isFinite(point.lng) &&
      point.lat >= -MAX_LATITUDE &&
      point.lat <= MAX_LATITUDE &&
      point.lng >= -180 &&
      point.lng <= 180,
  );
}
