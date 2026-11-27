import { describe, expect, it } from 'vitest';
import type { GameDto } from '@/api/types';
import {
  canJoinGame,
  canLeaveGame,
  formatGamePrice,
  gameStatusLabel,
  gameStatusTone,
  isOrganizerOf,
  joinButtonLabel,
  participationLabel,
  ratingStars,
} from './playerUtils';

function makeGame(overrides: Partial<GameDto> = {}): GameDto {
  return {
    id: 'g1',
    name: 'Волейбол',
    sportId: 's1',
    sportName: 'Волейбол',
    levelId: null,
    levelName: null,
    venueId: 'v1',
    venueName: 'СК «Юность»',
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
    description: null,
    rules: null,
    visibility: 'Public',
    status: 'Open',
    organizer: { id: 'org-1', displayName: 'Павел Игроков', photoUrl: null, rating: 5, ratingCount: 2 },
    cancellationDeadlineHours: 3,
    createdAt: '2026-11-25T10:00:00Z',
    updatedAt: '2026-11-25T10:00:00Z',
    myParticipation: null,
    canJoin: true,
    canLeave: false,
    ...overrides,
  };
}

describe('player game helpers', () => {
  it('maps game statuses to labels and tones', () => {
    expect(gameStatusLabel('Open')).toBe('Открыта');
    expect(gameStatusTone('Open')).toBe('success');
    expect(gameStatusTone('Full')).toBe('warning');
    expect(gameStatusTone('Cancelled')).toBe('danger');
    expect(gameStatusTone('Completed')).toBe('neutral');
  });

  it('allows joining a free open game', () => {
    expect(canJoinGame(makeGame(), 'user-1')).toBe(true);
    expect(joinButtonLabel(makeGame())).toBe('Записаться');
  });

  it('offers the waitlist when there are no free places', () => {
    const full = makeGame({ status: 'Full', occupiedPlaces: 12, freePlaces: 0, waitlistCount: 2 });
    expect(canJoinGame(full, 'user-1')).toBe(true);
    expect(joinButtonLabel(full)).toBe('Записаться в резерв');
  });

  it('allows organizer to join own open game; forbids repeated join and closed games', () => {
    expect(canJoinGame(makeGame(), 'org-1')).toBe(true);
    expect(canJoinGame(makeGame({ myParticipation: { status: 'Main' } }), 'user-1')).toBe(false);
    expect(canJoinGame(makeGame({ status: 'Cancelled' }), 'user-1')).toBe(false);
    expect(canJoinGame(makeGame({ status: 'Completed' }), 'user-1')).toBe(false);
  });

  it('respects server-side canJoin=false', () => {
    expect(canJoinGame(makeGame({ canJoin: false }), 'user-1')).toBe(false);
  });

  it('allows leaving only for active participation in an open game', () => {
    expect(canLeaveGame(makeGame({ myParticipation: { status: 'Main' }, canLeave: true }))).toBe(true);
    expect(canLeaveGame(makeGame({ myParticipation: { status: 'Waitlist' }, canLeave: true }))).toBe(true);
    expect(canLeaveGame(makeGame({ myParticipation: null }))).toBe(false);
    expect(canLeaveGame(makeGame({ myParticipation: { status: 'Cancelled' }, canLeave: true }))).toBe(false);
    expect(
      canLeaveGame(makeGame({ myParticipation: { status: 'Main' }, canLeave: false })),
    ).toBe(false);
  });

  it('formats price and participation labels', () => {
    expect(formatGamePrice(makeGame({ priceAmount: 500 }))).toContain('₽');
    expect(formatGamePrice(makeGame({ priceAmount: 0 }))).toBe('Бесплатно');
    expect(participationLabel('Main')).toBe('Основной список');
    expect(participationLabel('Waitlist')).toBe('Резерв');
  });

  it('detects the organizer and renders rating stars', () => {
    expect(isOrganizerOf(makeGame(), 'org-1')).toBe(true);
    expect(isOrganizerOf(makeGame(), 'user-1')).toBe(false);
    expect(ratingStars(5)).toBe('★★★★★');
    expect(ratingStars(3)).toBe('★★★☆☆');
    expect(ratingStars(0)).toBe('');
  });
});
