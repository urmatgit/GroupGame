import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Building2, MapPin, Pencil, Plus, RefreshCw, Search, Trash2 } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi } from '@/api/endpoints';
import type {
  CityDto,
  UpsertCityRequest,
  UpsertVenueRequest,
  VenueDto,
} from '@/api/types';
import { MapView } from '@/components/map/MapView';
import { MapModal, MapPickerModal } from '@/components/map/MapModals';
import { isValidLatLng, type LatLng } from '@/lib/map';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { ConfirmDialog } from '@/components/ui/ConfirmDialog';
import { DataTable, type Column } from '@/components/ui/DataTable';
import { SelectField, TextAreaField, TextField, ToggleField } from '@/components/ui/Field';
import { Modal } from '@/components/ui/Modal';
import { PageHeader } from '@/components/ui/PageHeader';
import { TableSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { Tabs } from '@/components/ui/Tabs';
import { useToast } from '@/components/ui/Toast';
import { ru } from '@/i18n';
import { useDebouncedValue, usePageTitle, usePersistentState } from '@/hooks/useUi';

type TabId = 'cities' | 'venues';

interface CityFormState {
  id?: string;
  name: string;
  countryCode: string;
  timeZoneId: string;
  isActive: boolean;
}

interface VenueFormState {
  id?: string;
  cityId: string;
  name: string;
  address: string;
  latitude: string;
  longitude: string;
  description: string;
  isActive: boolean;
}

const EMPTY_CITY: CityFormState = {
  name: '',
  countryCode: 'RU',
  timeZoneId: 'Europe/Moscow',
  isActive: true,
};

const EMPTY_VENUE: VenueFormState = {
  cityId: '',
  name: '',
  address: '',
  latitude: '',
  longitude: '',
  description: '',
  isActive: true,
};

export function GeographyPage() {
  usePageTitle(ru.pages.geography.title);
  const toast = useToast();
  const queryClient = useQueryClient();

  const [tab, setTab] = usePersistentState<TabId>('admin.geography.tab', 'cities');
  const [searchInput, setSearchInput] = usePersistentState('admin.geography.search', '');
  const debouncedSearch = useDebouncedValue(searchInput, 350);
  const [cityFilter, setCityFilter] = usePersistentState('admin.geography.cityId', '');

  const [cityModalOpen, setCityModalOpen] = useState(false);
  const [cityForm, setCityForm] = useState<CityFormState>(EMPTY_CITY);
  const [cityError, setCityError] = useState<string | null>(null);
  const [deleteCity, setDeleteCity] = useState<CityDto | null>(null);

  const [venueModalOpen, setVenueModalOpen] = useState(false);
  const [venueForm, setVenueForm] = useState<VenueFormState>(EMPTY_VENUE);
  const [venueError, setVenueError] = useState<string | null>(null);
  const [deleteVenue, setDeleteVenue] = useState<VenueDto | null>(null);
  const [venueMapOpen, setVenueMapOpen] = useState(false);
  const [venueMapTarget, setVenueMapTarget] = useState<VenueDto | null>(null);
  const [venuePickerOpen, setVenuePickerOpen] = useState(false);

  const citiesQuery = useQuery({ queryKey: ['admin', 'cities'], queryFn: adminApi.cities.list });
  const venuesQuery = useQuery({
    queryKey: ['admin', 'venues', { cityFilter, search: debouncedSearch }],
    queryFn: () =>
      adminApi.venues.list({
        cityId: cityFilter || undefined,
        search: debouncedSearch || undefined,
      }),
    enabled: tab === 'venues',
  });

  const invalidateCities = () =>
    queryClient.invalidateQueries({ queryKey: ['admin', 'cities'] });
  const invalidateVenues = () =>
    queryClient.invalidateQueries({ queryKey: ['admin', 'venues'] });

  const saveCityMutation = useMutation({
    mutationFn: (form: CityFormState) => {
      const body: UpsertCityRequest = {
        name: form.name.trim(),
        countryCode: form.countryCode.trim().toUpperCase(),
        timeZoneId: form.timeZoneId.trim(),
        isActive: form.isActive,
      };
      return form.id ? adminApi.cities.update(form.id, body) : adminApi.cities.create(body);
    },
    onSuccess: async (_result, form) => {
      toast.success(form.id ? ru.pages.geography.cityUpdated : ru.pages.geography.cityCreated);
      setCityModalOpen(false);
      await Promise.all([invalidateCities(), invalidateVenues()]);
    },
    onError: (error) => setCityError(getErrorMessage(error, ru.errors.unknown)),
  });

  const deleteCityMutation = useMutation({
    mutationFn: (id: string) => adminApi.cities.remove(id),
    onSuccess: async () => {
      toast.success(ru.pages.geography.cityDeleted);
      setDeleteCity(null);
      await Promise.all([invalidateCities(), invalidateVenues()]);
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const saveVenueMutation = useMutation({
    mutationFn: (form: VenueFormState) => {
      const body: UpsertVenueRequest = {
        cityId: form.cityId,
        name: form.name.trim(),
        address: form.address.trim(),
        latitude: form.latitude.trim() === '' ? null : Number(form.latitude),
        longitude: form.longitude.trim() === '' ? null : Number(form.longitude),
        description: form.description.trim() || null,
        isActive: form.isActive,
      };
      return form.id ? adminApi.venues.update(form.id, body) : adminApi.venues.create(body);
    },
    onSuccess: async (_result, form) => {
      toast.success(form.id ? ru.pages.geography.venueUpdated : ru.pages.geography.venueCreated);
      setVenueModalOpen(false);
      await Promise.all([invalidateVenues(), invalidateCities()]);
    },
    onError: (error) => setVenueError(getErrorMessage(error, ru.errors.unknown)),
  });

  const deleteVenueMutation = useMutation({
    mutationFn: (id: string) => adminApi.venues.remove(id),
    onSuccess: async () => {
      toast.success(ru.pages.geography.venueDeleted);
      setDeleteVenue(null);
      await Promise.all([invalidateVenues(), invalidateCities()]);
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const openCreateCity = () => {
    setCityForm(EMPTY_CITY);
    setCityError(null);
    setCityModalOpen(true);
  };

  const openEditCity = (city: CityDto) => {
    setCityForm({
      id: city.id,
      name: city.name,
      countryCode: city.countryCode,
      timeZoneId: city.timeZoneId,
      isActive: city.isActive,
    });
    setCityError(null);
    setCityModalOpen(true);
  };

  const openCreateVenue = () => {
    setVenueForm({ ...EMPTY_VENUE, cityId: cityFilter || (citiesQuery.data?.[0]?.id ?? '') });
    setVenueError(null);
    setVenueModalOpen(true);
  };

  const openEditVenue = (venue: VenueDto) => {
    setVenueForm({
      id: venue.id,
      cityId: venue.cityId,
      name: venue.name,
      address: venue.address,
      latitude: venue.latitude === null ? '' : String(venue.latitude),
      longitude: venue.longitude === null ? '' : String(venue.longitude),
      description: venue.description ?? '',
      isActive: venue.isActive,
    });
    setVenueError(null);
    setVenueModalOpen(true);
  };

  const venueFormPoint = (): LatLng | null => {
    if (venueForm.latitude.trim() === '' || venueForm.longitude.trim() === '') return null;
    const point = { lat: Number(venueForm.latitude), lng: Number(venueForm.longitude) };
    return isValidLatLng(point) ? point : null;
  };
  const venueFormMapPoint = venueFormPoint();
  const venueFormCityName = (citiesQuery.data ?? []).find((city) => city.id === venueForm.cityId)?.name ?? null;

  const submitCity = () => {
    if (!cityForm.name.trim()) {
      setCityError(ru.pages.geography.cityName);
      return;
    }
    if (!cityForm.timeZoneId.trim()) {
      setCityError(ru.pages.geography.cityTimezone);
      return;
    }
    saveCityMutation.mutate(cityForm);
  };

  const submitVenue = () => {
    if (!venueForm.cityId) {
      setVenueError(ru.pages.geography.venueCity);
      return;
    }
    if (!venueForm.name.trim()) {
      setVenueError(ru.pages.geography.venueName);
      return;
    }
    if (!venueForm.address.trim()) {
      setVenueError(ru.pages.geography.venueAddress);
      return;
    }
    saveVenueMutation.mutate(venueForm);
  };

  const cityColumns: Column<CityDto>[] = [
    {
      key: 'city',
      header: ru.pages.geography.columnCity,
      sortValue: (city) => city.name,
      render: (city) => (
        <div>
          <div className="table__cell-main">{city.name}</div>
          <div className="table__cell-sub">{city.timeZoneId}</div>
        </div>
      ),
    },
    {
      key: 'country',
      header: ru.pages.geography.columnCountry,
      sortValue: (city) => city.countryCode,
      render: (city) => city.countryCode,
    },
    {
      key: 'timezone',
      header: ru.pages.geography.columnTimezone,
      render: (city) => <span className="mono text-sm">{city.timeZoneId}</span>,
    },
    {
      key: 'venues',
      header: ru.pages.geography.columnVenues,
      sortValue: (city) => city.venuesCount ?? 0,
      align: 'right',
      render: (city) => city.venuesCount ?? 0,
    },
    {
      key: 'active',
      header: ru.common.status,
      sortValue: (city) => (city.isActive ? 1 : 0),
      render: (city) => (
        <Badge tone={city.isActive ? 'success' : 'neutral'} dot>
          {city.isActive ? ru.common.active : ru.common.inactive}
        </Badge>
      ),
    },
    {
      key: 'actions',
      header: '',
      align: 'right',
      render: (city) => (
        <div className="row" style={{ justifyContent: 'flex-end', gap: 4, flexWrap: 'nowrap' }}>
          <Button
            size="sm"
            variant="ghost"
            icon={<Pencil size={14} />}
            onClick={() => openEditCity(city)}
            aria-label={`${ru.common.edit}: ${city.name}`}
          />
          <Button
            size="sm"
            variant="ghost"
            icon={<Trash2 size={14} />}
            onClick={() => setDeleteCity(city)}
            aria-label={`${ru.common.delete}: ${city.name}`}
          />
        </div>
      ),
    },
  ];

  const venueColumns: Column<VenueDto>[] = [
    {
      key: 'venue',
      header: ru.pages.geography.columnName,
      sortValue: (venue) => venue.name,
      render: (venue) => (
        <div>
          <div className="table__cell-main">{venue.name}</div>
          <div className="table__cell-sub">{venue.cityName ?? ''}</div>
        </div>
      ),
    },
    {
      key: 'address',
      header: ru.pages.geography.columnAddress,
      sortValue: (venue) => venue.address,
      render: (venue) => venue.address,
    },
    {
      key: 'coordinates',
      header: ru.pages.geography.columnCoordinates,
      render: (venue) =>
        venue.latitude !== null && venue.longitude !== null ? (
          <div className="row-gap" style={{ gap: 6 }}>
            <span className="mono text-sm">
              {venue.latitude.toFixed(4)}, {venue.longitude.toFixed(4)}
            </span>
            <Button
              size="sm"
              variant="ghost"
              icon={<MapPin size={14} />}
              aria-label={`${ru.map.showOnMap}: ${venue.name}`}
              onClick={() => {
                setVenueMapTarget(venue);
                setVenueMapOpen(true);
              }}
            />
          </div>
        ) : (
          <div className="row-gap" style={{ gap: 6 }}>
            <span className="muted">—</span>
            {venue.address ? (
              <Button
                size="sm"
                variant="ghost"
                icon={<MapPin size={14} />}
                aria-label={`${ru.map.showOnMap}: ${venue.name}`}
                onClick={() => {
                  setVenueMapTarget(venue);
                  setVenueMapOpen(true);
                }}
              />
            ) : null}
          </div>
        ),
    },
    {
      key: 'active',
      header: ru.common.status,
      sortValue: (venue) => (venue.isActive ? 1 : 0),
      render: (venue) => (
        <Badge tone={venue.isActive ? 'success' : 'neutral'} dot>
          {venue.isActive ? ru.common.active : ru.common.inactive}
        </Badge>
      ),
    },
    {
      key: 'actions',
      header: '',
      align: 'right',
      render: (venue) => (
        <div className="row" style={{ justifyContent: 'flex-end', gap: 4, flexWrap: 'nowrap' }}>
          <Button
            size="sm"
            variant="ghost"
            icon={<Pencil size={14} />}
            onClick={() => openEditVenue(venue)}
            aria-label={`${ru.common.edit}: ${venue.name}`}
          />
          <Button
            size="sm"
            variant="ghost"
            icon={<Trash2 size={14} />}
            onClick={() => setDeleteVenue(venue)}
            aria-label={`${ru.common.delete}: ${venue.name}`}
          />
        </div>
      ),
    },
  ];

  const cityOptions = (citiesQuery.data ?? []).map((city) => ({ value: city.id, label: city.name }));

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.geography.title}
        subtitle={ru.pages.geography.subtitle}
        actions={
          <>
            <Button
              variant="secondary"
              icon={<RefreshCw size={16} />}
              onClick={() => (tab === 'cities' ? void citiesQuery.refetch() : void venuesQuery.refetch())}
              loading={tab === 'cities' ? citiesQuery.isFetching : venuesQuery.isFetching}
            >
              {ru.common.refresh}
            </Button>
            {tab === 'cities' ? (
              <Button variant="primary" icon={<Plus size={16} />} onClick={openCreateCity}>
                {ru.pages.geography.addCity}
              </Button>
            ) : (
              <Button variant="primary" icon={<Plus size={16} />} onClick={openCreateVenue}>
                {ru.pages.geography.addVenue}
              </Button>
            )}
          </>
        }
      />

      <Tabs
        label={ru.pages.geography.title}
        value={tab}
        onChange={(value) => setTab(value as TabId)}
        items={[
          { id: 'cities', label: ru.pages.geography.tabCities, count: citiesQuery.data?.length },
          { id: 'venues', label: ru.pages.geography.tabVenues, count: venuesQuery.data?.length },
        ]}
      />

      {tab === 'cities' ? (
        <Card>
          <CardHeader
            title={ru.pages.geography.citiesTitle}
            subtitle={citiesQuery.data ? `${ru.common.total}: ${citiesQuery.data.length}` : ru.common.loading}
          />
          <CardBody flush>
            {citiesQuery.isLoading ? (
              <TableSkeleton rows={5} columns={5} />
            ) : citiesQuery.error ? (
              <ErrorState
                error={citiesQuery.error}
                title={ru.pages.geography.loadError}
                onRetry={() => citiesQuery.refetch()}
              />
            ) : (citiesQuery.data ?? []).length === 0 ? (
              <EmptyState
                icon={<Building2 size={24} />}
                title={ru.pages.geography.noCities}
                text={ru.common.emptyText}
                action={
                  <Button variant="primary" icon={<Plus size={16} />} onClick={openCreateCity}>
                    {ru.pages.geography.addCity}
                  </Button>
                }
              />
            ) : (
              <DataTable
                columns={cityColumns}
                rows={citiesQuery.data ?? []}
                rowKey={(city) => city.id}
                caption={ru.pages.geography.citiesTitle}
              />
            )}
          </CardBody>
        </Card>
      ) : (
        <>
          <div className="filters">
            <div className="field filters__field filters__field--wide">
              <label className="field__label" htmlFor="venues-search">
                {ru.common.search}
              </label>
              <div style={{ position: 'relative' }}>
                <Search
                  size={17}
                  aria-hidden="true"
                  style={{
                    position: 'absolute',
                    left: 12,
                    top: '50%',
                    transform: 'translateY(-50%)',
                    color: 'var(--muted-light)',
                  }}
                />
                <input
                  id="venues-search"
                  className="input"
                  style={{ paddingLeft: 38 }}
                  value={searchInput}
                  onChange={(event) => setSearchInput(event.target.value)}
                  placeholder={ru.pages.geography.searchVenues}
                />
              </div>
            </div>
            <SelectField
              className="filters__field"
              label={ru.pages.geography.filterCity}
              value={cityFilter}
              onChange={(event) => setCityFilter(event.target.value)}
              options={cityOptions}
              placeholder={ru.common.all}
            />
            <div className="filters__actions">
              <Button
                variant="ghost"
                onClick={() => {
                  setSearchInput('');
                  setCityFilter('');
                }}
                disabled={!searchInput && !cityFilter}
              >
                {ru.common.resetFilters}
              </Button>
            </div>
          </div>

          <Card>
            <CardHeader
              title={ru.pages.geography.venuesTitle}
              subtitle={
                venuesQuery.data ? `${ru.common.total}: ${venuesQuery.data.length}` : ru.common.loading
              }
            />
            <CardBody flush>
              {venuesQuery.isLoading ? (
                <TableSkeleton rows={5} columns={5} />
              ) : venuesQuery.error ? (
                <ErrorState
                  error={venuesQuery.error}
                  title={ru.pages.geography.loadError}
                  onRetry={() => venuesQuery.refetch()}
                />
              ) : (venuesQuery.data ?? []).length === 0 ? (
                <EmptyState
                  icon={<MapPin size={24} />}
                  title={ru.pages.geography.noVenues}
                  text={ru.common.emptyText}
                  action={
                    <Button variant="primary" icon={<Plus size={16} />} onClick={openCreateVenue}>
                      {ru.pages.geography.addVenue}
                    </Button>
                  }
                />
              ) : (
                <DataTable
                  columns={venueColumns}
                  rows={venuesQuery.data ?? []}
                  rowKey={(venue) => venue.id}
                  caption={ru.pages.geography.venuesTitle}
                />
              )}
            </CardBody>
          </Card>
        </>
      )}

      <Modal
        open={cityModalOpen}
        onClose={() => setCityModalOpen(false)}
        title={cityForm.id ? ru.pages.geography.editCity : ru.pages.geography.addCity}
        footer={
          <>
            <Button variant="secondary" onClick={() => setCityModalOpen(false)} disabled={saveCityMutation.isPending}>
              {ru.common.cancel}
            </Button>
            <Button variant="primary" onClick={submitCity} loading={saveCityMutation.isPending}>
              {ru.common.save}
            </Button>
          </>
        }
      >
        <div className="stack">
          {cityError ? <div className="alert alert--danger">{cityError}</div> : null}
          <TextField
            label={ru.pages.geography.cityName}
            value={cityForm.name}
            onChange={(event) => setCityForm((form) => ({ ...form, name: event.target.value }))}
            required
          />
          <TextField
            label={ru.pages.geography.cityCountry}
            value={cityForm.countryCode}
            maxLength={2}
            onChange={(event) => setCityForm((form) => ({ ...form, countryCode: event.target.value }))}
            hint="ISO 3166-1 alpha-2: RU, KZ, BY"
          />
          <TextField
            label={ru.pages.geography.cityTimezone}
            value={cityForm.timeZoneId}
            onChange={(event) => setCityForm((form) => ({ ...form, timeZoneId: event.target.value }))}
            hint="Europe/Moscow, Asia/Almaty"
          />
          <ToggleField
            label={ru.common.active}
            checked={cityForm.isActive}
            onChange={(checked) => setCityForm((form) => ({ ...form, isActive: checked }))}
          />
        </div>
      </Modal>

      <Modal
        open={venueModalOpen}
        onClose={() => setVenueModalOpen(false)}
        title={venueForm.id ? ru.pages.geography.editVenue : ru.pages.geography.addVenue}
        size="lg"
        footer={
          <>
            <Button variant="secondary" onClick={() => setVenueModalOpen(false)} disabled={saveVenueMutation.isPending}>
              {ru.common.cancel}
            </Button>
            <Button variant="primary" onClick={submitVenue} loading={saveVenueMutation.isPending}>
              {ru.common.save}
            </Button>
          </>
        }
      >
        <div className="stack">
          {venueError ? <div className="alert alert--danger">{venueError}</div> : null}
          <div className="form-grid">
            <SelectField
              label={ru.pages.geography.venueCity}
              value={venueForm.cityId}
              onChange={(event) => setVenueForm((form) => ({ ...form, cityId: event.target.value }))}
              options={cityOptions}
              placeholder={ru.common.select}
              required
            />
            <TextField
              label={ru.pages.geography.venueName}
              value={venueForm.name}
              onChange={(event) => setVenueForm((form) => ({ ...form, name: event.target.value }))}
              required
            />
            <TextField
              className="form-grid--full"
              label={ru.pages.geography.venueAddress}
              value={venueForm.address}
              onChange={(event) => setVenueForm((form) => ({ ...form, address: event.target.value }))}
              required
            />
            <TextField
              label={ru.pages.geography.venueLatitude}
              type="number"
              step="0.0001"
              value={venueForm.latitude}
              onChange={(event) => setVenueForm((form) => ({ ...form, latitude: event.target.value }))}
            />
            <TextField
              label={ru.pages.geography.venueLongitude}
              type="number"
              step="0.0001"
              value={venueForm.longitude}
              onChange={(event) => setVenueForm((form) => ({ ...form, longitude: event.target.value }))}
            />
            <div className="form-grid--full row-gap">
              <Button variant="secondary" onClick={() => setVenuePickerOpen(true)}>
                {ru.map.pickOnMap}
              </Button>
              {venueFormMapPoint ? (
                <span className="venue-card__coords">
                  {ru.map.coordinates}: {venueFormMapPoint.lat.toFixed(5)}, {venueFormMapPoint.lng.toFixed(5)}
                </span>
              ) : null}
            </div>
            {venueFormMapPoint ? (
              <div className="form-grid--full game-form__map">
                <MapView center={venueFormMapPoint} marker={venueFormMapPoint} zoom={15} height={200} interactive={false} />
              </div>
            ) : null}
            <TextAreaField
              className="form-grid--full"
              label={ru.pages.geography.venueDescription}
              value={venueForm.description}
              onChange={(event) => setVenueForm((form) => ({ ...form, description: event.target.value }))}
            />
            <div style={{ display: 'flex', alignItems: 'flex-end' }}>
              <ToggleField
                label={ru.common.active}
                checked={venueForm.isActive}
                onChange={(checked) => setVenueForm((form) => ({ ...form, isActive: checked }))}
              />
            </div>
          </div>
        </div>
      </Modal>

      <MapPickerModal
        open={venuePickerOpen}
        onClose={() => setVenuePickerOpen(false)}
        initial={venueFormMapPoint}
        address={venueForm.address}
        cityName={venueFormCityName}
        title={ru.map.pickTitle}
        onApply={(point) => {
          setVenueForm((form) => ({ ...form, latitude: point.lat.toFixed(6), longitude: point.lng.toFixed(6) }));
          setVenuePickerOpen(false);
        }}
      />

      <MapModal
        open={venueMapOpen}
        onClose={() => setVenueMapOpen(false)}
        title={venueMapTarget?.name ?? ru.map.showOnMap}
        address={venueMapTarget?.address}
        cityName={venueMapTarget?.cityName}
        point={
          venueMapTarget?.latitude != null && venueMapTarget?.longitude != null
            ? { lat: venueMapTarget.latitude, lng: venueMapTarget.longitude }
            : null
        }
      />

      <ConfirmDialog
        open={Boolean(deleteCity)}
        title={ru.pages.geography.deleteCityTitle}
        description={ru.pages.geography.deleteCityText}
        confirmLabel={ru.common.delete}
        loading={deleteCityMutation.isPending}
        onConfirm={() => deleteCity && deleteCityMutation.mutate(deleteCity.id)}
        onClose={() => setDeleteCity(null)}
      />

      <ConfirmDialog
        open={Boolean(deleteVenue)}
        title={ru.pages.geography.deleteVenueTitle}
        description={ru.pages.geography.deleteVenueText}
        confirmLabel={ru.common.delete}
        loading={deleteVenueMutation.isPending}
        onConfirm={() => deleteVenue && deleteVenueMutation.mutate(deleteVenue.id)}
        onClose={() => setDeleteVenue(null)}
      />
    </div>
  );
}
