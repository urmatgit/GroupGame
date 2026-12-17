import { useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { playerApi, referenceApi } from '@/api/endpoints';
import { useAuth } from '@/auth/AuthContext';
import { usePageTitle, useDebouncedValue } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Button } from '@/components/ui/Button';
import { Card, CardBody } from '@/components/ui/Card';
import { CheckboxField, SelectField, TextField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { Tabs } from '@/components/ui/Tabs';
import { MapView } from '@/components/map/MapView';
import { GameTile } from './GameTile';

const PAGE_SIZE = 9;

/** Каталог игр: поиск и фильтры выполняются на сервере (ТЗ §9). */
export function CatalogPage() {
  usePageTitle(ru.player.catalog.title);
  const { user } = useAuth();
  const [params, setParams] = useSearchParams();

  const [searchInput, setSearchInput] = useState(params.get('search') ?? '');
  const search = useDebouncedValue(searchInput, 400);

  const page = Number(params.get('page') ?? 1) || 1;
  const sportId = params.get('sportId') ?? '';
  const format = params.get('format') ?? '';
  // По умолчанию показываем игры города из профиля пользователя (если город не выбран в фильтре).
  const cityId = params.has('cityId') ? params.get('cityId') ?? '' : user?.cityId ?? '';
  const dateFrom = params.get('dateFrom') ?? '';
  const dateTo = params.get('dateTo') ?? '';
  const freeOnly = params.get('freeOnly') === 'true';
  const sort = (params.get('sort') ?? 'startAt') as 'startAt' | 'createdAt' | 'popularity';

  // Две вкладки каталога: список (по умолчанию) и карта площадок с найденными играми.
  const view = params.get('view') === 'map' ? 'map' : 'list';
  const [selectedGameId, setSelectedGameId] = useState<string | null>(null);

  const updateParam = (key: string, value: string | null) => {
    const next = new URLSearchParams(params);
    if (value === null || value === '') next.delete(key);
    else next.set(key, value);
    if (key !== 'page') next.delete('page');
    setParams(next, { replace: true });
  };

  const query = useMemo(
    () => ({
      page,
      pageSize: PAGE_SIZE,
      search: search.trim() || undefined,
      sportId: sportId || undefined,
      format: (format || undefined) as 'Game' | 'Training' | 'Leisure' | 'Meetup' | undefined,
      cityId: cityId || undefined,
      dateFrom: dateFrom || undefined,
      dateTo: dateTo || undefined,
      freeOnly: freeOnly || undefined,
      sort,
    }),
    [page, search, sportId, format, cityId, dateFrom, dateTo, freeOnly, sort],
  );

  const gamesQuery = useQuery({
    queryKey: ['player', 'catalog', query],
    queryFn: () => playerApi.catalog(query),
  });

  // Для карты забираем максимум найденных игр одним запросом (pageSize ≤ 100 по контракту API).
  const mapQuery = useQuery({
    queryKey: ['player', 'catalog', 'map', { ...query, page: 1, pageSize: 100 }],
    queryFn: () => playerApi.catalog({ ...query, page: 1, pageSize: 100 }),
    enabled: view === 'map',
  });

  const sportsQuery = useQuery({ queryKey: ['reference', 'sports'], queryFn: referenceApi.sports });
  const citiesQuery = useQuery({ queryKey: ['reference', 'cities'], queryFn: referenceApi.cities });

  const sportOptions = [
    { value: '', label: ru.player.common.allSports },
    ...(sportsQuery.data ?? []).map((sport) => ({ value: sport.id, label: sport.name })),
  ];
  const cityOptions = [
    { value: '', label: ru.player.common.allCities },
    ...(citiesQuery.data ?? []).map((city) => ({ value: city.id, label: city.name })),
  ];

  const resetFilters = () => {
    setSearchInput('');
    setParams(new URLSearchParams(), { replace: true });
  };

  const items = gamesQuery.data?.items ?? [];

  const mapItems = mapQuery.data?.items ?? [];
  const mapGames = mapItems.filter(
    (game) => game.latitude != null && game.longitude != null,
  );
  const gamesWithoutCoordinates = mapItems.length - mapGames.length;
  const selectedGame = mapGames.find((game) => game.id === selectedGameId) ?? null;
  const mapCenter =
    mapGames.length > 0
      ? {
          lat: mapGames.reduce((sum, game) => sum + (game.latitude ?? 0), 0) / mapGames.length,
          lng: mapGames.reduce((sum, game) => sum + (game.longitude ?? 0), 0) / mapGames.length,
        }
      : { lat: 55.7558, lng: 37.6173 };

  return (
    <>
      <PageHeader
        title={ru.player.catalog.title}
        subtitle={ru.player.catalog.subtitle}
        actions={
          <Button variant="ghost" onClick={resetFilters}>
            {ru.player.catalog.reset}
          </Button>
        }
      />

      <Card className="player-filters">
        <CardBody>
          <div className="player-filters__grid">
            <TextField
              label={ru.common.search}
              value={searchInput}
              onChange={(event) => setSearchInput(event.target.value)}
              placeholder={ru.player.catalog.searchPlaceholder}
            />
            <SelectField
              label={ru.player.catalog.sport}
              value={sportId}
              options={sportOptions}
              onChange={(event) => updateParam('sportId', event.target.value)}
            />
            <SelectField
              label={ru.player.catalog.format}
              value={format}
              options={[
                { value: '', label: ru.player.catalog.allFormats },
                { value: 'Game', label: ru.player.catalog.formatGame },
                { value: 'Training', label: ru.player.catalog.formatTraining },
                { value: 'Leisure', label: ru.player.catalog.formatLeisure },
                { value: 'Meetup', label: ru.player.catalog.formatMeetup },
                { value: 'Tournament', label: ru.player.catalog.formatTournament },
              ]}
              onChange={(event) => updateParam('format', event.target.value)}
            />
            <SelectField
              label={ru.player.catalog.city}
              value={cityId}
              options={cityOptions}
              onChange={(event) => updateParam('cityId', event.target.value)}
            />
            <TextField
              type="date"
              label={ru.player.catalog.dateFrom}
              value={dateFrom}
              onChange={(event) => updateParam('dateFrom', event.target.value)}
            />
            <TextField
              type="date"
              label={ru.player.catalog.dateTo}
              value={dateTo}
              onChange={(event) => updateParam('dateTo', event.target.value)}
            />
            <SelectField
              label={ru.player.catalog.sort}
              value={sort}
              options={[
                { value: 'startAt', label: ru.player.catalog.sortStartAt },
                { value: 'createdAt', label: ru.player.catalog.sortCreatedAt },
                { value: 'popularity', label: ru.player.catalog.sortPopularity },
              ]}
              onChange={(event) => updateParam('sort', event.target.value)}
            />
            <div className="player-filters__toggle">
              <CheckboxField
                label={ru.player.catalog.freeOnly}
                checked={freeOnly}
                onChange={(event) => updateParam('freeOnly', event.target.checked ? 'true' : null)}
              />
            </div>
          </div>
          {!params.has('cityId') && user?.cityName ? (
            <p className="text-sm muted player-catalog__city-hint">
              {ru.player.catalog.defaultCityHint.replace('{city}', user.cityName)}
            </p>
          ) : null}
        </CardBody>
      </Card>

      <div className="player-catalog__tabs">
        <Tabs
          label={ru.player.catalog.viewLabel}
          value={view}
          onChange={(next) => updateParam('view', next === 'map' ? 'map' : null)}
          items={[
            { id: 'list', label: ru.player.catalog.tabList, count: gamesQuery.data?.totalCount },
            {
              id: 'map',
              label: ru.player.catalog.tabMap,
              count: mapQuery.data ? mapGames.length : undefined,
            },
          ]}
        />
      </div>

      {view === 'map' ? (
        mapQuery.isLoading ? (
          <PageSkeleton />
        ) : mapQuery.isError ? (
          <ErrorState error={mapQuery.error} onRetry={() => void mapQuery.refetch()} />
        ) : mapGames.length === 0 ? (
          <EmptyState
            title={ru.player.catalog.mapEmpty}
            text={ru.player.catalog.mapEmptyHint}
            action={
              <Button variant="secondary" onClick={resetFilters}>
                {ru.player.catalog.reset}
              </Button>
            }
          />
        ) : (
          <>
            <div className="player-catalog__summary">
              {ru.player.catalog.mapFound}: <strong>{mapGames.length}</strong>
            </div>
            <MapView
              center={mapCenter}
              zoom={12}
              height={430}
              markers={mapGames.map((game) => ({
                id: game.id,
                point: { lat: game.latitude as number, lng: game.longitude as number },
                title: `${game.name}${game.venueName ? ` — ${game.venueName}` : ''}`,
                active: game.id === selectedGameId,
              }))}
              onMarkerClick={(id) => setSelectedGameId(id)}
              className="catalog-map"
            />
            <p className="text-sm muted catalog-map__hint">{ru.player.catalog.mapHint}</p>
            {selectedGame ? (
              <div className="catalog-map__selected">
                <GameTile game={selectedGame} currentUserId={user?.id} />
              </div>
            ) : null}
            {gamesWithoutCoordinates > 0 ? (
              <p className="text-sm muted catalog-map__no-coords">
                {ru.player.catalog.mapNoCoordinates.replace('{count}', String(gamesWithoutCoordinates))}
              </p>
            ) : null}
          </>
        )
      ) : gamesQuery.isLoading ? (
        <PageSkeleton />
      ) : gamesQuery.isError ? (
        <ErrorState error={gamesQuery.error} onRetry={() => void gamesQuery.refetch()} />
      ) : items.length === 0 ? (
        <EmptyState
          title={ru.player.catalog.empty}
          text={ru.player.catalog.emptyHint}
          action={
            <Button variant="secondary" onClick={resetFilters}>
              {ru.player.catalog.reset}
            </Button>
          }
        />
      ) : (
        <>
          <div className="player-catalog__summary">
            {ru.player.catalog.found}: <strong>{gamesQuery.data?.totalCount ?? items.length}</strong>
          </div>
          <div className="game-grid">
            {items.map((game) => (
              <GameTile key={game.id} game={game} currentUserId={user?.id} />
            ))}
          </div>
          <Pagination
            page={gamesQuery.data?.page ?? page}
            pageSize={gamesQuery.data?.pageSize ?? PAGE_SIZE}
            totalCount={gamesQuery.data?.totalCount ?? 0}
            totalPages={gamesQuery.data?.totalPages ?? 1}
            onPageChange={(nextPage) => updateParam('page', String(nextPage))}
            pageSizeOptions={[PAGE_SIZE]}
          />
        </>
      )}
    </>
  );
}
