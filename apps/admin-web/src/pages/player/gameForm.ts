import type { GameDto, GameFormat } from '@/api/types';
import type { CreateGamePayload, UpdateGamePayload } from '@/api/types';

/** Состояние формы создания/редактирования игры (общее для обоих экранов). */
export interface GameFormState {
  sportId: string;
  format: GameFormat;
  maxTeams: string;
  maxTeamSize: string;
  allowPlayerTeams: boolean;
  name: string;
  levelId: string;
  cityId: string;
  venueId: string;
  customAddress: string;
  date: string;
  time: string;
  durationMinutes: string;
  maxPlayers: string;
  minParticipants: string;
  maxPlayersPerBooking: string;
  priceAmount: string;
  description: string;
  rules: string;
  cancellationDeadlineHours: string;
}

export const emptyGameForm: GameFormState = {
  sportId: '',
  format: 'Game',
  maxTeams: '4',
  maxTeamSize: '6',
  allowPlayerTeams: true,
  name: '',
  levelId: '',
  cityId: '',
  venueId: '',
  customAddress: '',
  date: '',
  time: '18:00',
  durationMinutes: '120',
  maxPlayers: '12',
  minParticipants: '0',
  maxPlayersPerBooking: '1',
  priceAmount: '0',
  description: '',
  rules: '',
  cancellationDeadlineHours: '3',
};

const pad = (value: number): string => String(value).padStart(2, '0');

/** Локальная дата/время из ISO (в часовом поясе браузера). */
export function splitLocalDateTime(value: string | null | undefined): { date: string; time: string } | null {
  if (!value) return null;
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return null;
  return {
    date: `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`,
    time: `${pad(date.getHours())}:${pad(date.getMinutes())}`,
  };
}

/** ISO UTC начала игры из полей формы; null при неполной/невалидной дате. */
export function startUtcFromForm(state: Pick<GameFormState, 'date' | 'time'>): string | null {
  if (!state.date || !state.time) return null;
  const value = new Date(`${state.date}T${state.time}:00`);
  if (Number.isNaN(value.getTime())) return null;
  return value.toISOString();
}

export function durationMinutesFromForm(state: Pick<GameFormState, 'durationMinutes'>): number {
  const value = Number(state.durationMinutes);
  return Number.isFinite(value) && value > 0 ? value : 120;
}

/** Предзаполнение формы из существующей игры (для редактирования). */
export function formFromGame(game: GameDto): GameFormState {
  const local = splitLocalDateTime(game.startDateTimeUtc);
  return {
    sportId: game.sportId,
    format: game.format ?? 'Game',
    maxTeams: String(game.maxTeams ?? 4),
    maxTeamSize: String(game.maxTeamSize ?? 6),
    allowPlayerTeams: game.allowPlayerTeams ?? true,
    name: game.name,
    levelId: game.levelId ?? '',
    cityId: game.cityId ?? '',
    venueId: game.venueId ?? '',
    customAddress: game.address ?? '',
    date: local?.date ?? '',
    time: local?.time ?? '18:00',
    durationMinutes: String(game.durationMinutes),
    maxPlayers: String(game.maxPlayers),
    minParticipants: String(game.minParticipants ?? 0),
    maxPlayersPerBooking: String(game.maxPlayersPerBooking ?? 1),
    priceAmount: String(game.priceAmount),
    description: game.description ?? '',
    rules: game.rules ?? '',
    cancellationDeadlineHours: String(game.cancellationDeadlineHours),
  };
}

/** Тело POST /api/games. */
export function toCreatePayload(state: GameFormState): CreateGamePayload | null {
  const startUtc = startUtcFromForm(state);
  if (!startUtc || !state.sportId || !state.name.trim()) return null;
  return {
    sportId: state.sportId,
    format: state.format,
    maxTeams: state.format === 'Tournament' ? Number(state.maxTeams) || 4 : null,
    maxTeamSize: state.format === 'Tournament' ? Number(state.maxTeamSize) || 6 : null,
    allowPlayerTeams: state.allowPlayerTeams,
    name: state.name.trim(),
    levelId: state.levelId || null,
    venueId: state.venueId || null,
    cityId: state.cityId || null,
    customAddress: state.customAddress.trim() || null,
    startDateTimeUtc: startUtc,
    durationMinutes: durationMinutesFromForm(state),
    timeZoneId: Intl.DateTimeFormat().resolvedOptions().timeZone,
    maxPlayers: Number(state.maxPlayers) || 12,
    minParticipants: Math.max(0, Math.min(100, Number(state.minParticipants) || 0)),
    maxPlayersPerBooking: Math.min(20, Math.max(1, Number(state.maxPlayersPerBooking) || 1)),
    priceAmount: Number(state.priceAmount) || 0,
    currency: 'RUB',
    description: state.description.trim() || null,
    rules: state.rules.trim() || null,
    visibility: 'Public',
    cancellationDeadlineHours: Number(state.cancellationDeadlineHours) || 3,
  };
}

/** Тело PUT /api/games/{id}: только изменившиеся поля. */
export function toUpdatePayload(original: GameDto, state: GameFormState): UpdateGamePayload {
  const payload: UpdateGamePayload = {};
  const startUtc = startUtcFromForm(state);
  const originalLocal = splitLocalDateTime(original.startDateTimeUtc);

  if (state.format !== (original.format ?? 'Game')) payload.format = state.format;
  if (state.format === 'Tournament') {
    const maxTeams = Number(state.maxTeams) || 4;
    const maxTeamSize = Number(state.maxTeamSize) || 6;
    if (maxTeams !== (original.maxTeams ?? 4)) payload.maxTeams = maxTeams;
    if (maxTeamSize !== (original.maxTeamSize ?? 6)) payload.maxTeamSize = maxTeamSize;
    if (state.allowPlayerTeams !== (original.allowPlayerTeams ?? true)) {
      payload.allowPlayerTeams = state.allowPlayerTeams;
    }
  }
  if (state.name.trim() && state.name.trim() !== original.name) payload.name = state.name.trim();
  if ((state.levelId || null) !== (original.levelId ?? null)) payload.levelId = state.levelId || null;
  if ((state.cityId || null) !== (original.cityId ?? null)) payload.cityId = state.cityId || null;
  if ((state.venueId || null) !== (original.venueId ?? null)) payload.venueId = state.venueId || null;
  if ((state.customAddress.trim() || null) !== (original.address ?? null)) {
    payload.customAddress = state.customAddress.trim() || null;
  }
  if (startUtc && (originalLocal?.date !== state.date || originalLocal?.time !== state.time)) {
    payload.startDateTimeUtc = startUtc;
    payload.timeZoneId = Intl.DateTimeFormat().resolvedOptions().timeZone;
  }
  const duration = durationMinutesFromForm(state);
  if (duration !== original.durationMinutes) payload.durationMinutes = duration;

  const maxPlayers = Number(state.maxPlayers) || original.maxPlayers;
  if (maxPlayers !== original.maxPlayers) payload.maxPlayers = maxPlayers;
  const minParticipants = Math.max(0, Math.min(100, Number(state.minParticipants) || 0));
  if (minParticipants !== (original.minParticipants ?? 0)) payload.minParticipants = minParticipants;
  const maxPerBooking = Math.min(20, Math.max(1, Number(state.maxPlayersPerBooking) || 1));
  if (maxPerBooking !== (original.maxPlayersPerBooking ?? 1)) payload.maxPlayersPerBooking = maxPerBooking;

  const price = Number(state.priceAmount) || 0;
  if (price !== original.priceAmount) payload.priceAmount = price;

  if ((state.description.trim() || null) !== (original.description ?? null)) {
    payload.description = state.description.trim() || null;
  }
  if ((state.rules.trim() || null) !== (original.rules ?? null)) payload.rules = state.rules.trim() || null;

  const deadline = Number(state.cancellationDeadlineHours) || original.cancellationDeadlineHours;
  if (deadline !== original.cancellationDeadlineHours) payload.cancellationDeadlineHours = deadline;

  return payload;
}

export function hasUpdateChanges(original: GameDto, state: GameFormState): boolean {
  return Object.keys(toUpdatePayload(original, state)).length > 0;
}
