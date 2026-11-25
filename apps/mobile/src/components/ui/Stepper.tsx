import { Minus, Plus } from 'lucide-react-native';
import { Pressable, StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import { colors, radius, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';

export type StepperProps = {
  label?: string;
  value: number;
  onChange: (value: number) => void;
  min?: number;
  max?: number;
  step?: number;
  suffix?: string;
  helper?: string;
  error?: string | null;
  style?: StyleProp<ViewStyle>;
  formatValue?: (value: number) => string;
};

/** Числовой степпер (максимум игроков, длительность и т.п.). Тап-зоны 44px. */
export function Stepper({
  label,
  value,
  onChange,
  min = 1,
  max = 99,
  step = 1,
  suffix,
  helper,
  error,
  style,
  formatValue,
}: StepperProps) {
  const decreaseDisabled = value <= min;
  const increaseDisabled = value >= max;

  const update = (next: number): void => {
    onChange(Math.min(max, Math.max(min, next)));
  };

  return (
    <View style={[styles.wrapper, style]}>
      {label ? (
        <AppText variant="label" color={colors.inkSoft}>
          {label}
        </AppText>
      ) : null}
      <View style={styles.row}>
        <Pressable
          onPress={() => update(value - step)}
          disabled={decreaseDisabled}
          accessibilityRole="button"
          accessibilityLabel={`${label ?? 'Значение'} меньше`}
          accessibilityState={{ disabled: decreaseDisabled }}
          style={({ pressed }) => [
            styles.button,
            decreaseDisabled ? styles.buttonDisabled : null,
            pressed ? styles.buttonPressed : null,
          ]}
        >
          <Minus size={20} color={decreaseDisabled ? colors.mutedLight : colors.ink} strokeWidth={2.4} />
        </Pressable>
        <View style={styles.valueWrap}>
          <AppText variant="h3">
            {formatValue ? formatValue(value) : String(value)}
            {suffix ? ` ${suffix}` : ''}
          </AppText>
        </View>
        <Pressable
          onPress={() => update(value + step)}
          disabled={increaseDisabled}
          accessibilityRole="button"
          accessibilityLabel={`${label ?? 'Значение'} больше`}
          accessibilityState={{ disabled: increaseDisabled }}
          style={({ pressed }) => [
            styles.button,
            increaseDisabled ? styles.buttonDisabled : null,
            pressed ? styles.buttonPressed : null,
          ]}
        >
          <Plus size={20} color={increaseDisabled ? colors.mutedLight : colors.ink} strokeWidth={2.4} />
        </Pressable>
      </View>
      {error ? (
        <AppText variant="caption" color={colors.danger}>
          {error}
        </AppText>
      ) : helper ? (
        <AppText variant="caption" color={colors.muted}>
          {helper}
        </AppText>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  wrapper: {
    gap: spacing.xs + 2,
  },
  row: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
    backgroundColor: colors.surface,
    borderRadius: radius.md,
    borderWidth: 1,
    borderColor: colors.line,
    padding: spacing.xs,
  },
  button: {
    width: 44,
    height: 44,
    borderRadius: radius.sm,
    backgroundColor: colors.lineSoft,
    alignItems: 'center',
    justifyContent: 'center',
  },
  buttonPressed: {
    backgroundColor: colors.line,
  },
  buttonDisabled: {
    opacity: 0.5,
  },
  valueWrap: {
    flex: 1,
    alignItems: 'center',
  },
});
