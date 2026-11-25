import type { AppNotificationDto } from '@/api/types';
import {
  getNotificationGameId,
  getNotificationRoute,
  getNotificationVisual,
  normalizeNotificationType,
  parseNotificationData,
} from '@/lib/notifications';

function notification(overrides: Partial<AppNotificationDto> = {}): AppNotificationDto {
  return {
    id: 'n1',
    type: 'ParticipantJoined',
    title: 'Новая запись на игру',
    message: 'Новая запись: Иван Кузнецов — основной список игры «МойВолей».',
    isRead: false,
    createdAt: '2026-11-25T12:00:00Z',
    ...overrides,
  };
}

describe('уведомления: навигация и визуал', () => {
  it('извлекает gameId из data и dataJson', () => {
    expect(getNotificationGameId(notification({ data: { gameId: 'game-1' } }))).toBe('game-1');
    expect(getNotificationGameId(notification({ dataJson: '{"gameId":"game-2"}' }))).toBe('game-2');
    expect(getNotificationGameId(notification())).toBeNull();
  });

  it('ведёт к карточке игры, если в уведомлении есть gameId', () => {
    expect(getNotificationRoute(notification({ data: { gameId: 'game-1' } }))).toBe('/game/game-1');
  });

  it('ведёт в подписку для SubscriptionChanged', () => {
    expect(getNotificationRoute(notification({ type: 'SubscriptionChanged' }))).toBe('/subscription');
  });

  it('показывает текст и иконку для уведомлений организатору', () => {
    const joined = getNotificationVisual('ParticipantJoined');
    expect(joined.tone).toBe('primary');
    expect(joined.icon).toBe('join');
    expect(joined.label.length).toBeGreaterThan(0);

    const left = getNotificationVisual('ParticipantLeft');
    expect(left.tone).toBe('danger');
    expect(left.icon).toBe('cancel');
    expect(left.label.length).toBeGreaterThan(0);
  });

  it('нормализует тип и безопасно разбирает payload', () => {
    expect(normalizeNotificationType('participantJoined')).toBe('ParticipantJoined');
    expect(normalizeNotificationType(null)).toBe('Unknown');
    expect(parseNotificationData({ a: 1 })).toEqual({ a: 1 });
    expect(parseNotificationData('{"a":2}')).toEqual({ a: 2 });
    expect(parseNotificationData('broken')).toEqual({});
  });
});
