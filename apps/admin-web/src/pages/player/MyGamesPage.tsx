import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { CalendarDays, MapPin, Users } from 'lucide-react';
import { playerApi } from '@/api/endpoints';
import type { MyGameDto } from '@/api/types';
import { usePageTitle, usePersistentState } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Badge } from '@/components/ui/Badge';
import { buttonClassName } from '@/components/ui/Button';
import { Card, CardBody } from '@/components/ui/Card';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { Tabs } from '@/components/ui/Tabs';
import { formatDateTime, formatDuration, formatMoney } from '@/lib/format';
import { gameStatusLabel, gameStatusTone } from './playerUtils';

const PAGE_SIZE = 10;

export function MyGamesPage() {
  usePageTitle(ru.player.myGames.title);
  const [scope, setScope] = usePersistentState<'upcoming' | 'past'>('player.myGames.scope', 'upcoming');
  const [role, setRole] = usePersistentState<'' | 'organizer' | 'player'>('player.myGames.role', '');
  const [page, setPage] = usePersistentState('player.myGames.page', 1);

  const query = useQuery({
    queryKey: ['player', 'my-games', scope, role, page],
    queryFn: () =>
      playerApi.myGames({
        scope,
        role: role || undefined,
        page,
        pageSize: PAGE_SIZE,
      }),
  });

  const items = query.data?.items ?? [];

  return (
    <>
      <PageHeader
        title={ru.player.myGames.title}
        subtitle={ru.player.myGames.subtitle}
        actions={
          <Link to="/play" className={buttonClassName({ variant: 'primary' })}>
            {ru.player.catalog.title}
          </Link>
        }
      />

      <div className="player-toolbar">
        <Tabs
          label={ru.player.myGames.title}
          value={scope}
          onChange={(value) => {
            setScope(value as 'upcoming' | 'past');
            setPage(1);
          }}
          items={[
            { id: 'upcoming', label: ru.player.myGames.upcoming },
            { id: 'past', label: ru.player.myGames.past },
          ]}
        />
        <Tabs
          label={ru.player.myGames.allRoles}
          value={role}
          onChange={(value) => {
            setRole(value as '' | 'organizer' | 'player');
            setPage(1);
          }}
          items={[
            { id: '', label: ru.player.myGames.allRoles },
            { id: 'player', label: ru.player.myGames.asPlayer },
            { id: 'organizer', label: ru.player.myGames.asOrganizer },
          ]}
        />
      </div>

      {query.isLoading ? (
        <PageSkeleton />
      ) : query.isError ? (
        <ErrorState error={query.error} onRetry={() => void query.refetch()} />
      ) : items.length === 0 ? (
        <EmptyState
          title={ru.player.myGames.empty}
          text={ru.player.myGames.emptyHint}
          action={
            <Link to="/play" className={buttonClassName({ variant: 'primary' })}>
              {ru.player.catalog.title}
            </Link>
          }
        />
      ) : (
        <>
          <div className="my-games">
            {items.map((game: MyGameDto) => (
              <Card key={game.id} className="my-game">
                <CardBody>
                  <div className="my-game__row">
                    <div className="my-game__main">
                      <div className="my-game__title-row">
                        <Link to={`/play/games/${game.id}`} className="my-game__title">
                          {game.name}
                        </Link>
                        <Badge tone={gameStatusTone(game.status)} dot>
                          {gameStatusLabel(game.status)}
                        </Badge>
                        {game.role === 'organizer' ? (
                          <Badge tone="info">{ru.player.myGames.organizerBadge}</Badge>
                        ) : game.myParticipantStatus === 'Waitlist' ? (
                          <Badge tone="warning">{ru.player.myGames.waitlistBadge}</Badge>
                        ) : null}
                      </div>
                      <div className="my-game__meta">
                        <span>
                          <CalendarDays size={14} aria-hidden="true" />{' '}
                          {formatDateTime(game.startDateTimeUtc)}
                          <span className="muted"> · {formatDuration(120)}</span>
                        </span>
                        <span>
                          <MapPin size={14} aria-hidden="true" /> {game.venueName ?? ru.common.notSpecified}
                          {game.cityName ? `, ${game.cityName}` : ''}
                        </span>
                        <span>
                          <Users size={14} aria-hidden="true" /> {game.occupiedPlaces} / {game.maxPlayers}
                          {game.waitlistCount > 0 ? ` · +${game.waitlistCount}` : ''}
                        </span>
                      </div>
                    </div>
                    <div className="my-game__actions">
                      <span className="my-game__price">
                        {game.priceAmount > 0 ? formatMoney(game.priceAmount, game.currency) : ru.player.game.free}
                      </span>
                      <Link
                        to={`/play/games/${game.id}`}
                        className={buttonClassName({ variant: 'secondary', size: 'sm' })}
                      >
                        {ru.player.myGames.openGame}
                      </Link>
                    </div>
                  </div>
                </CardBody>
              </Card>
            ))}
          </div>
          <Pagination
            page={query.data?.page ?? page}
            pageSize={query.data?.pageSize ?? PAGE_SIZE}
            totalCount={query.data?.totalCount ?? 0}
            totalPages={query.data?.totalPages ?? 1}
            onPageChange={setPage}
            pageSizeOptions={[PAGE_SIZE]}
          />
        </>
      )}
    </>
  );
}
