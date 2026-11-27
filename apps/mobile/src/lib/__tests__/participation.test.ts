import type { GameDto } from '@/api/types';
import {
  getGameStatusView,
  getJoinAvailability,
  getJoinResultMessage,
  getLeaveAvailability,
  getOccupancy,
  getParticipationView,
  getPrimaryAction,
  getQueueLabel,
  getVisibilityLabel,
  normalizeGameStatus,
  normalizeParticipationStatus,
  normalizeVisibility,
  sortWaitlist,
} from '@/lib/participation';

function makeGame(overrides: Partial<GameDto> = {}): GameDto {
  return {
    id: 'game-1',
    name: 'Волейбол на закате',
    sportName: 'Волейбол',
    status: 'Open',
    startDateTimeUtc: '2026-12-01T15:00:00Z',
    endDateTimeUtc: '2026-12-01T17:00:00Z',
    maxPlayers: 12,
    occupiedPlaces: 10,
    freePlaces: 2,
    waitlistCount: 0,
    priceAmount: 500,
    currency: 'RUB',
    cancellationDeadlineHours: 3,
    visibility: 'Public',
    organizer: { id: 'organizer-1', displayName: 'Организатор', rating: 4.8, ratingCount: 12 },
    myParticipation: null,
    ...overrides,
  };
}

const NOW = new Date('2026-11-25T12:00:00Z');

describe('маппинг статусов участия и игры', () => {
  it('нормализует статусы в PascalCase и camelCase', () => {
    expect(normalizeGameStatus('open')).toBe('Open');
    expect(normalizeGameStatus('Cancelled')).toBe('Cancelled');
    expect(normalizeGameStatus('unknown')).toBe('Unknown');
    expect(normalizeParticipationStatus('waitlist')).toBe('Waitlist');
    expect(normalizeParticipationStatus('MAIN')).toBe('Main');
    expect(normalizeVisibility('private')).toBe('Private');
    expect(getVisibilityLabel('Unlisted')).toBe('По ссылке');
  });

  it('отдаёт подписи и tone для статусов игры', () => {
    expect(getGameStatusView('Open')).toEqual({ label: 'Открыт набор', tone: 'primary' });
    expect(getGameStatusView('Full').tone).toBe('warning');
    expect(getGameStatusView('Cancelled').tone).toBe('danger');
    expect(getGameStatusView('Completed').tone).toBe('neutral');
  });

  it('маппит Main/Waitlist/Cancelled/Removed на подписи', () => {
    expect(getParticipationView('Main')).toMatchObject({
      label: 'Вы записаны',
      tone: 'success',
    });
    expect(getParticipationView('Waitlist')).toMatchObject({
      label: 'В резерве',
      tone: 'warning',
    });
    expect(getParticipationView('Cancelled').tone).toBe('neutral');
    expect(getParticipationView('Removed').tone).toBe('danger');
    expect(getParticipationView(null).label).toBe('');
  });

  it('показывает позицию в резерве', () => {
    expect(getQueueLabel(2)).toBe('Резерв №2');
    expect(getQueueLabel(null)).toBe('Резерв');
  });

  it('считает занятость и остаток мест', () => {
    const occupancy = getOccupancy(makeGame());
    expect(occupancy).toMatchObject({
      occupied: 10,
      maxPlayers: 12,
      freePlaces: 2,
      percent: 10 / 12,
    });
    const derived = getOccupancy(makeGame({ freePlaces: undefined, occupiedPlaces: 12 }));
    expect(derived.freePlaces).toBe(0);
  });
});

describe('правила записи и отмены (клиентская проекция серверных правил)', () => {
  it('разрешает запись в основной состав при свободных местах', () => {
    const availability = getJoinAvailability(makeGame(), NOW);
    expect(availability).toMatchObject({ allowed: true, mode: 'main', label: 'Записаться' });
  });

  it('предлагает резерв, когда мест нет', () => {
    const availability = getJoinAvailability(
      makeGame({ occupiedPlaces: 12, freePlaces: 0, status: 'Full' }),
      NOW,
    );
    expect(availability).toMatchObject({ allowed: true, mode: 'waitlist', label: 'Встать в резерв' });
  });

  it('запрещает запись в отменённую/завершённую игру и дубль участия', () => {
    expect(getJoinAvailability(makeGame({ status: 'Cancelled' }), NOW).allowed).toBe(false);
    expect(getJoinAvailability(makeGame({ status: 'Completed' }), NOW).allowed).toBe(false);
    expect(
      getJoinAvailability(makeGame({ myParticipation: { status: 'Main' } }), NOW).allowed,
    ).toBe(false);
    expect(
      getJoinAvailability(makeGame({ myParticipation: { status: 'Waitlist' } }), NOW).allowed,
    ).toBe(false);
    expect(
      getJoinAvailability(makeGame({ startDateTimeUtc: '2026-11-24T15:00:00Z' }), NOW).allowed,
    ).toBe(false);
  });

  it('учитывает дедлайн отмены', () => {
    const beforeDeadline = getLeaveAvailability(
      makeGame({ myParticipation: { status: 'Main' } }),
      NOW,
    );
    expect(beforeDeadline).toMatchObject({ allowed: true, deadlinePassed: false });

    const afterDeadline = getLeaveAvailability(
      makeGame({ myParticipation: { status: 'Main' } }),
      new Date('2026-12-01T13:00:00Z'),
    );
    expect(afterDeadline).toMatchObject({ allowed: false, deadlinePassed: true });
    expect(afterDeadline.disabledReason).toBe('Отмена после дедлайна недоступна');
  });

  it('нельзя отменить, если не записан', () => {
    expect(getLeaveAvailability(makeGame(), NOW).allowed).toBe(false);
  });

  it('определяет основное действие для организатора и игрока', () => {
    expect(getPrimaryAction(makeGame(), 'organizer-1', NOW).kind).toBe('join');
    expect(
      getPrimaryAction(makeGame({ myParticipation: { status: 'Main' } }), 'organizer-1', NOW).kind,
    ).toBe('manage');
    expect(getPrimaryAction(makeGame(), 'player-1', NOW).kind).toBe('join');
    expect(
      getPrimaryAction(makeGame({ myParticipation: { status: 'Main' } }), 'player-1', NOW).kind,
    ).toBe('leave');
    expect(getPrimaryAction(makeGame({ status: 'Cancelled' }), 'player-1', NOW).disabled).toBe(
      true,
    );
  });

  it('формирует сообщение о результате записи', () => {
    expect(getJoinResultMessage({ status: 'Main', queuePosition: null })).toContain('записаны');
    expect(getJoinResultMessage({ status: 'Waitlist', queuePosition: 3 })).toContain('3');
    expect(getJoinResultMessage({ status: 'Waitlist', queuePosition: null })).toContain(
      'Место перейдёт',
    );
  });

  it('сортирует резерв по позиции очереди', () => {
    const sorted = sortWaitlist([
      { userId: 'c', queuePosition: 3, joinedAt: '2026-01-03' },
      { userId: 'a', queuePosition: 1, joinedAt: '2026-01-01' },
      { userId: 'b', queuePosition: 2, joinedAt: '2026-01-02' },
    ] as never);
    expect(sorted.map((item) => (item as { userId: string }).userId)).toEqual(['a', 'b', 'c']);
  });
});
