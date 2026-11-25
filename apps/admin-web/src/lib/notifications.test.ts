import { describe, expect, it } from 'vitest';

import { getNotificationGameId, getNotificationRoute, parseNotificationData } from './notifications';

describe('маршруты уведомлений', () => {
  it('извлекает gameId из объекта data', () => {
    expect(getNotificationGameId({ data: { gameId: 'game-1' } })).toBe('game-1');
    expect(getNotificationGameId({ data: { gameId: 'гейм с пробелом' } })).toBe('гейм с пробелом');
    expect(getNotificationGameId({ data: {} })).toBeNull();
    expect(getNotificationGameId({ data: null })).toBeNull();
  });

  it('извлекает gameId из строки dataJson', () => {
    expect(getNotificationGameId({ dataJson: '{"gameId":"game-2"}' })).toBe('game-2');
    expect(getNotificationGameId({ dataJson: 'не json' })).toBeNull();
  });

  it('ведёт игрока в кабинет, а staff — в админ-карточку игры', () => {
    const notification = { data: { gameId: 'game-1' }, type: 'ParticipantJoined' as const };
    expect(getNotificationRoute(notification, { canAdmin: false })).toBe('/play/games/game-1');
    expect(getNotificationRoute(notification, { canAdmin: true })).toBe('/admin/games/game-1');
  });

  it('поддерживает уведомления без игры', () => {
    expect(getNotificationRoute({ type: 'SubscriptionChanged' }, { canAdmin: false })).toBe(
      '/play/subscription',
    );
    expect(getNotificationRoute({ type: 'ComplaintResolved' }, { canAdmin: true })).toBe('/admin/complaints');
    expect(getNotificationRoute({ type: 'ParticipantLeft' }, { canAdmin: false })).toBeNull();
  });

  it('parseNotificationData безопасно возвращает объект', () => {
    expect(parseNotificationData({ data: { a: 1 } })).toEqual({ a: 1 });
    expect(parseNotificationData({ dataJson: '{"a":2}' })).toEqual({ a: 2 });
    expect(parseNotificationData({ data: null, dataJson: null })).toEqual({});
  });
});
