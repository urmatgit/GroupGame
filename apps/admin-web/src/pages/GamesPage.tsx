import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { Gamepad2, RefreshCw, Search } from 'lucide-react';
import { adminApi, referenceApi } from '@/api/endpoints';
import type { GameDto, GameStatus } from '@/api/types';
import { Badge } from '@/components/ui/Badge';
import { Button, buttonClassName } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { DataTable, type Column } from '@/components/ui/DataTable';
import { SelectField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { TableSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { ru } from '@/i18n';
import { useDebouncedValue, usePageTitle, usePersistentState } from '@/hooks/useUi';
import { formatDateTime, formatDuration, formatMoney, formatNumber } from '@/lib/format';
import { gameStatusTone } from '@/lib/status';
import type { SortState } from '@/lib/table';

const GAME_STATUSES: GameStatus[] = ['Draft', 'Open', 'Full', 'InProgress', 'Completed', 'Cancelled'];

export function GamesPage() {
  usePageTitle(ru.pages.games.title);

  const [searchInput, setSearchInput] = usePersistentState('admin.games.search', '');
  const debouncedSearch = useDebouncedValue(searchInput, 350);
  const [status, setStatus] = usePersistentState<GameStatus | ''>('admin.games.status', '');
  const [sportId, setSportId] = usePersistentState('admin.games.sportId', '');
  const [cityId, setCityId] = usePersistentState('admin.games.cityId', '');
  const [page, setPage] = usePersistentState('admin.games.page', 1);
  const [pageSize, setPageSize] = usePersistentState('admin.games.pageSize', 20);
  const [sort, setSort] = usePersistentState<SortState | null>('admin.games.sort', {
    key: 'dateTime',
    direction: 'desc',
  });

  const sportsQuery = useQuery({ queryKey: ['reference', 'sports'], queryFn: referenceApi.sports });
  const citiesQuery = useQuery({ queryKey: ['reference', 'cities'], queryFn: referenceApi.cities });

  const query = useQuery({
    queryKey: ['admin', 'games', { search: debouncedSearch, status, sportId, cityId, page, pageSize }],
    queryFn: () =>
      adminApi.games.list({
        search: debouncedSearch,
        status: status || undefined,
        sportId: sportId || undefined,
        cityId: cityId || undefined,
        page,
        pageSize,
      }),
  });

  const resetFilters = () => {
    setSearchInput('');
    setStatus('');
    setSportId('');
    setCityId('');
    setPage(1);
  };

  const filtersActive = Boolean(searchInput || status || sportId || cityId);

  const columns: Column<GameDto>[] = [
    {
      key: 'game',
      header: ru.pages.games.columnGame,
      sortValue: (game) => game.name,
      render: (game) => (
        <div>
          <div className="table__cell-main">{game.name}</div>
          <div className="table__cell-sub">
            {game.sportName}
            {game.levelName ? ` · ${game.levelName}` : ''}
          </div>
        </div>
      ),
    },
    {
      key: 'dateTime',
      header: ru.pages.games.columnDateTime,
      sortValue: (game) => game.startDateTimeUtc,
      render: (game) => (
        <div>
          <div className="table__cell-main">{formatDateTime(game.startDateTimeUtc, game.timeZoneId)}</div>
          <div className="table__cell-sub">{formatDuration(game.durationMinutes)}</div>
        </div>
      ),
    },
    {
      key: 'venue',
      header: ru.pages.games.columnVenue,
      sortValue: (game) => game.venueName ?? '',
      render: (game) => (
        <div>
          <div>{game.venueName ?? ru.common.notSpecified}</div>
          <div className="table__cell-sub">{game.cityName ?? ''}</div>
        </div>
      ),
    },
    {
      key: 'organizer',
      header: ru.pages.games.columnOrganizer,
      sortValue: (game) => game.organizer.displayName,
      render: (game) => (
        <div>
          <div>{game.organizer.displayName}</div>
          <div className="table__cell-sub">
            {game.organizer.ratingCount > 0
              ? `★ ${formatNumber(game.organizer.rating, 1)} (${game.organizer.ratingCount})`
              : ru.common.noRatingYet}
          </div>
        </div>
      ),
    },
    {
      key: 'places',
      header: ru.pages.games.columnPlaces,
      sortValue: (game) => game.occupiedPlaces,
      align: 'right',
      render: (game) => (
        <div className="stack" style={{ gap: 4, alignItems: 'flex-end' }}>
          <span>
            <strong>{game.occupiedPlaces}</strong> / {game.maxPlayers}
          </span>
          {game.waitlistCount > 0 ? (
            <Badge tone="info">
              {ru.pages.games.waitlistTitle}: {game.waitlistCount}
            </Badge>
          ) : null}
        </div>
      ),
    },
    {
      key: 'price',
      header: ru.pages.games.columnPrice,
      sortValue: (game) => game.priceAmount,
      align: 'right',
      render: (game) =>
        game.priceAmount > 0 ? formatMoney(game.priceAmount, game.currency) : ru.pages.games.free,
    },
    {
      key: 'status',
      header: ru.pages.games.columnStatus,
      sortValue: (game) => game.status,
      render: (game) => (
        <Badge tone={gameStatusTone(game.status)} dot>
          {ru.statuses.game[game.status]}
        </Badge>
      ),
    },
    {
      key: 'actions',
      header: '',
      align: 'right',
      render: (game) => (
        <Link
          to={`/admin/games/${game.id}`}
          className={buttonClassName({ size: 'sm', variant: 'secondary' })}
          aria-label={`${ru.pages.games.openDetails}: ${game.name}`}
        >
          {ru.common.showDetails}
        </Link>
      ),
    },
  ];

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.games.title}
        subtitle={ru.pages.games.subtitle}
        actions={
          <Button
            variant="secondary"
            icon={<RefreshCw size={16} />}
            onClick={() => query.refetch()}
            loading={query.isFetching}
          >
            {ru.common.refresh}
          </Button>
        }
      />

      <div className="filters">
        <div className="field filters__field filters__field--wide">
          <label className="field__label" htmlFor="games-search">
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
              id="games-search"
              className="input"
              style={{ paddingLeft: 38 }}
              value={searchInput}
              onChange={(event) => {
                setSearchInput(event.target.value);
                setPage(1);
              }}
              placeholder={ru.pages.games.searchPlaceholder}
            />
          </div>
        </div>
        <SelectField
          className="filters__field"
          label={ru.pages.games.filterStatus}
          value={status}
          onChange={(event) => {
            setStatus(event.target.value as GameStatus | '');
            setPage(1);
          }}
          options={GAME_STATUSES.map((value) => ({ value, label: ru.statuses.game[value] }))}
          placeholder={ru.common.all}
        />
        <SelectField
          className="filters__field"
          label={ru.pages.games.filterSport}
          value={sportId}
          onChange={(event) => {
            setSportId(event.target.value);
            setPage(1);
          }}
          options={(sportsQuery.data ?? []).map((sport) => ({ value: sport.id, label: sport.name }))}
          placeholder={ru.common.all}
        />
        <SelectField
          className="filters__field"
          label={ru.pages.games.filterCity}
          value={cityId}
          onChange={(event) => {
            setCityId(event.target.value);
            setPage(1);
          }}
          options={(citiesQuery.data ?? []).map((city) => ({ value: city.id, label: city.name }))}
          placeholder={ru.common.all}
        />
        <div className="filters__actions">
          <Button variant="ghost" onClick={resetFilters} disabled={!filtersActive}>
            {ru.common.resetFilters}
          </Button>
        </div>
      </div>

      <Card>
        <CardHeader
          title={ru.pages.games.title}
          subtitle={query.data ? `${ru.common.total}: ${query.data.totalCount}` : ru.common.loading}
        />
        <CardBody flush>
          {query.isLoading ? (
            <TableSkeleton rows={8} columns={7} />
          ) : query.error ? (
            <ErrorState error={query.error} onRetry={() => query.refetch()} />
          ) : query.data && query.data.items.length === 0 ? (
            <EmptyState
              icon={<Gamepad2 size={24} />}
              title={filtersActive ? ru.common.noResults : ru.common.empty}
              text={filtersActive ? ru.common.noResultsText : ru.common.emptyText}
              action={
                filtersActive ? (
                  <Button variant="secondary" onClick={resetFilters}>
                    {ru.common.resetFilters}
                  </Button>
                ) : undefined
              }
            />
          ) : query.data ? (
            <>
              <DataTable
                columns={columns}
                rows={query.data.items}
                rowKey={(game) => game.id}
                sort={sort}
                onSortChange={setSort}
                caption={ru.pages.games.title}
              />
              <Pagination
                page={query.data.page}
                pageSize={query.data.pageSize}
                totalCount={query.data.totalCount}
                totalPages={query.data.totalPages}
                onPageChange={setPage}
                onPageSizeChange={(size) => {
                  setPageSize(size);
                  setPage(1);
                }}
              />
            </>
          ) : null}
        </CardBody>
      </Card>
    </div>
  );
}
