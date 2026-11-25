import { Check, X } from 'lucide-react-native';
import type { ReactNode } from 'react';
import { Modal, Pressable, ScrollView, StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { colors, radius, shadows, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { IconButton } from '@/components/ui/IconButton';
import { strings } from '@/i18n';

export type BottomSheetProps = {
  visible: boolean;
  onClose: () => void;
  title?: string;
  subtitle?: string;
  children: ReactNode;
  footer?: ReactNode;
  showClose?: boolean;
  style?: StyleProp<ViewStyle>;
  scrollable?: boolean;
};

/** Нижняя шторка для действий и коротких форм (mobile-first паттерн). */
export function BottomSheet({
  visible,
  onClose,
  title,
  subtitle,
  children,
  footer,
  showClose = true,
  style,
  scrollable = true,
}: BottomSheetProps) {
  const insets = useSafeAreaInsets();
  return (
    <Modal
      visible={visible}
      transparent
      animationType="slide"
      onRequestClose={onClose}
      statusBarTranslucent
    >
      <View style={styles.overlay}>
        <Pressable style={styles.backdrop} onPress={onClose} accessibilityLabel={strings.common.close} />
        <View style={[styles.sheet, { paddingBottom: Math.max(insets.bottom, spacing.lg) }, style]}>
          <View style={styles.handle} />
          {title ? (
            <View style={styles.header}>
              <View style={styles.headerText}>
                <AppText variant="h3">{title}</AppText>
                {subtitle ? (
                  <AppText variant="bodySm" color={colors.muted}>
                    {subtitle}
                  </AppText>
                ) : null}
              </View>
              {showClose ? (
                <IconButton
                  icon={X}
                  accessibilityLabel={strings.common.close}
                  onPress={onClose}
                  size={36}
                  iconSize={20}
                  color={colors.muted}
                  background={colors.lineSoft}
                />
              ) : null}
            </View>
          ) : null}
          {scrollable ? (
            <ScrollView
              style={styles.body}
              contentContainerStyle={styles.bodyContent}
              keyboardShouldPersistTaps="handled"
              showsVerticalScrollIndicator={false}
            >
              {children}
            </ScrollView>
          ) : (
            <View style={[styles.body, styles.bodyContent]}>{children}</View>
          )}
          {footer ? <View style={styles.footer}>{footer}</View> : null}
        </View>
      </View>
    </Modal>
  );
}

export type SheetOptionProps = {
  title: string;
  subtitle?: string;
  selected?: boolean;
  onPress?: () => void;
  right?: ReactNode;
  destructive?: boolean;
  icon?: ReactNode;
};

export function SheetOption({
  title,
  subtitle,
  selected = false,
  onPress,
  right,
  destructive = false,
  icon,
}: SheetOptionProps) {
  return (
    <Pressable
      onPress={onPress}
      accessibilityRole="button"
      accessibilityState={{ selected }}
      style={({ pressed }) => [
        styles.option,
        selected ? styles.optionSelected : null,
        pressed ? styles.optionPressed : null,
      ]}
    >
      {icon}
      <View style={styles.optionText}>
        <AppText variant="bodyStrong" color={destructive ? colors.danger : colors.ink}>
          {title}
        </AppText>
        {subtitle ? (
          <AppText variant="bodySm" color={colors.muted}>
            {subtitle}
          </AppText>
        ) : null}
      </View>
      {selected ? <Check size={20} color={colors.primary} strokeWidth={2.6} /> : right}
    </Pressable>
  );
}

const styles = StyleSheet.create({
  overlay: {
    flex: 1,
    justifyContent: 'flex-end',
    backgroundColor: colors.overlay,
  },
  backdrop: {
    position: 'absolute',
    top: 0,
    left: 0,
    right: 0,
    bottom: 0,
  },
  sheet: {
    backgroundColor: colors.surface,
    borderTopLeftRadius: radius.xxl,
    borderTopRightRadius: radius.xxl,
    maxHeight: '88%',
    paddingTop: spacing.sm,
    ...shadows.sheet,
  },
  handle: {
    alignSelf: 'center',
    width: 40,
    height: 4,
    borderRadius: 2,
    backgroundColor: colors.line,
    marginBottom: spacing.sm,
  },
  header: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    gap: spacing.md,
    paddingHorizontal: spacing.xl,
    paddingBottom: spacing.md,
  },
  headerText: {
    flex: 1,
    gap: 2,
  },
  body: {
    flexGrow: 0,
  },
  bodyContent: {
    paddingHorizontal: spacing.xl,
    paddingBottom: spacing.md,
    gap: spacing.sm,
  },
  footer: {
    paddingHorizontal: spacing.xl,
    paddingTop: spacing.sm,
    gap: spacing.sm,
  },
  option: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
    minHeight: 52,
    paddingVertical: spacing.sm,
    paddingHorizontal: spacing.md,
    borderRadius: radius.md,
    borderWidth: 1,
    borderColor: colors.line,
    backgroundColor: colors.surface,
  },
  optionSelected: {
    borderColor: colors.primary,
    backgroundColor: colors.primary50,
  },
  optionPressed: {
    backgroundColor: colors.lineSoft,
  },
  optionText: {
    flex: 1,
    gap: 2,
  },
});
