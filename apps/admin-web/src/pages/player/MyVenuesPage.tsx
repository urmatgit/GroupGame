import { useState } from 'react';
import type { ChangeEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { ApiError } from '@/api/errors';
import { playerApi, referenceApi } from '@/api/endpoints';
import type { VenueDto } from '@/api/types';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { ConfirmDialog } from '@/components/ui/ConfirmDialog';
import { SelectField, TextField } from '@/components/ui/Field';
import { Modal } from '@/components/ui/Modal';
import { PageHeader } from '@/components/ui/PageHeader';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { useToast } from '@/components/ui/Toast';

interface VenueDraft {
  cityId: string;
  name: string;
  address: string;
  description: string;
  contactInfo: string;
  latitude: string;
  longitude: string;
}

const emptyDraft: VenueDraft = {
  cityId: '',
  name: '',
  address: '',
  description: '',
  contactInfo: '',
  latitude: '',
  longitude: '',
};

/** «Мои площадки»: личные залы организатора, доступные только ему при создании игр. */
export function MyVenuesPage() {
  usePageTitle(ru.player.venues.title);
  const toast = useToast();
  const queryClient = useQueryClient();

  const venuesQuery = useQuery({ queryKey: ['player', 'my-venues'], queryFn: playerApi.venues.mine });
  const citiesQuery = useQuery({ queryKey: ['reference', 'cities'], queryFn: referenceApi.cities });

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

  return (
    <>
      <PageHeader
        title={ru.player.venues.title}
        subtitle={ru.player.venues.subtitle}
        actions={
          <Button variant="primary" onClick={openCreate}>
            {ru.player.venues.create}
          </Button>
        }
      />

      {venuesQuery.isLoading ? (
        <PageSkeleton />
      ) : venuesQuery.isError ? (
        <ErrorState error={venuesQuery.error} onRetry={() => void venuesQuery.refetch()} />
      ) : venues.length === 0 ? (
        <EmptyState
          title={ru.player.venues.empty}
          text={ru.player.venues.emptyHint}
          action={
            <Button variant="primary" onClick={openCreate}>
              {ru.player.venues.create}
            </Button>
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
                {venue.description ? <p className="text-sm muted">{venue.description}</p> : null}
                <div className="venue-card__meta">
                  {venue.latitude != null && venue.longitude != null ? (
                    <span className="text-sm muted">
                      {venue.latitude.toFixed(4)}, {venue.longitude.toFixed(4)}
                    </span>
                  ) : null}
                </div>
                <div className="venue-card__actions">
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
    </>
  );
}
