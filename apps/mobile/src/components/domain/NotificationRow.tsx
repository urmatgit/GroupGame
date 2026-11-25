import {
  Bell,
  CalendarClock,
  Crown,
  Flag,
  Hourglass,
  ListOrdered,
  Star,
  Ticket,
  UserCheck,
  X,
} from 'lucide-react-native';
import type { LucideIcon } from 'lucide-react-native';
import { Pressable, StyleSheet, View } from 'react-native';

import type { AppNotificationDto } from '@/api/types';
import { colors, radius, spacing, tones } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { formatRelativeTime } from '@/lib/datetime';
import { getNotificationVisual, type NotificationIconKey } from '@/lib/notifications';

const ICONS: Record<NotificationIconKey, LucideIcon> = {
  join: UserCheck,
  waitlist: ListOrdered,
  promote: Crown,
  cancel: X,
  change: CalendarClock,
  reminder: Hourglass,
  rating: Star,
  subscription: Ticket,
  moderation: Flag,
  complaint: Flag,
  full: Bell,
  default: Bell,
};

export type NotificationRowProps = {
  notification: AppNotificationDto;
  onPress?: () => void;
};

export function NotificationRow({ notification, onPress }: NotificationRowProps) {
  const visual = getNotificationVisual(notification.type);
  const palette = tones[visual.tone];
  const Icon = ICONS[visual.icon];
  const unread = !notification.isRead;

  return (
    <Pressable
      onPress={onPress}
      accessibilityRole="button"
      accessibilityLabel={`${visual.label}. ${notification.title}. ${notification.message}`}
      style={({ pressed }) => [styles.row, unread ? styles.unread : null, pressed ? styles.pressed : null]}
    >
      <View style={[styles.iconWrap, { backgroundColor: palette.bg }]}>
        <Icon size={20} color={palette.fg} strokeWidth={2.1} />
      </View>
      <View style={styles.text}>
        <View style={styles.titleRow}>
          <AppText variant="bodySm" color={palette.fg} weight="600" numberOfLines={1}>
            {visual.label}
          </AppText>
          <AppText variant="caption" color={colors.mutedLight}>
            {formatRelativeTime(notification.createdAt)}
          </AppText>
        </View>
        <AppText variant="bodyStrong" numberOfLines={1}>
          {notification.title}
        </AppText>
        <AppText variant="bodySm" color={colors.muted} numberOfLines={2}>
          {notification.message}
        </AppText>
      </View>
      {unread ? <View style={styles.dot} /> : null}
    </Pressable>
  );
}

const styles = StyleSheet.create({
  row: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    gap: spacing.md,
    padding: spacing.md,
    borderRadius: radius.lg,
    borderWidth: 1,
    borderColor: colors.line,
    backgroundColor: colors.surface,
  },
  unread: {
    borderColor: colors.primary100,
    backgroundColor: colors.primary50,
  },
  pressed: {
    opacity: 0.85,
  },
  iconWrap: {
    width: 40,
    height: 40,
    borderRadius: radius.pill,
    alignItems: 'center',
    justifyContent: 'center',
  },
  text: {
    flex: 1,
    gap: 2,
  },
  titleRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: spacing.sm,
  },
  dot: {
    width: 8,
    height: 8,
    borderRadius: 4,
    backgroundColor: colors.primary,
    marginTop: spacing.sm,
  },
});
