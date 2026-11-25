import type { LucideIcon } from 'lucide-react-native';
import { Pressable, ScrollView, StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import { colors, radius, sizes, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';

export type ChipProps = {
  label: string;
  selected?: boolean;
  onPress?: () => void;
  icon?: LucideIcon;
  disabled?: boolean;
  compact?: boolean;
  style?: StyleProp<ViewStyle>;
  testID?: string;
};

export function Chip({
  label,
  selected = false,
  onPress,
  icon: Icon,
  disabled = false,
  compact = false,
  style,
  testID,
}: ChipProps) {
  const content = (
    <>
      {Icon ? (
        <Icon
          size={compact ? 14 : 16}
          color={selected ? colors.white : colors.inkSoft}
          strokeWidth={2.2}
        />
      ) : null}
      <AppText
        variant="label"
        color={selected ? colors.white : colors.inkSoft}
        numberOfLines={1}
      >
        {label}
      </AppText>
    </>
  );

  if (!onPress) {
    return (
      <View
        testID={testID}
        style={[
          styles.base,
          compact ? styles.compact : null,
          selected ? styles.selected : styles.unselected,
          style,
        ]}
      >
        {content}
      </View>
    );
  }

  return (
    <Pressable
      testID={testID}
      onPress={disabled ? undefined : onPress}
      disabled={disabled}
      accessibilityRole="button"
      accessibilityLabel={label}
      accessibilityState={{ selected, disabled }}
      style={({ pressed }) => [
        styles.base,
        compact ? styles.compact : null,
        selected ? styles.selected : styles.unselected,
        pressed && !disabled ? styles.pressed : null,
        disabled ? styles.disabled : null,
        style,
      ]}
    >
      {content}
    </Pressable>
  );
}

export function ChipRow({
  children,
  style,
}: {
  children: React.ReactNode;
  style?: StyleProp<ViewStyle>;
}) {
  return (
    <ScrollView
      horizontal
      showsHorizontalScrollIndicator={false}
      contentContainerStyle={[styles.row, style]}
    >
      {children}
    </ScrollView>
  );
}

const styles = StyleSheet.create({
  base: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.xs + 2,
    minHeight: sizes.chip,
    paddingHorizontal: spacing.md + 2,
    borderRadius: radius.pill,
    borderWidth: 1,
  },
  compact: {
    minHeight: 30,
    paddingHorizontal: spacing.sm + 2,
  },
  selected: {
    backgroundColor: colors.primary,
    borderColor: colors.primary,
  },
  unselected: {
    backgroundColor: colors.surface,
    borderColor: colors.line,
  },
  pressed: {
    opacity: 0.8,
  },
  disabled: {
    opacity: 0.5,
  },
  row: {
    gap: spacing.sm,
    paddingHorizontal: spacing.xl,
    paddingVertical: spacing.xs,
  },
});
