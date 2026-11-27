import { useCallback, useEffect, useRef, useState } from 'react';
import { Minus, Plus, RotateCcw } from 'lucide-react';
import { ru } from '@/i18n';
import {
  MAX_ZOOM,
  MIN_ZOOM,
  TILE_SIZE,
  clampLatitude,
  clampZoom,
  formatCoordinates,
  isValidLatLng,
  lngLatToWorld,
  pickLatLng,
  tilesForViewport,
  worldToLngLat,
  type LatLng,
} from '@/lib/map';

export interface MapMarkerData {
  id: string;
  point: LatLng;
  /** Подпись для aria-label/подсказки (например, название игры). */
  title?: string;
  /** Короткая подпись на маркере (например, время начала). */
  label?: string;
  active?: boolean;
}

export interface MapViewProps {
  center: LatLng;
  zoom?: number;
  marker?: LatLng | null;
  /** Несколько маркеров (например, все найденные игры каталога). */
  markers?: MapMarkerData[];
  /** Клик по маркеру (если задан — маркеры интерактивные). */
  onMarkerClick?: (id: string, point: LatLng) => void;
  /** Если задан — клик по карте выбирает точку. */
  onPick?: (point: LatLng) => void;
  height?: number;
  interactive?: boolean;
  className?: string;
  ariaLabel?: string;
}

/**
 * Лёгкая карта на тайлах: тянется мышью/пальцем, масштабируется кнопками и колесом.
 * Тайлы приходят с нашего API (`/api/map/tiles/{z}/{x}/{y}`), поэтому браузеру не нужен
 * прямой интернет; если тайлы недоступны — остаётся координатная сетка, но метка и выбор точки работают.
 */
export function MapView({
  center,
  zoom = 14,
  marker = null,
  markers,
  onMarkerClick,
  onPick,
  height = 320,
  interactive = true,
  className = '',
  ariaLabel = ru.map?.map ?? 'Карта',
}: MapViewProps) {
  const containerRef = useRef<HTMLDivElement>(null);
  const [view, setView] = useState<{ center: LatLng; zoom: number }>({
    center: { lat: clampLatitude(center.lat), lng: center.lng },
    zoom: clampZoom(zoom),
  });
  const [size, setSize] = useState({ width: 640, height });
  const [dragging, setDragging] = useState(false);
  const dragRef = useRef<{ x: number; y: number; moved: boolean; start: LatLng } | null>(null);

  useEffect(() => {
    setView({ center: { lat: clampLatitude(center.lat), lng: center.lng }, zoom: clampZoom(zoom) });
  }, [center.lat, center.lng, zoom]);

  useEffect(() => {
    const element = containerRef.current;
    if (!element) return;
    const measure = () => {
      const rect = element.getBoundingClientRect();
      if (rect.width > 0) setSize({ width: rect.width, height: rect.height || height });
    };
    measure();
    const observer = typeof ResizeObserver !== 'undefined' ? new ResizeObserver(measure) : null;
    observer?.observe(element);
    window.addEventListener('resize', measure);
    return () => {
      observer?.disconnect();
      window.removeEventListener('resize', measure);
    };
  }, [height]);

  const setZoom = useCallback(
    (nextZoom: number) => {
      const clamped = clampZoom(nextZoom);
      setView((current) => ({ ...current, zoom: clamped }));
    },
    [],
  );

  const handlePointerDown = (event: React.PointerEvent<HTMLDivElement>) => {
    if (!interactive) return;
    event.currentTarget.setPointerCapture?.(event.pointerId);
    dragRef.current = {
      x: event.clientX,
      y: event.clientY,
      moved: false,
      start: view.center,
    };
    setDragging(true);
  };

  const handlePointerMove = (event: React.PointerEvent<HTMLDivElement>) => {
    const drag = dragRef.current;
    if (!interactive || !drag) return;
    const dx = event.clientX - drag.x;
    const dy = event.clientY - drag.y;
    if (Math.abs(dx) + Math.abs(dy) > 4) drag.moved = true;
    const startWorld = lngLatToWorld(drag.start, view.zoom);
    const next = worldToLngLat({ x: startWorld.x - dx, y: startWorld.y - dy }, view.zoom);
    setView((current) => ({
      ...current,
      center: { lat: clampLatitude(next.lat), lng: next.lng },
    }));
  };

  const handlePointerUp = (event: React.PointerEvent<HTMLDivElement>) => {
    const drag = dragRef.current;
    dragRef.current = null;
    setDragging(false);
    if (!interactive || !onPick) return;
    if (drag?.moved) return;
    const rect = containerRef.current?.getBoundingClientRect();
    if (!rect) return;
    const offsetX = event.clientX - rect.left;
    const offsetY = event.clientY - rect.top;
    onPick(pickLatLng(view.center, view.zoom, offsetX, offsetY, rect.width, rect.height));
  };

  const handleWheel = (event: React.WheelEvent<HTMLDivElement>) => {
    if (!interactive) return;
    event.preventDefault();
    setZoom(view.zoom + (event.deltaY < 0 ? 1 : -1));
  };

  const tiles = tilesForViewport(view.center, view.zoom, size.width, size.height);
  const centerWorld = lngLatToWorld(view.center, view.zoom);
  const markerList: MapMarkerData[] =
    markers && markers.length > 0
      ? markers
      : marker && isValidLatLng(marker)
        ? [{ id: 'default', point: marker }]
        : [];
  const positionedMarkers = markerList
    .filter((item) => isValidLatLng(item.point))
    .map((item) => {
      const world = lngLatToWorld(item.point, view.zoom);
      return {
        ...item,
        left: world.x - centerWorld.x + size.width / 2,
        top: world.y - centerWorld.y + size.height / 2,
      };
    });

  return (
    <div
      ref={containerRef}
      className={`map${interactive ? ' map--interactive' : ''}${dragging ? ' map--dragging' : ''} ${className}`.trim()}
      style={{ height }}
      role="application"
      aria-label={ariaLabel}
      onPointerDown={handlePointerDown}
      onPointerMove={handlePointerMove}
      onPointerUp={handlePointerUp}
      onPointerCancel={handlePointerUp}
      onPointerLeave={() => {
        dragRef.current = null;
        setDragging(false);
      }}
      onWheel={handleWheel}
      data-testid="map-view"
    >
      <div className="map__grid" aria-hidden="true" />
      <div className="map__tiles">
        {tiles.map((tile) => (
          <img
            key={`${tile.z}/${tile.x}/${tile.y}`}
            className="map__tile"
            src={`/api/map/tiles/${tile.z}/${tile.x}/${tile.y}`}
            alt=""
            draggable={false}
            loading="lazy"
            style={{ width: TILE_SIZE, height: TILE_SIZE, left: tile.left, top: tile.top }}
            onError={(event) => {
              (event.currentTarget as HTMLImageElement).style.visibility = 'hidden';
            }}
          />
        ))}
      </div>

      {positionedMarkers.map((item) => {
        const className = `map__marker${onMarkerClick ? ' map__marker--button' : ''}${item.active ? ' map__marker--active' : ''}`;
        const pin = (
          <>
            <span className="map__marker-pin" />
            {item.label ? <span className="map__marker-label">{item.label}</span> : null}
          </>
        );
        const style = { left: item.left, top: item.top };
        if (!onMarkerClick) {
          return (
            <div key={item.id} className={className} style={style} aria-hidden="true">
              {pin}
            </div>
          );
        }
        return (
          <button
            key={item.id}
            type="button"
            className={className}
            style={style}
            title={item.title}
            aria-label={item.title ?? ru.map?.marker ?? 'Метка на карте'}
            aria-pressed={item.active ?? false}
            data-marker-id={item.id}
            onPointerDown={(event) => event.stopPropagation()}
            onPointerUp={(event) => event.stopPropagation()}
            onClick={(event) => {
              event.stopPropagation();
              onMarkerClick(item.id, item.point);
            }}
          >
            {pin}
          </button>
        );
      })}

      {interactive ? (
        <div className="map__controls">
          <button type="button" className="map__control" aria-label={ru.map?.zoomIn ?? 'Приблизить'} onClick={() => setZoom(view.zoom + 1)} disabled={view.zoom >= MAX_ZOOM}>
            <Plus size={16} aria-hidden="true" />
          </button>
          <button type="button" className="map__control" aria-label={ru.map?.zoomOut ?? 'Отдалить'} onClick={() => setZoom(view.zoom - 1)} disabled={view.zoom <= MIN_ZOOM}>
            <Minus size={16} aria-hidden="true" />
          </button>
          <button
            type="button"
            className="map__control"
            aria-label={ru.map?.resetView ?? 'Сбросить вид'}
            onClick={() => setView({ center: { lat: clampLatitude(center.lat), lng: center.lng }, zoom: clampZoom(zoom) })}
          >
            <RotateCcw size={15} aria-hidden="true" />
          </button>
        </div>
      ) : null}

      <div className="map__footer">
        <span className="map__coords">
          {formatCoordinates(marker ?? markerList[0]?.point ?? view.center)} · z{view.zoom}
        </span>
        <span className="map__attribution">{ru.map?.attribution ?? '© OpenStreetMap contributors'}</span>
      </div>
    </div>
  );
}
