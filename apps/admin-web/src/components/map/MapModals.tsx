import { useEffect, useMemo, useState } from 'react';
import { MapPin } from 'lucide-react';
import { ru } from '@/i18n';
import { Button } from '@/components/ui/Button';
import { Modal } from '@/components/ui/Modal';
import { useGeocode } from '@/hooks/useGeocode';
import { composeGeocodeQuery, formatCoordinates, isValidLatLng, type LatLng } from '@/lib/map';
import { MapView } from './MapView';

/** Модальное окно «Показать площадку на карте». Если координат нет — точка ищется по адресу. */
export function MapModal({
  open,
  onClose,
  title,
  subtitle,
  point,
  address,
  cityName,
  zoom = 15,
}: {
  open: boolean;
  onClose: () => void;
  title: string;
  subtitle?: string | null;
  point: LatLng | null;
  /** Адрес, по которому нужно найти точку, если координаты не заданы. */
  address?: string | null;
  /** Город для уточнения адреса при геокодировании. */
  cityName?: string | null;
  zoom?: number;
}) {
  const searchQuery = isValidLatLng(point) ? '' : composeGeocodeQuery(address ?? '', cityName);
  const geocode = useGeocode(searchQuery);
  const resolved = useMemo<LatLng | null>(() => {
    if (isValidLatLng(point)) return point;
    const first = geocode.data?.items?.[0];
    return first ? { lat: first.lat, lng: first.lng } : null;
  }, [point, geocode.data]);

  const loading = Boolean(searchQuery) && geocode.isLoading;

  return (
    <Modal
      open={open}
      onClose={onClose}
      title={title}
      subtitle={subtitle ?? undefined}
      size="lg"
      footer={
        <div className="row-gap row-gap--end">
          <span className="map-modal__coords">{resolved ? formatCoordinates(resolved) : ''}</span>
          <Button variant="secondary" onClick={onClose}>
            {ru.common.close}
          </Button>
        </div>
      }
    >
      {loading ? (
        <p className="text-sm muted map-modal__searching">{ru.map.searchingAddress}</p>
      ) : resolved ? (
        <MapView center={resolved} marker={resolved} zoom={zoom} height={380} interactive />
      ) : (
        <p className="text-sm muted">{ru.map.addressNotFound}</p>
      )}
    </Modal>
  );
}

/** Выбор координат площадки кликом по карте (для форм создания/редактирования). */
export function MapPickerModal({
  open,
  onClose,
  onApply,
  initial,
  address,
  cityName,
  defaultCenter = { lat: 55.7558, lng: 37.6173 },
  title,
}: {
  open: boolean;
  onClose: () => void;
  onApply: (point: LatLng) => void;
  initial?: LatLng | null;
  /** Если координат ещё нет — сразу показываем на карте точку по адресу. */
  address?: string | null;
  cityName?: string | null;
  defaultCenter?: LatLng;
  title?: string;
}) {
  const [draft, setDraft] = useState<LatLng | null>(initial ?? null);

  const searchQuery = useMemo(() => (initial ? '' : composeGeocodeQuery(address ?? '', cityName)), [initial, address, cityName]);

  const geocode = useGeocode(searchQuery);

  useEffect(() => {
    if (open) setDraft(initial ?? null);
  }, [open, initial?.lat, initial?.lng]);

  // По адресу нашли точку — сразу ставим метку и центрируем карту (если пользователь ещё не кликнул).
  useEffect(() => {
    if (!open || initial) return;
    const first = geocode.data?.items?.[0];
    if (!first) return;
    setDraft((current) => current ?? { lat: first.lat, lng: first.lng });
  }, [open, initial, geocode.data]);

  const center = draft ?? defaultCenter;
  const loading = Boolean(searchQuery) && geocode.isLoading;

  return (
    <Modal
      open={open}
      onClose={onClose}
      title={title ?? ru.map.pickTitle}
      subtitle={ru.map.pickHint}
      size="lg"
      footer={
        <div className="row-gap row-gap--end">
          <span className="map-modal__coords">{draft ? formatCoordinates(draft) : ru.map.noCoordinates}</span>
          <Button variant="ghost" onClick={onClose}>
            {ru.common.cancel}
          </Button>
          <Button
            variant="primary"
            disabled={!draft}
            onClick={() => {
              if (draft) onApply(draft);
            }}
          >
            {ru.map.apply}
          </Button>
        </div>
      }
    >
      <div className="map-picker">
        <div className="map-picker__hint">
          <MapPin size={16} aria-hidden="true" />
          {loading ? ru.map.searchingAddress : ru.map.pickHint}
        </div>
        <MapView center={center} marker={draft} zoom={14} height={380} interactive onPick={setDraft} />
      </div>
    </Modal>
  );
}
