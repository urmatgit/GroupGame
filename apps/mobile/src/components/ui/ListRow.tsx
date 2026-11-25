import type { LucideIcon } from 'lucide-react-native';
import { ChevronDown, ChevronRight } from 'lucide-react-native';
import { Pressable, StyleSheet, Switch, View, type StyleProp, type ViewStyle } from 'react-native';

import { colors, radius, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';

export type ListRowProps = {
  title: string;
  subtitle?: string;
  value?: string;
  icon?: LucideIcon;
  right?: React.ReactNode;
  onPress?: () => void;
  destructive?: boolean;
  showChevron?: boolean;
  style?: StyleProp<ViewStyle>;
};

export function ListRow({
  title,
  subtitle,
  value,
  icon: Icon,
  right,
  onPress,
  destructive = false,
  showChevron,
  style,
}: ListRowProps) {
  const chevron = showChevron ?? Boolean(onPress);
  const content = (
    <>
      {Icon ? (
        <View style={styles.iconWrap}>
          <Icon size={20} color={destructive ? colors.danger : colors.primary} strokeWidth={2.1} />
        </View>
      ) : null}
      <View style={styles.text}>
        <AppText variant="bodyStrong" color={destructive ? colors.danger : colors.ink}>
          {title}
        </AppText>
        {subtitle ? (
          <AppText variant="bodySm" color={colors.muted} numberOfLines={2}>
            {subtitle}
          </AppText>
        ) : null}
      </View>
      {value ? (
        <AppText variant="bodySm" color={colors.muted} numberOfLines={1} style={styles.value}>
          {value}
        </AppText>
      ) : null}
      {right}
      {chevron ? <ChevronRight size={18} color={colors.mutedLight} strokeWidth={2} /> : null}
    </>
  );

  if (!onPress) {
    return <View style={[styles.row, style]}>{content}</View>;
  }
  return (
    <Pressable
      onPress={onPress}
      accessibilityRole="button"
      accessibilityLabel={subtitle ? `${title}. ${subtitle}` : title}
      style={({ pressed }) => [styles.row, pressed ? styles.pressed : null, style]}
    >
      {content}
    </Pressable>
  );
}

export type SectionHeaderProps = {
  title: string;
  subtitle?: string;
  actionLabel?: string;
  onAction?: () => void;
  style?: StyleProp<ViewStyle>;
};

export function SectionHeader({ title, subtitle, actionLabel, onAction, style }: SectionHeaderProps) {
  return (
    <View style={[styles.sectionHeader, style]}>
      <View style={styles.sectionText}>
        <AppText variant="h3">{title}</AppText>
        {subtitle ? (
          <AppText variant="bodySm" color={colors.muted}>
            {subtitle}
          </AppText>
        ) : null}
      </View>
      {actionLabel && onAction ? (
        <Pressable
          onPress={onAction}
          accessibilityRole="button"
          accessibilityLabel={actionLabel}
          style={styles.sectionAction}
        >
          <AppText variant="label" color={colors.primary}>
            {actionLabel}
          </AppText>
        </Pressable>
      ) : null}
    </View>
  );
}

export type SwitchRowProps = {
  label: string;
  description?: string;
  value: boolean;
  onValueChange: (value: boolean) => void;
  disabled?: boolean;
  style?: StyleProp<ViewStyle>;
};

export function SwitchRow({ label, description, value, onValueChange, disabled = false, style }: SwitchRowProps) {
  return (
    <View style={[styles.row, style]}>
      <View style={styles.text}>
        <AppText variant="bodyStrong">{label}</AppText>
        {description ? (
          <AppText variant="bodySm" color={colors.muted}>
            {description}
          </AppText>
        ) : null}
      </View>
      <Switch
        value={value}
        onValueChange={onValueChange}
        disabled={disabled}
        trackColor={{ false: colors.line, true: colors.primary }}
        thumbColor={colors.white}
        ios_backgroundColor={colors.line}
        accessibilityLabel={label}
      />
    </View>
  );
}

export type InfoRowProps = {
  label: string;
  value: string;
  icon?: LucideIcon;
  style?: StyleProp<ViewStyle>;
};

export function InfoRow({ label, value, icon: Icon, style }: InfoRowProps) {
  return (
    <View style={[styles.infoRow, style]}>
      {Icon ? <Icon size={18} color={colors.muted} strokeWidth={2} style={styles.infoIcon} /> : null}
      <AppText variant="bodySm" color={colors.muted} style={styles.infoLabel}>
        {label}
      </AppText>
      <AppText variant="bodySm" color={colors.ink} style={styles.infoValue}>
        {value}
      </AppText>
    </View>
  );
}

export type SelectFieldProps = {
  label?: string;
  value: string;
  placeholder?: string;
  onPress?: () => void;
  error?: string | null;
  disabled?: boolean;
  style?: StyleProp<ViewStyle>;
  icon?: LucideIcon;
};

/** Поле-кнопка, открывающая нижнюю шторку с вариантами. */
export function SelectField({
  label,
  value,
  placeholder,
  onPress,
  error,
  disabled = false,
  style,
  icon: Icon,
}: SelectFieldProps) {
  const hasValue = value.length > 0;
  return (
    <View style={[styles.selectWrapper, style]}>
      {label ? (
        <AppText variant="label" color={colors.inkSoft}>
          {label}
        </AppText>
      ) : null}
      <Pressable
        onPress={disabled ? undefined : onPress}
        disabled={disabled}
        accessibilityRole="button"
        accessibilityLabel={label ?? placeholder}
        accessibilityState={{ disabled }}
        style={({ pressed }) => [
          styles.select,
          { borderColor: error ? colors.danger : colors.line },
          disabled ? styles.selectDisabled : null,
          pressed && !disabled ? styles.pressed : null,
        ]}
      >
        {Icon ? <Icon size={20} color={colors.muted} strokeWidth={2} /> : null}
        <AppText
          variant="body"
          color={hasValue ? colors.ink : colors.mutedLight}
          numberOfLines={1}
          style={styles.selectText}
        >
          {hasValue ? value : placeholder ?? ''}
        </AppText>
        <ChevronDown size={20} color={colors.muted} strokeWidth={2} />
      </Pressable>
      {error ? (
        <AppText variant="caption" color={colors.danger}>
          {error}
        </AppText>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  row: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
    minHeight: 52,
    paddingVertical: spacing.sm,
  },
  pressed: {
    opacity: 0.75,
  },
  iconWrap: {
    width: 36,
    height: 36,
    borderRadius: radius.md,
    backgroundColor: colors.primary50,
    alignItems: 'center',
    justifyContent: 'center',
  },
  text: {
    flex: 1,
    gap: 1,
  },
  value: {
    maxWidth: '40%',
  },
  sectionHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: spacing.md,
    marginBottom: spacing.sm,
  },
  sectionText: {
    flex: 1,
    gap: 2,
  },
  sectionAction: {
    paddingVertical: spacing.xs,
    paddingHorizontal: spacing.sm,
  },
  infoRow: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    gap: spacing.sm,
    paddingVertical: spacing.xs,
  },
  infoIcon: {
    marginTop: 1,
  },
  infoLabel: {
    width: 120,
  },
  infoValue: {
    flex: 1,
  },
  selectWrapper: {
    gap: spacing.xs + 2,
  },
  select: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
    minHeight: 52,
    borderRadius: radius.md,
    borderWidth: 1.5,
    paddingHorizontal: spacing.md,
    backgroundColor: colors.surface,
  },
  selectDisabled: {
    opacity: 0.6,
  },
  selectText: {
    flex: 1,
  },
});
