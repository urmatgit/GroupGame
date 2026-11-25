import { describe, expect, it } from 'vitest';
import type { GameDto } from '@/api/types';
import {
  durationMinutesFromForm,
  emptyGameForm,
  formFromGame,
  hasUpdateChanges,
  splitLocalDateTime,
  startUtcFromForm,
  toCreatePayload,
  toUpdatePayload,
  type GameFormState,
} from './gameForm';

function makeGame(overrides: Partial<GameDto> = {}): GameDto {
  return {
    id: 'g1',
    name: 'Волейбол',
    sportId: 's1',
    sportName: 'Волейбол',
    levelId: 'l1',
    levelName: 'Intermediate',
    venueId: 'v1',
    venueName: 'Зал',
    address: 'ул. Ленина, 12',
    cityId: 'c1',
    cityName: 'Москва',
    latitude: null,
    longitude: null,
    startDateTimeUtc: '2026-12-01T15:00:00Z',
    endDateTimeUtc: '2026-12-01T17:00:00Z',
    timeZoneId: 'Europe/Moscow',
    startLocal: '2026-12-01T18:00:00',
    durationMinutes: 120,
    maxPlayers: 12,
    occupiedPlaces: 3,
    waitlistCount: 0,
    freePlaces: 9,
    priceAmount: 500,
    currency: 'RUB',
    description: 'Описание',
    rules: 'Правила',
    visibility: 'Public',
    status: 'Open',
    organizer: { id: 'org-1', displayName: 'Павел Игроков', photoUrl: null, rating: 5, ratingCount: 1 },
    cancellationDeadlineHours: 3,
    createdAt: '2026-11-25T10:00:00Z',
    updatedAt: '2026-11-25T10:00:00Z',
    ...overrides,
  };
}

function filledForm(overrides: Partial<GameFormState> = {}): GameFormState {
  return {
    ...emptyGameForm,
    sportId: 's1',
    name: 'Новая игра',
    cityId: 'c1',
    venueId: 'v1',
    date: '2026-12-05',
    time: '19:00',
    durationMinutes: '90',
    maxPlayers: '10',
    priceAmount: '300',
    ...overrides,
  };
}

describe('форма игры: создание и редактирование', () => {
  it('конвертирует локальные дату/время в UTC и обратно', () => {
    const state = filledForm();
    const iso = startUtcFromForm(state);
    expect(iso).toBeTruthy();
    const local = splitLocalDateTime(iso);
    expect(local).toEqual({ date: '2026-12-05', time: '19:00' });
    expect(durationMinutesFromForm(state)).toBe(90);
  });

  it('собирает тело POST /api/games', () => {
    const payload = toCreatePayload(filledForm());
    expect(payload).not.toBeNull();
    expect(payload?.name).toBe('Новая игра');
    expect(payload?.venueId).toBe('v1');
    expect(payload?.durationMinutes).toBe(90);
    expect(payload?.maxPlayers).toBe(10);
    expect(payload?.priceAmount).toBe(300);
    expect(payload?.timeZoneId).toBeTruthy();
  });

  it('не собирает тело без обязательных полей', () => {
    expect(toCreatePayload(filledForm({ name: '  ' }))).toBeNull();
    expect(toCreatePayload(filledForm({ date: '', time: '' }))).toBeNull();
    expect(toCreatePayload(filledForm({ sportId: '' }))).toBeNull();
  });

  it('предзаполняет форму из игры', () => {
    const form = formFromGame(makeGame());
    expect(form.sportId).toBe('s1');
    expect(form.venueId).toBe('v1');
    expect(form.durationMinutes).toBe('120');
    expect(form.cancellationDeadlineHours).toBe('3');
  });

  it('PUT-тело содержит только изменившиеся поля', () => {
    const game = makeGame();
    const form = formFromGame(game);
    expect(toUpdatePayload(game, form)).toEqual({});
    expect(hasUpdateChanges(game, form)).toBe(false);

    const changed = { ...form, description: 'Новое описание', priceAmount: '700' };
    const payload = toUpdatePayload(game, changed);
    expect(payload.description).toBe('Новое описание');
    expect(payload.priceAmount).toBe(700);
    expect(payload.startDateTimeUtc).toBeUndefined();
  });

  it('PUT-тело фиксирует перенос времени', () => {
    const game = makeGame();
    const form = { ...formFromGame(game), time: '20:30' };
    const payload = toUpdatePayload(game, form);
    expect(payload.startDateTimeUtc).toBeTruthy();
    expect(payload.timeZoneId).toBeTruthy();
  });
});
