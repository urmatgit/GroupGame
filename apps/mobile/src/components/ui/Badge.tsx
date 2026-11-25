import type { LucideIcon } from 'lucide-react-native';
import { StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import type { Tone } from '@/design/tokens';
import { colors, radius, tones, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { getGameStatusView, getParticipationView } from '@/lib/participation';

export type BadgeProps = {
  label: string;
  tone?: Tone;
  icon?: LucideIcon;
  size?: 'sm' | 'md';
  style?: StyleProp<ViewStyle>;
};

export function Badge({ label, tone = 'neutral', icon: Icon, size = 'sm', style }: BadgeProps) {
  const palette = tones[tone];
  return (
    <View
      style={[
        styles.base,
        size === 'md' ? styles.md : styles.sm,
        { backgroundColor: palette.bg, borderColor: palette.border },
        style,
      ]}
    >
      {Icon ? <Icon size={size === 'md' ? 14 : 12} color={palette.fg} strokeWidth={2.4} /> : null}
      <AppText variant="caption" color={palette.fg} numberOfLines={1}>
        {label}
      </AppText>
    </View>
  );
}

export function GameStatusBadge({ status, style }: { status: string | null | undefined; style?: StyleProp<ViewStyle> }) {
  const view = getGameStatusView(status);
  return <Badge label={view.label} tone={view.tone} style={style} />;
}

export function ParticipationBadge({
  status,
  queuePosition,
  style,
}: {
  status: string | null | undefined;
  queuePosition?: number | null;
  style?: StyleProp<ViewStyle>;
}) {
  const view = getParticipationView(status);
  if (!view.label) return null;
  const label =
    view.tone === 'warning' && typeof queuePosition === 'number' && queuePosition > 0
      ? `${view.shortLabel} · ${queuePosition}`
      : view.label;
  return <Badge label={label} tone={view.tone} style={style} />;
}

export function CountBadge({ count, style }: { count: number; style?: StyleProp<ViewStyle> }) {
  const safe = Math.max(0, Math.round(Number(count) || 0));
  if (safe === 0) return null;
  return (
    <View style={[styles.count, style]}>
      <AppText variant="caption" color={colors.white} style={styles.countText}>
        {safe > 99 ? '99+' : String(safe)}
      </AppText>
    </View>
  );
}

const styles = StyleSheet.create({
  base: {
    flexDirection: 'row',
    alignItems: 'center',
    alignSelf: 'flex-start',
    gap: spacing.xs,
    borderRadius: radius.pill,
    borderWidth: 1,
    paddingHorizontal: spacing.sm,
  },
  sm: {
    minHeight: 24,
  },
  md: {
    minHeight: 30,
    paddingHorizontal: spacing.md,
  },
  count: {
    minWidth: 18,
    height: 18,
    borderRadius: 9,
    backgroundColor: colors.danger,
    alignItems: 'center',
    justifyContent: 'center',
    paddingHorizontal: 5,
  },
  countText: {
    fontSize: 11,
    lineHeight: 14,
    fontWeight: '700',
  },
});
