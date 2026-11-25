import type { LucideIcon } from 'lucide-react-native';
import { Eye, EyeOff } from 'lucide-react-native';
import { useState } from 'react';
import {
  Pressable,
  StyleSheet,
  TextInput,
  View,
  type KeyboardTypeOptions,
  type StyleProp,
  type TextInputProps,
  type ViewStyle,
} from 'react-native';

import { colors, radius, sizes, spacing, typography } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';

export type TextFieldProps = {
  label?: string;
  value: string;
  onChangeText: (value: string) => void;
  placeholder?: string;
  error?: string | null;
  hint?: string;
  secureTextEntry?: boolean;
  keyboardType?: KeyboardTypeOptions;
  autoCapitalize?: TextInputProps['autoCapitalize'];
  autoComplete?: TextInputProps['autoComplete'];
  autoCorrect?: boolean;
  maxLength?: number;
  multiline?: boolean;
  numberOfLines?: number;
  editable?: boolean;
  leftIcon?: LucideIcon;
  rightIcon?: LucideIcon;
  onRightIconPress?: () => void;
  rightLabel?: string;
  style?: StyleProp<ViewStyle>;
  testID?: string;
  returnKeyType?: TextInputProps['returnKeyType'];
  onSubmitEditing?: () => void;
  textContentType?: TextInputProps['textContentType'];
};

export function TextField({
  label,
  value,
  onChangeText,
  placeholder,
  error,
  hint,
  secureTextEntry = false,
  keyboardType,
  autoCapitalize = 'sentences',
  autoComplete,
  autoCorrect = false,
  maxLength,
  multiline = false,
  numberOfLines,
  editable = true,
  leftIcon: LeftIcon,
  rightIcon: RightIcon,
  onRightIconPress,
  rightLabel,
  style,
  testID,
  returnKeyType,
  onSubmitEditing,
  textContentType,
}: TextFieldProps) {
  const [focused, setFocused] = useState(false);
  const [passwordHidden, setPasswordHidden] = useState(secureTextEntry);
  const showPasswordToggle = secureTextEntry;

  const borderColor = error ? colors.danger : focused ? colors.primary : colors.line;

  return (
    <View style={[styles.wrapper, style]}>
      {label ? (
        <AppText variant="label" color={colors.inkSoft}>
          {label}
        </AppText>
      ) : null}
      <View
        style={[
          styles.field,
          multiline ? styles.fieldMultiline : null,
          { borderColor, backgroundColor: editable ? colors.surface : colors.lineSoft },
        ]}
      >
        {LeftIcon ? (
          <LeftIcon size={20} color={focused ? colors.primary : colors.mutedLight} strokeWidth={2} />
        ) : null}
        <TextInput
          testID={testID}
          value={value}
          onChangeText={onChangeText}
          placeholder={placeholder}
          placeholderTextColor={colors.mutedLight}
          style={[styles.input, multiline && numberOfLines ? { minHeight: 22 * numberOfLines } : null]}
          secureTextEntry={passwordHidden}
          keyboardType={keyboardType}
          autoCapitalize={autoCapitalize}
          autoComplete={autoComplete}
          autoCorrect={autoCorrect}
          maxLength={maxLength}
          multiline={multiline}
          numberOfLines={numberOfLines}
          editable={editable}
          onFocus={() => setFocused(true)}
          onBlur={() => setFocused(false)}
          returnKeyType={returnKeyType}
          onSubmitEditing={onSubmitEditing}
          textContentType={textContentType}
          accessibilityLabel={label ?? placeholder}
        />
        {showPasswordToggle ? (
          <Pressable
            onPress={() => setPasswordHidden((hidden) => !hidden)}
            accessibilityRole="button"
            accessibilityLabel={passwordHidden ? 'Показать пароль' : 'Скрыть пароль'}
            hitSlop={8}
            style={styles.rightIcon}
          >
            {passwordHidden ? (
              <Eye size={20} color={colors.muted} strokeWidth={2} />
            ) : (
              <EyeOff size={20} color={colors.muted} strokeWidth={2} />
            )}
          </Pressable>
        ) : null}
        {RightIcon && !showPasswordToggle ? (
          <Pressable
            onPress={onRightIconPress}
            disabled={!onRightIconPress}
            accessibilityRole="button"
            accessibilityLabel={rightLabel ?? 'Действие'}
            hitSlop={8}
            style={styles.rightIcon}
          >
            <RightIcon size={20} color={colors.muted} strokeWidth={2} />
          </Pressable>
        ) : null}
      </View>
      {error ? (
        <AppText variant="caption" color={colors.danger}>
          {error}
        </AppText>
      ) : hint ? (
        <AppText variant="caption" color={colors.muted}>
          {hint}
        </AppText>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  wrapper: {
    gap: spacing.xs + 2,
  },
  field: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
    minHeight: sizes.input,
    borderRadius: radius.md,
    borderWidth: 1.5,
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.sm,
  },
  fieldMultiline: {
    alignItems: 'flex-start',
    paddingVertical: spacing.md,
  },
  input: {
    flex: 1,
    color: colors.ink,
    fontSize: typography.body.fontSize,
    lineHeight: typography.body.lineHeight,
    paddingVertical: 0,
    minHeight: 24,
  },
  rightIcon: {
    padding: spacing.xs,
  },
});
