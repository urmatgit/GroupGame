import type { NotificationDto } from '@/api/types';

/**
 * Утилиты уведомлений веб-приложения.
 *
 * Backend кладёт в `data` (Notification.DataJson) ссылку на связанную сущность, например
 * `{ "gameId": "..." }`. Колокольчик и страница уведомлений используют это, чтобы открыть
 * именно ту карточку игры, к которой относится событие.
 */

function asRecord(value: unknown): Record<string, unknown> {
  return value && typeof value === 'object' && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : {};
}

/** data может прийти объектом (сейчас) или строкой JSON (старые записи/другие клиенты). */
export function parseNotificationData(notification: Pick<NotificationDto, 'data' | 'dataJson'>): Record<string, unknown> {
  const direct = asRecord(notification.data);
  if (Object.keys(direct).length > 0) return direct;

  const raw = notification.dataJson;
  if (typeof raw === 'string' && raw.trim().length > 0) {
    try {
      return asRecord(JSON.parse(raw));
    } catch {
      return {};
    }
  }
  return direct;
}

export function getNotificationGameId(notification: Pick<NotificationDto, 'data' | 'dataJson'>): string | null {
  const data = parseNotificationData(notification);
  for (const key of ['gameId', 'GameId', 'game_id']) {
    const value = data[key];
    if (typeof value === 'string' && value.trim().length > 0) return value.trim();
  }
  return null;
}

export function getNotificationParticipantId(
  notification: Pick<NotificationDto, 'data' | 'dataJson'>,
): string | null {
  const data = parseNotificationData(notification);
  const value = data.participantUserId;
  return typeof value === 'string' && value.trim().length > 0 ? value.trim() : null;
}

/**
 * Маршрут, который открывает уведомление.
 * Для игровых событий — карточка игры в соответствующей зоне (админка/кабинет игрока).
 */
export function getNotificationRoute(
  notification: Pick<NotificationDto, 'data' | 'dataJson' | 'type'>,
  options: { canAdmin: boolean },
): string | null {
  const gameId = getNotificationGameId(notification);
  if (gameId) {
    return options.canAdmin ? `/admin/games/${gameId}` : `/play/games/${gameId}`;
  }

  switch (notification.type) {
    case 'SubscriptionChanged':
      return '/play/subscription';
    case 'ComplaintResolved':
      return options.canAdmin ? '/admin/complaints' : '/play/notifications';
    case 'ModerationAction':
      return options.canAdmin ? '/admin/users' : '/play/profile';
    default:
      return null;
  }
}
