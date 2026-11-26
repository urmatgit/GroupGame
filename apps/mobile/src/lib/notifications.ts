import type { AppNotificationDto, NotificationType } from '@/api/types';
import type { Tone } from '@/design/tokens';
import { strings } from '@/i18n';
import {
  addDaysToDateKey,
  formatDateShort,
  formatDayMonth,
  getDeviceTimeZone,
  toDate,
  toDateKey,
} from '@/lib/datetime';

export type NotificationIconKey =
  | 'join'
  | 'waitlist'
  | 'promote'
  | 'cancel'
  | 'change'
  | 'reminder'
  | 'rating'
  | 'subscription'
  | 'moderation'
  | 'complaint'
  | 'full'
  | 'default';

export type NotificationVisual = {
  label: string;
  tone: Tone;
  icon: NotificationIconKey;
};

const NOTIFICATION_LABELS: Record<string, string> = {
  JoinConfirmed: strings.notifications.typeJoinConfirmed,
  WaitlistJoined: strings.notifications.typeWaitlistJoined,
  PromotedFromWaitlist: strings.notifications.typePromotedFromWaitlist,
  GameCancelled: strings.notifications.typeGameCancelled,
  GameChanged: strings.notifications.typeGameChanged,
  Reminder24h: strings.notifications.typeReminder24h,
  Reminder12h: strings.notifications.typeReminder12h,
  Reminder3h: strings.notifications.typeReminder3h,
  RatingsOpen: strings.notifications.typeRatingsOpen,
  NewRating: strings.notifications.typeNewRating,
  SubscriptionChanged: strings.notifications.typeSubscriptionChanged,
  ModerationAction: strings.notifications.typeModerationAction,
  ComplaintResolved: strings.notifications.typeComplaintResolved,
  GameFull: strings.notifications.typeGameFull,
  RemovedFromGame: strings.notifications.typeRemovedFromGame,
  AttendanceMarked: strings.notifications.typeAttendanceMarked,
  ParticipantJoined: strings.notifications.typeParticipantJoined,
  ParticipantLeft: strings.notifications.typeParticipantLeft,
};

export function normalizeNotificationType(type: string | null | undefined): string {
  const value = String(type ?? '').trim();
  if (value.length === 0) return 'Unknown';
  return value.charAt(0).toUpperCase() + value.slice(1);
}

export function getNotificationVisual(type: string | null | undefined): NotificationVisual {
  const normalized = normalizeNotificationType(type);
  const label = NOTIFICATION_LABELS[normalized] ?? strings.notifications.unknown;
  switch (normalized) {
    case 'JoinConfirmed':
      return { label, tone: 'success', icon: 'join' };
    case 'WaitlistJoined':
      return { label, tone: 'warning', icon: 'waitlist' };
    case 'PromotedFromWaitlist':
      return { label, tone: 'success', icon: 'promote' };
    case 'GameCancelled':
      return { label, tone: 'danger', icon: 'cancel' };
    case 'GameChanged':
      return { label, tone: 'primary', icon: 'change' };
    case 'Reminder24h':
    case 'Reminder12h':
    case 'Reminder3h':
      return { label, tone: 'primary', icon: 'reminder' };
    case 'RatingsOpen':
    case 'NewRating':
      return { label, tone: 'warning', icon: 'rating' };
    case 'SubscriptionChanged':
      return { label, tone: 'primary', icon: 'subscription' };
    case 'ModerationAction':
      return { label, tone: 'danger', icon: 'moderation' };
    case 'ComplaintResolved':
      return { label, tone: 'primary', icon: 'complaint' };
    case 'GameFull':
      return { label, tone: 'neutral', icon: 'full' };
    case 'ParticipantJoined':
      return { label, tone: 'primary', icon: 'join' };
    case 'ParticipantLeft':
    case 'RemovedFromGame':
      return { label, tone: 'danger', icon: 'cancel' };
    case 'AttendanceMarked':
      return { label, tone: 'neutral', icon: 'rating' };
    default:
      return { label, tone: 'neutral', icon: 'default' };
  }
}

/** dataJson может быть строкой JSON или объектом. */
export function parseNotificationData(value: unknown): Record<string, unknown> {
  if (!value) return {};
  if (typeof value === 'string') {
    try {
      const parsed: unknown = JSON.parse(value);
      return parsed && typeof parsed === 'object' && !Array.isArray(parsed)
        ? (parsed as Record<string, unknown>)
        : {};
    } catch {
      return {};
    }
  }
  if (typeof value === 'object' && !Array.isArray(value)) return value as Record<string, unknown>;
  return {};
}

export function getNotificationGameId(notification: AppNotificationDto): string | null {
  const data = parseNotificationData(notification.dataJson ?? notification.data);
  const candidates = ['gameId', 'GameId', 'game_id'];
  for (const key of candidates) {
    const value = data[key];
    if (typeof value === 'string' && value.length > 0) return value;
  }
  return null;
}

/** Куда вести по тапу на уведомление. */
export function getNotificationRoute(notification: AppNotificationDto): string | null {
  const gameId = getNotificationGameId(notification);
  if (gameId) return `/game/${gameId}`;
  const type = normalizeNotificationType(notification.type);
  if (type === 'SubscriptionChanged') return '/subscription';
  if (type === 'ComplaintResolved') return '/settings';
  return null;
}

export type NotificationGroup = {
  key: string;
  label: string;
  items: AppNotificationDto[];
};

export function groupNotificationsByDay(
  items: AppNotificationDto[],
  now: Date = new Date(),
  timeZone: string = getDeviceTimeZone(),
): NotificationGroup[] {
  const groups = new Map<string, AppNotificationDto[]>();
  const order: string[] = [];
  for (const item of items) {
    const date = toDate(item.createdAt);
    const key = Number.isFinite(date.getTime()) ? toDateKey(date, timeZone) : 'unknown';
    if (!groups.has(key)) {
      groups.set(key, []);
      order.push(key);
    }
    groups.get(key)?.push(item);
  }
  const todayKey = toDateKey(now, timeZone);
  const yesterdayKey = addDaysToDateKey(todayKey, -1);
  return order.map((key) => {
    const groupItems = groups.get(key) ?? [];
    let label: string;
    if (key === 'unknown') label = strings.common.noData;
    else if (key === todayKey) label = strings.dateTime.today;
    else if (key === yesterdayKey) label = strings.dateTime.yesterday;
    else {
      const first = groupItems[0];
      const date = first ? toDate(first.createdAt) : new Date(NaN);
      label = Number.isFinite(date.getTime()) ? formatDayMonth(date, timeZone) : formatDateShort(date, timeZone);
    }
    return { key, label, items: groupItems };
  });
}

export function formatUnreadCount(count: number): string {
  const value = Math.max(0, Math.round(Number(count) || 0));
  return strings.notifications.countBadge(value);
}

export function isUnread(notification: AppNotificationDto): boolean {
  return !notification.isRead;
}

export function countUnread(items: AppNotificationDto[]): number {
  return items.filter(isUnread).length;
}

export const NOTIFICATION_PREFERENCE_TYPES: NotificationType[] = [
  'JoinConfirmed',
  'WaitlistJoined',
  'PromotedFromWaitlist',
  'GameCancelled',
  'GameChanged',
  'Reminder24h',
  'Reminder12h',
  'Reminder3h',
  'RatingsOpen',
  'NewRating',
  'SubscriptionChanged',
  'ModerationAction',
  'ComplaintResolved',
  'GameFull',
  'RemovedFromGame',
  'AttendanceMarked',
  'ParticipantJoined',
  'ParticipantLeft',
];

export function getNotificationTypeLabel(type: string): string {
  return strings.notificationSettings.types[type] ?? strings.notifications.unknown;
}
