import { Link, useLocation } from 'react-router-dom';
import { CalendarDays, MapPin, Users } from 'lucide-react';
import type { GameDto } from '@/api/types';
import { ru } from '@/i18n';
import { Badge } from '@/components/ui/Badge';
import { cx } from '@/components/ui/Card';
import { formatDateTime, formatDuration, formatMoney } from '@/lib/format';
import { gameStatusLabel, gameStatusTone, isOrganizerOf } from './playerUtils';
import { resolveMediaUrl } from '@/lib/media';

const FORMAT_LABEL: Record<string, string> = {
  Game: ru.player.catalog.formatGame,
  Training: ru.player.catalog.formatTraining,
  Leisure: ru.player.catalog.formatLeisure,
  Meetup: ru.player.catalog.formatMeetup,
  Tournament: ru.player.catalog.formatTournament,
};

interface GameTileProps {
  game: GameDto;
  currentUserId?: string | null;
  className?: string;
}

/** Карточка игры в каталоге игрока. */
export function GameTile({ game, currentUserId, className }: GameTileProps) {
  const location = useLocation();
  const joined = game.myParticipation?.status;
  const organizer = isOrganizerOf(game, currentUserId);
  const fillPercent = game.maxPlayers > 0 ? Math.min(100, Math.round((game.occupiedPlaces / game.maxPlayers) * 100)) : 0;

  return (
    <Link to={`/play/games/${game.id}${location.search}`} className={cx('game-tile', className)}>
      {game.coverImageUrl ? (
        <img className="game-tile__cover" src={resolveMediaUrl(game.coverImageUrl) ?? undefined} alt={game.venueName ?? game.name} loading="lazy" />
      ) : null}
      <div className="game-tile__head">
        <span className="game-tile__sport">{game.sportName}</span>
        <span className="game-tile__badges">
          <Badge tone="info">{FORMAT_LABEL[game.format ?? 'Game'] ?? game.format}</Badge>
          <Badge tone={gameStatusTone(game.status)} dot>
            {gameStatusLabel(game.status)}
          </Badge>
        </span>
      </div>

      <h3 className="game-tile__title">{game.name}</h3>
      {game.levelName ? <div className="game-tile__level">{game.levelName}</div> : null}

      <div className="game-tile__meta">
        <span className="game-tile__meta-row">
          <CalendarDays size={15} aria-hidden="true" />
          {formatDateTime(game.startDateTimeUtc, game.timeZoneId)}
          <span className="game-tile__meta-muted">· {formatDuration(game.durationMinutes)}</span>
        </span>
        <span className="game-tile__meta-row">
          <MapPin size={15} aria-hidden="true" />
          {game.venueName ?? game.address ?? ru.common.notSpecified}
          {game.cityName ? <span className="game-tile__meta-muted">, {game.cityName}</span> : null}
        </span>
        <span className="game-tile__meta-row">
          <Users size={15} aria-hidden="true" />
          {game.occupiedPlaces} / {game.maxPlayers} {ru.player.common.players}
          {game.waitlistCount > 0 ? (
            <span className="game-tile__meta-muted">
              · +{game.waitlistCount} {ru.player.game.waitlist}
            </span>
          ) : null}
        </span>
      </div>

      <div className="game-tile__progress" aria-hidden="true">
        <span style={{ width: `${fillPercent}%` }} />
      </div>

      <div className="game-tile__footer">
        <span className="game-tile__price">
          {game.priceAmount > 0 ? formatMoney(game.priceAmount, game.currency) : ru.player.game.free}
        </span>
        <span className="game-tile__flags">
          {organizer ? <Badge tone="info">{ru.player.myGames.organizerBadge}</Badge> : null}
          {joined === 'Main' ? <Badge tone="success">{ru.player.game.statusMain}</Badge> : null}
          {joined === 'Waitlist' ? <Badge tone="warning">{ru.player.game.statusWaitlist}</Badge> : null}
        </span>
      </div>
    </Link>
  );
}
