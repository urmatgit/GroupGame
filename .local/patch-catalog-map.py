from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")
p = root / "apps" / "admin-web" / "src" / "pages" / "player" / "CatalogPage.tsx"
raw = p.read_bytes()
bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")

# imports
old = """import { ru } from '@/i18n';
import { Button } from '@/components/ui/Button';
import { Card, CardBody } from '@/components/ui/Card';
import { CheckboxField, SelectField, TextField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { GameTile } from './GameTile';"""
new = """import { ru } from '@/i18n';
import { Button } from '@/components/ui/Button';
import { Card, CardBody } from '@/components/ui/Card';
import { CheckboxField, SelectField, TextField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { Tabs } from '@/components/ui/Tabs';
import { MapView } from '@/components/map/MapView';
import { GameTile } from './GameTile';"""
assert old in text
text = text.replace(old, new, 1)

# view param after updateParam
old = """  const updateParam = (key: string, value: string | null) => {
    const next = new URLSearchParams(params);
    if (value === null || value === '') next.delete(key);
    else next.set(key, value);
    if (key !== 'page') next.delete('page');
    setParams(next, { replace: true });
  };
"""
new = """  // Две вкладки каталога: список (по умолчанию) и карта площадок с найденными играми.
  const view = params.get('view') === 'map' ? 'map' : 'list';
  const [selectedGameId, setSelectedGameId] = useState<string | null>(null);

  const updateParam = (key: string, value: string | null) => {
    const next = new URLSearchParams(params);
    if (value === null || value === '') next.delete(key);
    else next.set(key, value);
    if (key !== 'page') next.delete('page');
    setParams(next, { replace: true });
  };
"""
assert old in text
text = text.replace(old, new, 1)

# map query after games query
old = """  const gamesQuery = useQuery({
    queryKey: ['player', 'catalog', query],
    queryFn: () => playerApi.catalog(query),
  });
"""
new = """  const gamesQuery = useQuery({
    queryKey: ['player', 'catalog', query],
    queryFn: () => playerApi.catalog(query),
  });

  // Для карты забираем максимум найденных игр одним запросом (pageSize ≤ 100 по контракту API).
  const mapQuery = useQuery({
    queryKey: ['player', 'catalog', 'map', { ...query, page: 1, pageSize: 100 }],
    queryFn: () => playerApi.catalog({ ...query, page: 1, pageSize: 100 }),
    enabled: view === 'map',
  });
"""
assert old in text
text = text.replace(old, new, 1)

# computed map data after `const items = ...`
old = """  const items = gamesQuery.data?.items ?? [];

  return ("""
new = """  const items = gamesQuery.data?.items ?? [];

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

  return ("""
assert old in text
text = text.replace(old, new, 1)

# insert tabs after filters card, before games query render
old = """      </Card>

      {gamesQuery.isLoading ? ("""
new = """      </Card>

      <div className="player-catalog__tabs">
        <Tabs
          label={ru.player.catalog.viewLabel}
          value={view}
          onChange={(next) => updateParam('view', next === 'map' ? 'map' : null)}
          items={[
            { id: 'list', label: ru.player.catalog.tabList, count: gamesQuery.data?.totalCount },
            { id: 'map', label: ru.player.catalog.tabMap, count: gamesQuery.data?.totalCount },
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
              {ru.player.catalog.mapFound}:{' '}
              <strong>{mapQuery.data?.totalCount ?? mapGames.length}</strong>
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
      ) : gamesQuery.isLoading ? ("""
assert old in text
text = text.replace(old, new, 1)

p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("CatalogPage patched")
