import type { GameDto } from '@/api/types';
import {
  canManageGame,
  getGameStatusView,
  getJoinAvailability,
  getLeaveAvailability,
  getOccupancy,
  getQueueLabel,
  isOrganizer,
  normalizeGameStatus,
  normalizeParticipationStatus,
  sortWaitlist,
} from '@/lib/participation';

const NOW = new Date('2026-11-25T12:00:00.000Z');

function makeGame(overrides: Partial<Record<string, unknown>> = {}): GameDto {
  return {
    id: 'game-1',
    name: 'Волейбол',
    status: 'Open',
    maxPlayers: 8,
    occupiedPlaces: 3,
    freePlaces: 5,
    waitlistCount: 0,
    startDateTimeUtc: '2026-11-26T15:00:00.000Z',
    endDateTimeUtc: '2026-11-26T17:00:00.000Z',
    priceAmount: 500,
    organizer: { id: 'organizer-1', displayName: 'Организатор' },
    myParticipation: null,
    cancellationDeadlineHours: 3,
    ...overrides,
  } as unknown as GameDto;
}

describe('status normalization', () => {
  it('accepts any casing of the server enum', () => {
    expect(normalizeGameStatus('open')).toBe('Open');
    expect(normalizeGameStatus('INPROGRESS')).toBe('InProgress');
    expect(normalizeGameStatus(null)).toBe('Unknown');
    expect(normalizeParticipationStatus('main')).toBe('Main');
    expect(normalizeParticipationStatus('Waitlist')).toBe('Waitlist');
    expect(normalizeParticipationStatus('weird')).toBe('Unknown');
  });

  it('maps statuses to semantic tones for badges', () => {
    expect(getGameStatusView('Open').tone).toBe('primary');
    expect(getGameStatusView('Full').tone).toBe('warning');
    expect(getGameStatusView('Cancelled').tone).toBe('danger');
    expect(getGameStatusView(undefined).tone).toBe('neutral');
  });
});

describe('occupancy', () => {
  it('computes free places and fill ratio', () => {
    const occupancy = getOccupancy(makeGame());

    expect(occupancy.occupied).toBe(3);
    expect(occupancy.maxPlayers).toBe(8);
    expect(occupancy.freePlaces).toBe(5);
    expect(occupancy.percent).toBeCloseTo(0.375);
  });

  it('never reports negative free places', () => {
    const occupancy = getOccupancy(makeGame({ maxPlayers: 4, occupiedPlaces: 4, freePlaces: 0 }));
    expect(occupancy.freePlaces).toBe(0);
    expect(occupancy.percent).toBe(1);
  });
});

describe('join availability', () => {
  it('allows joining an open game with free places into the main list', () => {
    const availability = getJoinAvailability(makeGame(), NOW);

    expect(availability.allowed).toBe(true);
    expect(availability.mode).toBe('main');
  });

  it('offers the waitlist when there are no free places', () => {
    const availability = getJoinAvailability(
      makeGame({ maxPlayers: 4, occupiedPlaces: 4, freePlaces: 0, status: 'Full', waitlistCount: 2 }),
      NOW,
    );

    expect(availability.allowed).toBe(true);
    expect(availability.mode).toBe('waitlist');
  });

  it('forbids joining a cancelled or already finished game', () => {
    expect(getJoinAvailability(makeGame({ status: 'Cancelled' }), NOW).allowed).toBe(false);
    expect(getJoinAvailability(makeGame({ status: 'Completed' }), NOW).allowed).toBe(false);
    expect(getJoinAvailability(makeGame({ status: 'InProgress' }), NOW).allowed).toBe(false);
  });

  it('forbids a second participation and games that already started', () => {
    expect(getJoinAvailability(makeGame({ myParticipation: { status: 'Main' } }), NOW).allowed)
      .toBe(false);
    expect(getJoinAvailability(makeGame({ startDateTimeUtc: '2026-11-25T10:00:00.000Z' }), NOW).allowed)
      .toBe(false);
  });
});

describe('leave availability', () => {
  it('allows a participant to leave before the cancellation deadline', () => {
    const availability = getLeaveAvailability(
      makeGame({ myParticipation: { status: 'Main' } }),
      NOW,
    );

    expect(availability.allowed).toBe(true);
    expect(availability.deadlinePassed).toBe(false);
  });

  it('blocks leaving after the deadline and for non-participants', () => {
    const late = getLeaveAvailability(
      makeGame({
        myParticipation: { status: 'Main' },
        startDateTimeUtc: '2026-11-25T13:00:00.000Z', // через час, дедлайн 3 часа
      }),
      NOW,
    );
    expect(late.allowed).toBe(false);
    expect(late.deadlinePassed).toBe(true);

    const outsider = getLeaveAvailability(makeGame(), NOW);
    expect(outsider.allowed).toBe(false);
    expect(outsider.deadlinePassed).toBe(false);
  });
});

describe('queue ordering', () => {
  it('sorts the waitlist by FIFO position and falls back to join time', () => {
    const sorted = sortWaitlist([
      { id: 'c', queuePosition: 3, joinedAt: '2026-11-25T10:00:00Z' },
      { id: 'a', queuePosition: 1, joinedAt: '2026-11-25T12:00:00Z' },
      { id: 'b', queuePosition: 2, joinedAt: '2026-11-25T11:00:00Z' },
    ]);

    expect(sorted.map((item) => item.id)).toEqual(['a', 'b', 'c']);
  });

  it('label for a queue position contains the position', () => {
    expect(getQueueLabel(2)).toContain('2');
    expect(getQueueLabel(null)).toBeTruthy();
  });
});

describe('organizer rights', () => {
  it('only the organizer can manage the game', () => {
    const game = makeGame();

    expect(isOrganizer(game, 'organizer-1')).toBe(true);
    expect(isOrganizer(game, 'someone-else')).toBe(false);
    expect(canManageGame(game, 'organizer-1')).toBe(true);
    expect(canManageGame(game, null)).toBe(false);
  });
});
