import { Pressable, StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import { colors, radius, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';

export type SegmentOption<T extends string> = {
  value: T;
  label: string;
  badge?: number;
};

export type SegmentedControlProps<T extends string> = {
  options: Array<SegmentOption<T>>;
  value: T;
  onChange: (value: T) => void;
  style?: StyleProp<ViewStyle>;
  disabled?: boolean;
};

export function SegmentedControl<T extends string>({
  options,
  value,
  onChange,
  style,
  disabled = false,
}: SegmentedControlProps<T>) {
  return (
    <View style={[styles.container, style]} accessibilityRole="tablist">
      {options.map((option) => {
        const selected = option.value === value;
        return (
          <Pressable
            key={option.value}
            onPress={() => onChange(option.value)}
            disabled={disabled}
            accessibilityRole="tab"
            accessibilityState={{ selected, disabled }}
            accessibilityLabel={option.label}
            style={({ pressed }) => [
              styles.segment,
              selected ? styles.segmentSelected : null,
              pressed && !selected ? styles.segmentPressed : null,
              disabled ? styles.segmentDisabled : null,
            ]}
          >
            <AppText
              variant="bodySm"
              color={selected ? colors.white : colors.muted}
              weight={selected ? '600' : '500'}
              numberOfLines={1}
            >
              {option.label}
            </AppText>
            {typeof option.badge === 'number' && option.badge > 0 ? (
              <View style={[styles.badge, selected ? styles.badgeSelected : null]}>
                <AppText variant="caption" color={selected ? colors.primary : colors.muted} style={styles.badgeText}>
                  {option.badge > 99 ? '99+' : option.badge}
                </AppText>
              </View>
            ) : null}
          </Pressable>
        );
      })}
    </View>
  );
}

const styles = StyleSheet.create({
  container: {
    flexDirection: 'row',
    backgroundColor: colors.lineSoft,
    borderRadius: radius.md,
    padding: 3,
    gap: 2,
  },
  segment: {
    flex: 1,
    minHeight: 40,
    borderRadius: radius.sm + 2,
    alignItems: 'center',
    justifyContent: 'center',
    flexDirection: 'row',
    gap: spacing.xs,
    paddingHorizontal: spacing.sm,
  },
  segmentSelected: {
    backgroundColor: colors.primary,
  },
  segmentPressed: {
    backgroundColor: colors.line,
  },
  segmentDisabled: {
    opacity: 0.6,
  },
  badge: {
    minWidth: 18,
    height: 18,
    borderRadius: 9,
    backgroundColor: colors.surface,
    alignItems: 'center',
    justifyContent: 'center',
    paddingHorizontal: 4,
  },
  badgeSelected: {
    backgroundColor: colors.primary50,
  },
  badgeText: {
    fontSize: 10,
    lineHeight: 13,
    fontWeight: '700',
  },
});
