import type { LucideIcon } from 'lucide-react-native';
import { ActivityIndicator, Pressable, StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import { colors, radius, sizes, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';

export type ButtonVariant = 'primary' | 'secondary' | 'ghost' | 'danger' | 'success';

export type ButtonProps = {
  label: string;
  onPress?: () => void;
  variant?: ButtonVariant;
  size?: 'md' | 'sm';
  icon?: LucideIcon;
  iconPosition?: 'left' | 'right';
  loading?: boolean;
  disabled?: boolean;
  fullWidth?: boolean;
  style?: StyleProp<ViewStyle>;
  accessibilityLabel?: string;
  testID?: string;
};

type VariantStyle = {
  background: string;
  border: string;
  text: string;
  spinner: string;
  pressed: string;
};

const VARIANTS: Record<ButtonVariant, VariantStyle> = {
  primary: {
    background: colors.primary,
    border: colors.primary,
    text: colors.white,
    spinner: colors.white,
    pressed: colors.primaryDark,
  },
  secondary: {
    background: colors.primary50,
    border: colors.primary100,
    text: colors.primaryDark,
    spinner: colors.primary,
    pressed: colors.primary100,
  },
  ghost: {
    background: colors.transparent,
    border: colors.transparent,
    text: colors.primary,
    spinner: colors.primary,
    pressed: colors.primary50,
  },
  danger: {
    background: colors.danger,
    border: colors.danger,
    text: colors.white,
    spinner: colors.white,
    pressed: '#B91C1C',
  },
  success: {
    background: colors.success,
    border: colors.success,
    text: colors.white,
    spinner: colors.white,
    pressed: '#15803D',
  },
};

export function Button({
  label,
  onPress,
  variant = 'primary',
  size = 'md',
  icon: Icon,
  iconPosition = 'left',
  loading = false,
  disabled = false,
  fullWidth = true,
  style,
  accessibilityLabel,
  testID,
}: ButtonProps) {
  const palette = VARIANTS[variant];
  const isDisabled = disabled || loading;
  const height = size === 'md' ? sizes.button : sizes.tap;
  const iconSize = size === 'md' ? 20 : 18;

  return (
    <Pressable
      testID={testID}
      onPress={isDisabled ? undefined : onPress}
      disabled={isDisabled}
      accessibilityRole="button"
      accessibilityLabel={accessibilityLabel ?? label}
      accessibilityState={{ disabled: isDisabled, busy: loading }}
      style={({ pressed }) => [
        styles.base,
        {
          minHeight: height,
          backgroundColor: pressed && !isDisabled ? palette.pressed : palette.background,
          borderColor: palette.border,
          opacity: isDisabled ? 0.55 : 1,
        },
        fullWidth ? styles.fullWidth : null,
        style,
      ]}
    >
      {loading ? (
        <ActivityIndicator size="small" color={palette.spinner} />
      ) : (
        <View style={styles.content}>
          {Icon && iconPosition === 'left' ? (
            <Icon size={iconSize} color={palette.text} strokeWidth={2.2} />
          ) : null}
          <AppText
            variant="button"
            color={palette.text}
            numberOfLines={1}
            style={styles.label}
          >
            {label}
          </AppText>
          {Icon && iconPosition === 'right' ? (
            <Icon size={iconSize} color={palette.text} strokeWidth={2.2} />
          ) : null}
        </View>
      )}
    </Pressable>
  );
}

const styles = StyleSheet.create({
  base: {
    borderRadius: radius.lg,
    borderWidth: 1,
    alignItems: 'center',
    justifyContent: 'center',
    paddingHorizontal: spacing.xl,
  },
  fullWidth: {
    alignSelf: 'stretch',
  },
  content: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    gap: spacing.sm,
  },
  label: {
    textAlign: 'center',
  },
});
