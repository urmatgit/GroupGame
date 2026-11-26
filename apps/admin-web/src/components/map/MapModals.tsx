import { useEffect, useState } from 'react';
import { MapPin } from 'lucide-react';
import { ru } from '@/i18n';
import { Button } from '@/components/ui/Button';
import { Modal } from '@/components/ui/Modal';
import { formatCoordinates, isValidLatLng, type LatLng } from '@/lib/map';
import { MapView } from './MapView';

/** Модальное окно «Показать площадку на карте». */
export function MapModal({
  open,
  onClose,
  title,
  subtitle,
  point,
  zoom = 15,
}: {
  open: boolean;
  onClose: () => void;
  title: string;
  subtitle?: string | null;
  point: LatLng | null;
  zoom?: number;
}) {
  return (
    <Modal
      open={open && isValidLatLng(point)}
      onClose={onClose}
      title={title}
      subtitle={subtitle ?? undefined}
      size="lg"
      footer={
        <div className="row-gap row-gap--end">
          <span className="map-modal__coords">{point ? formatCoordinates(point) : ''}</span>
          <Button variant="secondary" onClick={onClose}>
            {ru.common.close}
          </Button>
        </div>
      }
    >
      {isValidLatLng(point) ? (
        <MapView center={point} marker={point} zoom={zoom} height={380} interactive />
      ) : (
        <p className="text-sm muted">{ru.map.noCoordinates}</p>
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
  defaultCenter = { lat: 55.7558, lng: 37.6173 },
  title,
}: {
  open: boolean;
  onClose: () => void;
  onApply: (point: LatLng) => void;
  initial?: LatLng | null;
  defaultCenter?: LatLng;
  title?: string;
}) {
  const [draft, setDraft] = useState<LatLng | null>(initial ?? null);

  useEffect(() => {
    if (open) setDraft(initial ?? null);
  }, [open, initial?.lat, initial?.lng]);

  const center = draft ?? defaultCenter;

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
          <MapPin size={16} aria-hidden="true" /> {ru.map.pickHint}
        </div>
        <MapView center={center} marker={draft} zoom={14} height={380} interactive onPick={setDraft} />
      </div>
    </Modal>
  );
}
