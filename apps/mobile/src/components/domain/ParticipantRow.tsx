import { Crown, UserMinus } from 'lucide-react-native';
import { StyleSheet, View } from 'react-native';

import type { GameParticipantDto } from '@/api/types';
import { colors, radius, spacing } from '@/design/tokens';
import { Avatar } from '@/components/ui/Avatar';
import { Badge } from '@/components/ui/Badge';
import { IconButton } from '@/components/ui/IconButton';
import { AppText } from '@/components/ui/AppText';
import { RatingStars } from '@/components/ui/RatingStars';
import { strings } from '@/i18n';
import { formatDayMonth, toDate } from '@/lib/datetime';
import { getQueueLabel } from '@/lib/participation';

export type ParticipantRowProps = {
  participant: GameParticipantDto;
  isMe?: boolean;
  isOrganizer?: boolean;
  canManage?: boolean;
  onRemove?: () => void;
  onPromote?: () => void;
  showQueuePosition?: number | null;
};

export function ParticipantRow({
  participant,
  isMe = false,
  isOrganizer = false,
  canManage = false,
  onRemove,
  onPromote,
  showQueuePosition,
}: ParticipantRowProps) {
  const joined = toDate(participant.joinedAt);
  const joinedLabel = Number.isFinite(joined.getTime())
    ? formatDayMonth(joined)
    : null;
  const queuePosition = showQueuePosition ?? participant.queuePosition;

  return (
    <View style={styles.row}>
      <Avatar name={participant.displayName} photoUrl={participant.photoUrl} size={40} />
      <View style={styles.text}>
        <AppText variant="bodyStrong" numberOfLines={1}>
          {participant.displayName}
          {participant.guestCount ? ` +${participant.guestCount}` : ''}
        </AppText>
        {isOrganizer || isMe ? (
          <View style={styles.badgesRow}>
            {isOrganizer ? (
              <Badge label={strings.participants.organizerBadge} tone="primary" icon={Crown} />
            ) : null}
            {isMe ? <Badge label={strings.participants.you} tone="neutral" /> : null}
          </View>
        ) : null}
        <View style={styles.metaRow}>
          {typeof participant.rating === 'number' && participant.rating > 0 ? (
            <RatingStars value={participant.rating} size={11} showValue />
          ) : null}
          {joinedLabel ? (
            <AppText variant="caption" color={colors.mutedLight} numberOfLines={1}>
              {strings.participants.joinedAt(joinedLabel)}
            </AppText>
          ) : null}
        </View>
        <View style={styles.metaRow}>
          {participant.levelName ? (
            <AppText variant="caption" color={colors.mutedLight} numberOfLines={1} style={styles.metaText}>
              {strings.participants.level}: {participant.levelName}
            </AppText>
          ) : null}
          {typeof participant.reliability === 'number' ? (
            <AppText variant="caption" color={colors.mutedLight} numberOfLines={1} style={styles.metaText}>
              {strings.participants.reliability}: {participant.reliability}
            </AppText>
          ) : null}
        </View>
      </View>
      <View style={styles.actions}>
        {typeof queuePosition === 'number' && queuePosition > 0 ? (
          <Badge label={getQueueLabel(queuePosition)} tone="warning" />
        ) : null}
        {canManage && onPromote ? (
          <IconButton
            icon={Crown}
            accessibilityLabel={strings.participants.promote}
            onPress={onPromote}
            size={36}
            iconSize={18}
            color={colors.primary}
            background={colors.primary50}
          />
        ) : null}
        {canManage && onRemove ? (
          <IconButton
            icon={UserMinus}
            accessibilityLabel={strings.participants.remove}
            onPress={onRemove}
            size={36}
            iconSize={18}
            color={colors.danger}
            background={colors.danger50}
          />
        ) : null}
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  row: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
    paddingVertical: spacing.sm,
    minHeight: 56,
  },
  text: {
    flex: 1,
    minWidth: 0,
    gap: 2,
  },
  badgesRow: {
    flexDirection: 'row',
    alignItems: 'center',
    flexWrap: 'wrap',
    gap: spacing.xs,
  },
  metaRow: {
    flexDirection: 'row',
    alignItems: 'center',
    flexWrap: 'wrap',
    gap: spacing.sm,
    rowGap: 1,
  },
  metaText: {
    flexShrink: 1,
  },
  actions: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.xs,
    flexShrink: 0,
  },
});
