import { useState } from 'react';
import type { ChangeEvent } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { ApiError } from '@/api/errors';
import { playerApi, referenceApi } from '@/api/endpoints';
import type { VenueDto } from '@/api/types';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Badge } from '@/components/ui/Badge';
import { Button, buttonClassName } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { ConfirmDialog } from '@/components/ui/ConfirmDialog';
import { SelectField, TextField } from '@/components/ui/Field';
import { Modal } from '@/components/ui/Modal';
import { PageHeader } from '@/components/ui/PageHeader';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { useToast } from '@/components/ui/Toast';
import { MapView } from '@/components/map/MapView';
import { MapModal, MapPickerModal } from '@/components/map/MapModals';
import { isValidLatLng, type LatLng } from '@/lib/map';
import { formatMoney } from '@/lib/format';

interface VenueDraft {
  cityId: string;
  name: string;
  address: string;
  description: string;
  contactInfo: string;
  latitude: string;
  longitude: string;
  rentalCost: string;
}

const emptyDraft: VenueDraft = {
  cityId: '',
  name: '',
  address: '',
  description: '',
  contactInfo: '',
  latitude: '',
  longitude: '',
  rentalCost: '',
};

/** «Мои площадки»: личные залы организатора, доступные только ему при создании игр. */
export function MyVenuesPage() {
  usePageTitle(ru.player.venues.title);
  const toast = useToast();
  const queryClient = useQueryClient();

  const venuesQuery = useQuery({ queryKey: ['player', 'my-venues'], queryFn: playerApi.venues.mine });
  const citiesQuery = useQuery({ queryKey: ['reference', 'cities'], queryFn: referenceApi.cities });

  // Личные залы — привилегия Premium, как и создание игр (entitlement CREATE_GAME).
  const subscriptionQuery = useQuery({
    queryKey: ['player', 'subscription'],
    queryFn: playerApi.subscriptions.me,
  });
  const hasPremium = (subscriptionQuery.data?.entitlements ?? []).some(
    (item) => item.code === 'CREATE_GAME',
  );

  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState<VenueDto | null>(null);
  const [draft, setDraft] = useState<VenueDraft>(emptyDraft);
  const [deleteTarget, setDeleteTarget] = useState<VenueDto | null>(null);

  const invalidate = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['player', 'my-venues'] }),
      queryClient.invalidateQueries({ queryKey: ['reference', 'venues'] }),
    ]);
  };

  const openCreate = () => {
    setEditing(null);
    setDraft({ ...emptyDraft, cityId: citiesQuery.data?.[0]?.id ?? '' });
    setModalOpen(true);
  };

  const openEdit = (venue: VenueDto) => {
    setEditing(venue);
    setDraft({
      cityId: venue.cityId,
      name: venue.name,
      address: venue.address,
      description: venue.description ?? '',
      contactInfo: '',
      latitude: venue.latitude != null ? String(venue.latitude) : '',
      longitude: venue.longitude != null ? String(venue.longitude) : '',
      rentalCost: venue.rentalCost != null ? String(venue.rentalCost) : '',
    });
    setModalOpen(true);
  };

  const setField =
    (key: keyof VenueDraft) =>
    (event: ChangeEvent<HTMLInputElement | HTMLSelectElement>) =>
    setDraft((current) => ({ ...current, [key]: event.target.value }));

  const payload = () => ({
    cityId: draft.cityId,
    name: draft.name.trim(),
    address: draft.address.trim(),
    description: draft.description.trim() || null,
    contactInfo: draft.contactInfo.trim() || null,
    latitude: draft.latitude.trim() === '' ? null : Number(draft.latitude),
    longitude: draft.longitude.trim() === '' ? null : Number(draft.longitude),
    rentalCost: draft.rentalCost.trim() === '' ? 0 : Number(draft.rentalCost.replace(',', '.')),
  });

  const saveMutation = useMutation({
    mutationFn: () =>
      editing
        ? playerApi.venues.update(editing.id, payload())
        : playerApi.venues.create(payload()),
    onSuccess: async () => {
      toast.success(editing ? ru.player.venues.updated : ru.player.venues.created);
      setModalOpen(false);
      await invalidate();
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  const deleteMutation = useMutation({
    mutationFn: (venueId: string) => playerApi.venues.remove(venueId),
    onSuccess: async () => {
      toast.success(ru.player.venues.deleted);
      setDeleteTarget(null);
      await invalidate();
    },
    onError: (error) => {
      const apiError = error as ApiError;
      toast.error(
        apiError.code === 'VENUE_IN_USE' ? ru.player.venues.hasFutureGames : ru.toast.error,
        apiError.message,
      );
    },
  });

  const venues = venuesQuery.data ?? [];
  const cities = citiesQuery.data ?? [];
  const canSave = Boolean(draft.cityId && draft.name.trim() && draft.address.trim());

  const [pickerOpen, setPickerOpen] = useState(false);
  const [mapVenue, setMapVenue] = useState<VenueDto | null>(null);

  const draftPoint = (): LatLng | null => {
    if (draft.latitude.trim() === '' || draft.longitude.trim() === '') return null;
    const point = { lat: Number(draft.latitude), lng: Number(draft.longitude) };
    return isValidLatLng(point) ? point : null;
  };
  const draftMapPoint = draftPoint();
  const draftCityName = cities.find((city) => city.id === draft.cityId)?.name ?? null;

  return (
    <>
      <PageHeader
        title={ru.player.venues.title}
        subtitle={ru.player.venues.subtitle}
        actions={
          hasPremium ? (
            <Button variant="primary" onClick={openCreate}>
              {ru.player.venues.create}
            </Button>
          ) : (
            <Link to="/play/subscription" className={buttonClassName({ variant: 'secondary' })}>
              {ru.player.venues.premiumRequiredCta}
            </Link>
          )
        }
      />

      {!hasPremium && !subscriptionQuery.isLoading ? (
        <Card>
          <CardHeader title={ru.player.venues.premiumRequiredTitle} />
          <CardBody>
            <p className="text-sm muted">{ru.player.venues.premiumRequiredText}</p>
            <div style={{ marginTop: 12 }}>
              <Link to="/play/subscription" className={buttonClassName({ variant: 'primary' })}>
                {ru.player.venues.premiumRequiredCta}
              </Link>
            </div>
          </CardBody>
        </Card>
      ) : null}

      {venuesQuery.isLoading ? (
        <PageSkeleton />
      ) : venuesQuery.isError ? (
        <ErrorState error={venuesQuery.error} onRetry={() => void venuesQuery.refetch()} />
      ) : venues.length === 0 ? (
        <EmptyState
          title={ru.player.venues.empty}
          text={ru.player.venues.emptyHint}
          action={
            hasPremium ? (
              <Button variant="primary" onClick={openCreate}>
                {ru.player.venues.create}
              </Button>
            ) : undefined
          }
        />
      ) : (
        <div className="venue-grid">
          {venues.map((venue) => (
            <Card key={venue.id} className="venue-card">
              <CardHeader
                title={venue.name}
                subtitle={venue.cityName ?? undefined}
                actions={<Badge tone="info">{ru.player.game.myVenue}</Badge>}
              />
              <CardBody>
                <div className="venue-card__address">{venue.address}</div>
                {(venue.rentalCost ?? 0) > 0 ? (
                  <div className="text-sm">
                    {ru.player.venues.rentalCost}: <strong>{formatMoney(venue.rentalCost ?? 0, 'RUB')}</strong>
                  </div>
                ) : null}
                {venue.description ? <p className="text-sm muted">{venue.description}</p> : null}
                <div className="venue-card__meta">
                  {venue.latitude != null && venue.longitude != null ? (
                    <span className="venue-card__coords">
                      {venue.latitude.toFixed(4)}, {venue.longitude.toFixed(4)}
                    </span>
                  ) : (
                    <span className="venue-card__coords">{ru.map.noCoordinates}</span>
                  )}
                </div>
                {venue.latitude != null && venue.longitude != null ? (
                  <div className="venue-card__map">
                    <MapView
                      center={{ lat: venue.latitude, lng: venue.longitude }}
                      marker={{ lat: venue.latitude, lng: venue.longitude }}
                      zoom={15}
                      height={150}
                      interactive={false}
                    />
                  </div>
                ) : null}
                <div className="venue-card__actions">
                  {venue.latitude != null && venue.longitude != null || venue.address ? (
                    <Button variant="ghost" size="sm" onClick={() => setMapVenue(venue)}>
                      {ru.map.showOnMap}
                    </Button>
                  ) : null}
                  <Button variant="secondary" size="sm" onClick={() => openEdit(venue)}>
                    {ru.player.venues.edit}
                  </Button>
                  <Button variant="danger-soft" size="sm" onClick={() => setDeleteTarget(venue)}>
                    {ru.player.venues.delete}
                  </Button>
                </div>
              </CardBody>
            </Card>
          ))}
        </div>
      )}

      <Modal
        open={modalOpen}
        onClose={() => setModalOpen(false)}
        title={editing ? ru.player.venues.edit : ru.player.venues.create}
        footer={
          <div className="row-gap row-gap--end">
            <Button variant="ghost" onClick={() => setModalOpen(false)}>
              {ru.common.cancel}
            </Button>
            <Button
              variant="primary"
              disabled={!canSave}
              loading={saveMutation.isPending}
              onClick={() => saveMutation.mutate()}
            >
              {ru.player.venues.save}
            </Button>
          </div>
        }
      >
        <div className="form-grid form-grid--wide">
          <SelectField
            label={ru.player.venues.city}
            value={draft.cityId}
            onChange={setField('cityId')}
            options={cities.map((city) => ({ value: city.id, label: city.name }))}
          />
          <TextField label={ru.player.venues.name} value={draft.name} onChange={setField('name')} required />
          <TextField label={ru.player.venues.address} value={draft.address} onChange={setField('address')} required />
          <TextField
            type="number"
            step="0.01"
            min={0}
            label={ru.player.venues.rentalCost}
            value={draft.rentalCost}
            onChange={setField('rentalCost')}
          />
          <TextField label={ru.player.venues.contactInfo} value={draft.contactInfo} onChange={setField('contactInfo')} />
          <TextField
            type="number"
            step="0.0001"
            label={ru.player.venues.latitude}
            value={draft.latitude}
            onChange={setField('latitude')}
          />
          <TextField
            type="number"
            step="0.0001"
            label={ru.player.venues.longitude}
            value={draft.longitude}
            onChange={setField('longitude')}
          />
        </div>
        <div className="row-gap">
          <Button variant="secondary" onClick={() => setPickerOpen(true)}>
            {ru.map.pickOnMap}
          </Button>
          {draftMapPoint ? (
            <span className="venue-card__coords">
              {ru.map.coordinates}: {draftMapPoint.lat.toFixed(5)}, {draftMapPoint.lng.toFixed(5)}
            </span>
          ) : null}
        </div>
        {draftMapPoint ? (
          <div className="game-form__map">
            <MapView center={draftMapPoint} marker={draftMapPoint} zoom={15} height={200} interactive={false} />
          </div>
        ) : null}
        <TextField label={ru.player.venues.description} value={draft.description} onChange={setField('description')} />
      </Modal>

      <ConfirmDialog
        open={Boolean(deleteTarget)}
        title={ru.player.venues.deleteConfirmTitle}
        description={ru.player.venues.deleteConfirmText}
        confirmLabel={ru.player.venues.delete}
        tone="danger"
        loading={deleteMutation.isPending}
        onConfirm={() => deleteTarget && deleteMutation.mutate(deleteTarget.id)}
        onClose={() => setDeleteTarget(null)}
      />

      <MapPickerModal
        open={pickerOpen}
        onClose={() => setPickerOpen(false)}
        initial={draftMapPoint}
        address={draft.address}
        cityName={draftCityName}
        title={ru.map.pickTitle}
        onApply={(point) => {
          setDraft((current) => ({
            ...current,
            latitude: point.lat.toFixed(6),
            longitude: point.lng.toFixed(6),
          }));
          setPickerOpen(false);
        }}
      />

      <MapModal
        open={Boolean(mapVenue)}
        onClose={() => setMapVenue(null)}
        title={mapVenue?.name ?? ru.map.showOnMap}
        subtitle={[mapVenue?.cityName, mapVenue?.address].filter(Boolean).join(', ') || null}
        point={
          mapVenue?.latitude != null && mapVenue?.longitude != null
            ? { lat: mapVenue.latitude, lng: mapVenue.longitude }
            : null
        }
        address={mapVenue?.address}
        cityName={mapVenue?.cityName}
      />
    </>
  );
}
