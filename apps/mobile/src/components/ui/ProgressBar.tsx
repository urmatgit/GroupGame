import { StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import type { Tone } from '@/design/tokens';
import { colors, radius, spacing, tones } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';

export type ProgressBarProps = {
  value: number;
  tone?: Tone;
  height?: number;
  style?: StyleProp<ViewStyle>;
};

/** Прогресс заполнения мест (0..1). */
export function ProgressBar({ value, tone = 'primary', height = 8, style }: ProgressBarProps) {
  const safe = Math.min(1, Math.max(0, Number.isFinite(value) ? value : 0));
  const palette = tones[tone];
  return (
    <View
      style={[styles.track, { height, borderRadius: height / 2 }, style]}
      accessibilityRole="progressbar"
      accessibilityValue={{ min: 0, max: 100, now: Math.round(safe * 100) }}
    >
      <View
        style={{
          width: `${Math.round(safe * 100)}%`,
          height,
          borderRadius: height / 2,
          backgroundColor: palette.fg,
        }}
      />
    </View>
  );
}

export type StatTileProps = {
  label: string;
  value: string;
  hint?: string;
  tone?: Tone;
  style?: StyleProp<ViewStyle>;
};

export function StatTile({ label, value, hint, tone = 'neutral', style }: StatTileProps) {
  const palette = tones[tone];
  return (
    <View style={[styles.stat, { backgroundColor: palette.bg }, style]}>
      <AppText variant="h2" color={palette.fg} numberOfLines={1}>
        {value}
      </AppText>
      <AppText variant="caption" color={colors.muted} numberOfLines={1}>
        {label}
      </AppText>
      {hint ? (
        <AppText variant="caption" color={colors.mutedLight} numberOfLines={1}>
          {hint}
        </AppText>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  track: {
    backgroundColor: colors.lineSoft,
    overflow: 'hidden',
    width: '100%',
  },
  stat: {
    flex: 1,
    minWidth: 72,
    borderRadius: radius.md,
    paddingVertical: spacing.md,
    paddingHorizontal: spacing.sm,
    alignItems: 'center',
    gap: 2,
  },
});
