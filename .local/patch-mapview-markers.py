from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")
p = root / "apps" / "admin-web" / "src" / "components" / "map" / "MapView.tsx"
raw = p.read_bytes()
bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")

# 1. props: markers + onMarkerClick
old = """export interface MapViewProps {
  center: LatLng;
  zoom?: number;
  marker?: LatLng | null;
  /** Если задан — клик по карте выбирает точку. */
  onPick?: (point: LatLng) => void;
  height?: number;
  interactive?: boolean;
  className?: string;
  ariaLabel?: string;
}"""
new = """export interface MapMarkerData {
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
}"""
assert old in text
text = text.replace(old, new, 1)

# 2. function signature
old = """export function MapView({
  center,
  zoom = 14,
  marker = null,
  onPick,
  height = 320,
  interactive = true,
  className = '',
  ariaLabel = ru.map?.map ?? 'Карта',
}: MapViewProps) {"""
new = """export function MapView({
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
}: MapViewProps) {"""
assert old in text
text = text.replace(old, new, 1)

# 3. replace single-marker math with list
old = """  const tiles = tilesForViewport(view.center, view.zoom, size.width, size.height);
  const centerWorld = lngLatToWorld(view.center, view.zoom);
  const markerWorld = marker && isValidLatLng(marker) ? lngLatToWorld(marker, view.zoom) : null;
  const markerPosition = markerWorld
    ? { left: markerWorld.x - centerWorld.x + size.width / 2, top: markerWorld.y - centerWorld.y + size.height / 2 }
    : null;
"""
new = """  const tiles = tilesForViewport(view.center, view.zoom, size.width, size.height);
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
"""
assert old in text
text = text.replace(old, new, 1)

# 4. render markers
old = """      {markerPosition ? (
        <div
          className="map__marker"
          style={{ left: markerPosition.left, top: markerPosition.top }}
          aria-hidden="true"
        >
          <span className="map__marker-pin" />
        </div>
      ) : null}
"""
new = """      {positionedMarkers.map((item) => {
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
            onClick={(event) => {
              event.stopPropagation();
              onMarkerClick(item.id, item.point);
            }}
          >
            {pin}
          </button>
        );
      })}
"""
assert old in text
text = text.replace(old, new, 1)

# 5. footer coordinates: single marker / first marker / view center
old = """          {formatCoordinates(marker ?? view.center)} · z{view.zoom}"""
new = """          {formatCoordinates(marker ?? markerList[0]?.point ?? view.center)} · z{view.zoom}"""
assert old in text
text = text.replace(old, new, 1)

p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("MapView patched")
