import type {
  GameDto,
  GameStatus,
  GameVisibility,
  MyParticipationDto,
  ParticipationStatus,
} from '@/api/types';
import type { Tone } from '@/design/tokens';
import { API_BASE_URL } from '@/api/client';
import { pluralByKey, strings } from '@/i18n';
import { hoursUntil, isPast, toDate } from '@/lib/datetime';

/** Статусы приходят строками; сервер может отдать как PascalCase, так и camelCase. */
export function capitalizeStatus(value: string): string {
  if (value.length === 0) return value;
  return value.charAt(0).toUpperCase() + value.slice(1).toLowerCase();
}

const GAME_STATUSES: GameStatus[] = ['Draft', 'Open', 'Full', 'InProgress', 'Completed', 'Cancelled'];
const PARTICIPATION_STATUSES: ParticipationStatus[] = ['Main', 'Waitlist', 'Cancelled', 'Removed'];
const VISIBILITIES: GameVisibility[] = ['Public', 'Unlisted', 'Private'];

/** Case-insensitive match against the known enum names ("inProgress", "INPROGRESS" → InProgress). */
function matchKnown<T extends string>(value: string | null | undefined, known: readonly T[]): T | null {
  const normalized = String(value ?? '').trim().toLowerCase();
  if (normalized.length === 0) return null;
  return known.find((item) => item.toLowerCase() === normalized) ?? null;
}

export function normalizeGameStatus(value: string | null | undefined): GameStatus | 'Unknown' {
  return matchKnown(value, GAME_STATUSES) ?? 'Unknown';
}

export function normalizeParticipationStatus(
  value: string | null | undefined,
): ParticipationStatus | 'Unknown' {
  return matchKnown(value, PARTICIPATION_STATUSES) ?? 'Unknown';
}

export function normalizeVisibility(value: string | null | undefined): GameVisibility {
  return matchKnown(value, VISIBILITIES) ?? 'Public';
}

export type GameStatusView = { label: string; tone: Tone };

export function getGameStatusView(status: string | null | undefined): GameStatusView {
  switch (normalizeGameStatus(status)) {
    case 'Draft':
      return { label: strings.game.statusDraft, tone: 'neutral' };
    case 'Open':
      return { label: strings.game.statusOpen, tone: 'primary' };
    case 'Full':
      return { label: strings.game.statusFull, tone: 'warning' };
    case 'InProgress':
      return { label: strings.game.statusInProgress, tone: 'success' };
    case 'Completed':
      return { label: strings.game.statusCompleted, tone: 'neutral' };
    case 'Cancelled':
      return { label: strings.game.statusCancelled, tone: 'danger' };
    default:
      return { label: strings.common.notSet, tone: 'neutral' };
  }
}

export function getVisibilityLabel(value: string | null | undefined): string {
  switch (normalizeVisibility(value)) {
    case 'Unlisted':
      return strings.game.visibilityUnlisted;
    case 'Private':
      return strings.game.visibilityPrivate;
    default:
      return strings.game.visibilityPublic;
  }
}

export type ParticipationView = {
  label: string;
  shortLabel: string;
  hint: string;
  tone: Tone;
};

export function getParticipationView(status: string | null | undefined): ParticipationView {
  switch (normalizeParticipationStatus(status)) {
    case 'Main':
      return {
        label: strings.participation.statusMain,
        shortLabel: strings.participation.mainShort,
        hint: strings.participation.mainHint,
        tone: 'success',
      };
    case 'Waitlist':
      return {
        label: strings.participation.statusWaitlist,
        shortLabel: strings.participation.waitlistShort,
        hint: strings.participation.waitlistHint,
        tone: 'warning',
      };
    case 'Cancelled':
      return {
        label: strings.participation.statusCancelled,
        shortLabel: strings.participation.cancelledShort,
        hint: '',
        tone: 'neutral',
      };
    case 'Removed':
      return {
        label: strings.participation.statusRemoved,
        shortLabel: strings.participation.removedShort,
        hint: '',
        tone: 'danger',
      };
    default:
      return { label: '', shortLabel: '', hint: '', tone: 'neutral' };
  }
}

export type Occupancy = {
  occupied: number;
  maxPlayers: number;
  freePlaces: number;
  waitlistCount: number;
  /** 0..1 */
  percent: number;
};

export function getOccupancy(game: Pick<GameDto, 'maxPlayers' | 'occupiedPlaces' | 'freePlaces' | 'waitlistCount'>): Occupancy {
  const maxPlayers = Math.max(0, Number(game.maxPlayers ?? 0));
  const occupied = Math.max(0, Number(game.occupiedPlaces ?? 0));
  const freeRaw = game.freePlaces;
  const freePlaces = Math.max(
    0,
    typeof freeRaw === 'number' ? freeRaw : maxPlayers - occupied,
  );
  const waitlistCount = Math.max(0, Number(game.waitlistCount ?? 0));
  const percent = maxPlayers > 0 ? Math.min(1, occupied / maxPlayers) : 0;
  return { occupied, maxPlayers, freePlaces, waitlistCount, percent };
}

export function formatOccupancyLabel(game: GameDto): string {
  const { occupied, maxPlayers, waitlistCount } = getOccupancy(game);
  const base = `${occupied}/${maxPlayers} ${pluralByKey(maxPlayers, 'players')}`;
  return waitlistCount > 0 ? `${base} · +${waitlistCount}` : base;
}

export function getFreePlacesLabel(game: GameDto): string {
  const { freePlaces } = getOccupancy(game);
  if (freePlaces <= 0) return strings.game.statusFull;
  return `${freePlaces} ${pluralByKey(freePlaces, 'places')}`;
}

export function getMyParticipation(game: GameDto): MyParticipationDto | null {
  return game.myParticipation ?? null;
}

export function hasActiveParticipation(game: GameDto): boolean {
  const status = normalizeParticipationStatus(game.myParticipation?.status);
  return status === 'Main' || status === 'Waitlist';
}

export function isOrganizer(game: GameDto, userId?: string | null): boolean {
  if (!userId) return false;
  return game.organizer?.id === userId || game.organizerId === userId;
}

export function canManageGame(game: GameDto, userId?: string | null): boolean {
  return isOrganizer(game, userId);
}

export function getCancellationDeadline(game: GameDto): Date | null {
  const start = toDate(game.startDateTimeUtc);
  if (!Number.isFinite(start.getTime())) return null;
  const hours = Number(game.cancellationDeadlineHours ?? 3);
  return new Date(start.getTime() - Math.max(0, hours) * 3_600_000);
}

export function isGameStarted(game: GameDto, now: Date = new Date()): boolean {
  return isPast(game.startDateTimeUtc, now);
}

export function isGameFinished(game: GameDto, now: Date = new Date()): boolean {
  const status = normalizeGameStatus(game.status);
  if (status === 'Completed' || status === 'Cancelled') return true;
  return isPast(game.endDateTimeUtc ?? game.startDateTimeUtc, now);
}

export type JoinAvailability = {
  allowed: boolean;
  mode: 'main' | 'waitlist' | 'none';
  /** Кнопка/сообщение для пользователя. */
  label: string;
  disabledReason?: string;
};

/** Можно ли записаться (main) или встать в резерв (waitlist). Бизнес-решение всё равно за сервером. */
export function getJoinAvailability(game: GameDto, now: Date = new Date()): JoinAvailability {
  const status = normalizeGameStatus(game.status);
  if (status === 'Cancelled') {
    return { allowed: false, mode: 'none', label: strings.game.statusCancelled, disabledReason: strings.game.cancelled };
  }
  if (status === 'Completed' || status === 'InProgress') {
    return { allowed: false, mode: 'none', label: strings.game.finished, disabledReason: strings.game.finished };
  }
  if (status === 'Draft') {
    return { allowed: false, mode: 'none', label: strings.game.statusDraft, disabledReason: strings.game.statusDraft };
  }
  if (hasActiveParticipation(game)) {
    return {
      allowed: false,
      mode: 'none',
      label: strings.join.alreadyParticipating,
      disabledReason: strings.join.alreadyParticipating,
    };
  }
  if (isPast(game.startDateTimeUtc, now)) {
    return { allowed: false, mode: 'none', label: strings.game.started, disabledReason: strings.game.started };
  }
  const { freePlaces } = getOccupancy(game);
  if (freePlaces > 0) {
    return { allowed: true, mode: 'main', label: strings.join.join };
  }
  return { allowed: true, mode: 'waitlist', label: strings.join.joinWaitlist };
}

export type LeaveAvailability = {
  allowed: boolean;
  deadlinePassed: boolean;
  label: string;
  disabledReason?: string;
};

/** Можно ли отменить свою запись (дедлайн — настраиваемый, по умолчанию 3 часа). */
export function getLeaveAvailability(game: GameDto, now: Date = new Date()): LeaveAvailability {
  const status = normalizeGameStatus(game.status);
  const participation = normalizeParticipationStatus(game.myParticipation?.status);
  if (status === 'Cancelled' || status === 'Completed') {
    return {
      allowed: false,
      deadlinePassed: false,
      label: strings.join.leave,
      disabledReason: status === 'Cancelled' ? strings.game.cancelled : strings.game.finished,
    };
  }
  if (participation !== 'Main' && participation !== 'Waitlist') {
    return {
      allowed: false,
      deadlinePassed: false,
      label: strings.join.leave,
      disabledReason: strings.join.notParticipating,
    };
  }
  if (isPast(game.startDateTimeUtc, now)) {
    return {
      allowed: false,
      deadlinePassed: true,
      label: strings.join.leave,
      disabledReason: strings.game.started,
    };
  }
  const deadline = getCancellationDeadline(game);
  const deadlinePassed = !!deadline && now.getTime() > deadline.getTime();
  return {
    allowed: !deadlinePassed,
    deadlinePassed,
    label: strings.join.leave,
    disabledReason: deadlinePassed ? strings.join.deadlinePassed : undefined,
  };
}

/** Основное действие в карточке/деталях игры для текущего пользователя. */
export type PrimaryAction = {
  kind: 'join' | 'waitlist' | 'leave' | 'manage' | 'open' | 'none';
  label: string;
  disabled: boolean;
  helper?: string;
};

export function getPrimaryAction(
  game: GameDto,
  userId: string | null | undefined,
  now: Date = new Date(),
): PrimaryAction {
  const participation = normalizeParticipationStatus(game.myParticipation?.status);
  if (isOrganizer(game, userId)) {
    // Организатор может сам участвовать: пока он не записан и набор открыт — предлагаем запись,
    // после записи основная кнопка остаётся «Управление игрой».
    if (participation !== 'Main' && participation !== 'Waitlist') {
      const join = getJoinAvailability(game, now);
      if (join.allowed) {
        return { kind: join.mode === 'waitlist' ? 'waitlist' : 'join', label: join.label, disabled: false };
      }
    }
    return { kind: 'manage', label: strings.game.manage, disabled: false };
  }
  if (participation === 'Main' || participation === 'Waitlist') {
    const leave = getLeaveAvailability(game, now);
    return {
      kind: 'leave',
      label: leave.label,
      disabled: !leave.allowed,
      helper: leave.disabledReason,
    };
  }
  const join = getJoinAvailability(game, now);
  if (join.allowed) {
    return { kind: join.mode === 'waitlist' ? 'waitlist' : 'join', label: join.label, disabled: false };
  }
  return { kind: 'none', label: join.label, disabled: true, helper: join.disabledReason };
}

export function getJoinResultMessage(participation: MyParticipationDto | null | undefined): string {
  const status = normalizeParticipationStatus(participation?.status);
  if (status === 'Waitlist') {
    const position = participation?.queuePosition;
    return typeof position === 'number' && position > 0
      ? strings.join.successWaitlist(position)
      : strings.participation.waitlistHint;
  }
  return strings.join.successMain;
}

export function getQueueLabel(position: number | null | undefined): string {
  if (typeof position === 'number' && position > 0) {
    return strings.participation.queueShort(position);
  }
  return strings.participation.waitlistShort;
}

export function getHoursLeftLabel(game: GameDto, now: Date = new Date()): string | null {
  const hours = hoursUntil(game.startDateTimeUtc, now);
  if (hours === null || hours <= 0) return null;
  if (hours < 1) {
    return strings.game.gameWillStart(strings.dateTime.inMinutes(Math.max(1, Math.round(hours * 60))));
  }
  if (hours < 24) {
    return strings.game.gameWillStart(strings.dateTime.inHours(Math.round(hours)));
  }
  return strings.game.gameWillStart(strings.dateTime.inDays(Math.round(hours / 24)));
}

export function canMarkAttendance(
  game: GameDto,
  userId: string | null | undefined,
  now: Date = new Date(),
): boolean {
  if (!canManageGame(game, userId)) return false;
  const status = normalizeGameStatus(game.status);
  return status === 'Completed' || (isGameFinished(game, now) && status !== 'Cancelled');
}

export function canRateGame(
  game: GameDto,
  userId: string | null | undefined,
  now: Date = new Date(),
  emailConfirmed = true,
): { allowed: boolean; reason?: string } {
  const status = normalizeGameStatus(game.status);
  const participation = normalizeParticipationStatus(game.myParticipation?.status);
  if (status !== 'Completed') {
    return { allowed: false, reason: strings.reviews.notAvailable };
  }
  if (participation !== 'Main') {
    return { allowed: false, reason: strings.reviews.notAvailable };
  }
  if (!emailConfirmed) {
    return { allowed: false, reason: strings.reviews.emailNotConfirmed };
  }
  return { allowed: true };
}

export function sortWaitlist<T extends { queuePosition?: number | null; joinedAt?: string | null }>(
  items: T[],
): T[] {
  return [...items].sort((a, b) => {
    const queueA = a.queuePosition ?? Number.MAX_SAFE_INTEGER;
    const queueB = b.queuePosition ?? Number.MAX_SAFE_INTEGER;
    if (queueA !== queueB) return queueA - queueB;
    return String(a.joinedAt ?? '').localeCompare(String(b.joinedAt ?? ''));
  });
}

export function getGameShareMessage(game: GameDto): string {
  // API_BASE_URL — тот же домен, где открывается web-карточка игры.
  const webBase = API_BASE_URL.replace(/\/api$/,'');
  return `${strings.game.shareMessage(game.name)} ${webBase}/play/games/${game.id}`;
}

export function describeEntryStatus(status: string | null | undefined): string {
  const view = getGameStatusView(status);
  return view.label;
}
