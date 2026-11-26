import { describe, expect, it } from 'vitest';
import {
  MAX_LATITUDE,
  clampLatitude,
  clampZoom,
  composeGeocodeQuery,
  formatCoordinates,
  isValidLatLng,
  lngLatToTile,
  lngLatToWorld,
  normalizeLongitude,
  pickLatLng,
  tileToLngLat,
  tilesForViewport,
  worldToLngLat,
} from './map';


describe('математика карты', () => {
  it('проекция Web Mercator обратима', () => {
    const point = { lat: 55.7558, lng: 37.6173 };
    for (const zoom of [2, 10, 14, 18]) {
      const world = lngLatToWorld(point, zoom);
      const restored = worldToLngLat(world, zoom);
      expect(restored.lat).toBeCloseTo(point.lat, 6);
      expect(restored.lng).toBeCloseTo(point.lng, 6);
    }
  });

  it('тайлы и координаты согласованы', () => {
    const tile = lngLatToTile({ lat: 55.7558, lng: 37.6173 }, 12);
    const topLeft = tileToLngLat(tile.x, tile.y, 12);
    // Верхний левый угол тайла всегда северо-западнее точки.
    expect(topLeft.lat).toBeGreaterThan(55.7558);
    expect(topLeft.lng).toBeLessThan(37.6173);
    expect(topLeft.lat - 55.7558).toBeLessThan(0.2);
  });

  it('ограничивает широту и нормализует долготу', () => {
    expect(clampLatitude(90)).toBe(MAX_LATITUDE);
    expect(clampLatitude(-90)).toBe(-MAX_LATITUDE);
    expect(normalizeLongitude(190)).toBe(-170);
    expect(normalizeLongitude(-190)).toBe(170);
  });

  it('ограничивает зум и проверяет координаты', () => {
    expect(clampZoom(1)).toBe(2);
    expect(clampZoom(30)).toBe(18);
    expect(isValidLatLng({ lat: 55.7, lng: 37.6 })).toBe(true);
    expect(isValidLatLng({ lat: 120, lng: 37.6 })).toBe(false);
    expect(isValidLatLng(null)).toBe(false);
  });

  it('возвращает видимые тайлы для вьюпорта', () => {
    const tiles = tilesForViewport({ lat: 55.7558, lng: 37.6173 }, 12, 640, 320);
    expect(tiles.length).toBeGreaterThan(0);
    expect(tiles.every((tile) => tile.z === 12)).toBe(true);
    expect(tiles.some((tile) => tile.left >= 0 && tile.top >= 0)).toBe(true);
    // Позиции тайлов покрывают весь вьюпорт.
    const maxRight = Math.max(...tiles.map((tile) => tile.left + 256));
    const maxBottom = Math.max(...tiles.map((tile) => tile.top + 256));
    expect(maxRight).toBeGreaterThanOrEqual(640);
    expect(maxBottom).toBeGreaterThanOrEqual(320);
  });

  it('pickLatLng возвращает центр при клике в центр карты', () => {
    const center = { lat: 55.7558, lng: 37.6173 };
    const picked = pickLatLng(center, 14, 320, 160, 640, 320);
    expect(picked.lat).toBeCloseTo(center.lat, 5);
    expect(picked.lng).toBeCloseTo(center.lng, 5);

    const rightOfCenter = pickLatLng(center, 14, 640, 160, 640, 320);
    expect(rightOfCenter.lng).toBeGreaterThan(center.lng);
  });

  it('собирает запрос геокодирования без дубля города', () => {
    expect(composeGeocodeQuery('Красная площадь, 1', 'Москва')).toBe('Красная площадь, 1, Москва');
    expect(composeGeocodeQuery('Москва, Красная площадь', 'Москва')).toBe('Москва, Красная площадь');
    expect(composeGeocodeQuery('  Красная площадь  ', null)).toBe('Красная площадь');
    expect(composeGeocodeQuery('', 'Москва')).toBe('');
  });

  it('форматирует координаты', () => {
    expect(formatCoordinates({ lat: 55.75584, lng: 37.61731 })).toBe('55.75584, 37.61731');
  });
});
