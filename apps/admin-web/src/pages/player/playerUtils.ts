import type { GameDto, GameStatus, ParticipationStatus } from '@/api/types';
import { ru } from '@/i18n';
import type { Tone } from '@/lib/status';
import { formatDateTime, formatDuration, formatMoney } from '@/lib/format';


export function gameStatusTone(status: GameStatus | string | null | undefined): Tone {
  switch (status) {
    case 'Open':
      return 'success';
    case 'Full':
      return 'warning';
    case 'InProgress':
      return 'info';
    case 'Cancelled':
      return 'danger';
    case 'Completed':
      return 'neutral';
    default:
      return 'neutral';
  }
}

export function gameStatusLabel(status: GameStatus | string | null | undefined): string {
  const key = (status ?? 'Draft') as GameStatus;
  return ru.statuses.game[key] ?? String(status ?? '');
}

export function participationLabel(status: ParticipationStatus | null | undefined): string {
  switch (status) {
    case 'Main':
      return ru.player.game.statusMain;
    case 'Waitlist':
      return ru.player.game.statusWaitlist;
    case 'Cancelled':
      return ru.statuses.participation.Cancelled;
    case 'Removed':
      return ru.statuses.participation.Removed;
    default:
      return '';
  }
}

export function formatGameWhen(game: Pick<GameDto, 'startDateTimeUtc' | 'endDateTimeUtc' | 'timeZoneId'>): string {
  return formatDateTime(game.startDateTimeUtc, game.timeZoneId);
}

export function formatGameDuration(game: Pick<GameDto, 'durationMinutes'>): string {
  return formatDuration(game.durationMinutes);
}

export function formatGamePrice(game: Pick<GameDto, 'priceAmount' | 'currency'>): string {
  return game.priceAmount > 0 ? formatMoney(game.priceAmount, game.currency) : ru.player.game.free;
}

export function isOrganizerOf(game: GameDto, userId: string | null | undefined): boolean {
  return Boolean(userId && game.organizer?.id === userId);
}

/** Запись доступна, если сервер не запретил её явно и это не наша же игра. */
export function canJoinGame(game: GameDto, userId: string | null | undefined): boolean {
  if (isOrganizerOf(game, userId)) return false;
  if (game.myParticipation && (game.myParticipation.status === 'Main' || game.myParticipation.status === 'Waitlist')) {
    return false;
  }
  if (game.canJoin === false) return false;
  // В заполненную игру тоже можно записаться — сервер поставит в резервную очередь.
  return game.status === 'Open' || game.status === 'Full';
}

export function joinButtonLabel(game: GameDto): string {
  if (game.freePlaces > 0) return ru.player.game.join;
  return ru.player.game.joinWaitlist;
}

export function canLeaveGame(game: GameDto): boolean {
  if (!game.myParticipation) return false;
  if (game.myParticipation.status !== 'Main' && game.myParticipation.status !== 'Waitlist') return false;
  return game.canLeave !== false && (game.status === 'Open' || game.status === 'Full');
}

export function placesLabel(game: Pick<GameDto, 'occupiedPlaces' | 'maxPlayers'>): string {
  return `${game.occupiedPlaces} / ${game.maxPlayers}`;
}

export function ratingStars(score: number | null | undefined): string {
  const value = Math.round(Number(score ?? 0));
  if (value <= 0) return '';
  return '★★★★★'.slice(0, Math.min(5, value)).padEnd(5, '☆');
}
