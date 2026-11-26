import { ArrowLeft } from 'lucide-react-native';
import type { ReactNode } from 'react';
import {
  Image,
  KeyboardAvoidingView,
  Platform,
  Pressable,
  ScrollView,
  StyleSheet,
  View,
} from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { colors, radius, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { strings } from '@/i18n';

export type AuthScaffoldProps = {
  title: string;
  subtitle?: string;
  children: ReactNode;
  footer?: ReactNode;
  onBack?: () => void;
};

/** Общий каркас экранов авторизации: safe-area + скролл + клавиатура. */
export function AuthScaffold({ title, subtitle, children, footer, onBack }: AuthScaffoldProps) {
  return (
    <SafeAreaView style={styles.screen} edges={['top', 'bottom', 'left', 'right']}>
      <KeyboardAvoidingView
        style={styles.flex}
        behavior={Platform.OS === 'ios' ? 'padding' : undefined}
      >
        <ScrollView
          contentContainerStyle={styles.content}
          keyboardShouldPersistTaps="handled"
          showsVerticalScrollIndicator={false}
        >
          <View style={styles.brandRow}>
            {onBack ? (
              <Pressable
                onPress={onBack}
                accessibilityRole="button"
                accessibilityLabel={strings.common.back}
                hitSlop={8}
                style={styles.back}
              >
                <ArrowLeft size={22} color={colors.ink} strokeWidth={2.2} />
              </Pressable>
            ) : null}
            <View style={styles.logo}>
              <Image
                source={require('../../../assets/logo.png')}
                style={styles.logoImage}
                accessibilityIgnoresInvertColors
              />
            </View>
            <View style={styles.brandText}>
              <AppText variant="h3" color={colors.ink}>
                {strings.app.name}
              </AppText>
              <AppText variant="caption" color={colors.muted}>
                {strings.app.tagline}
              </AppText>
            </View>
          </View>

          <View style={styles.header}>
            <AppText variant="h1">{title}</AppText>
            {subtitle ? (
              <AppText variant="body" color={colors.muted}>
                {subtitle}
              </AppText>
            ) : null}
          </View>

          <View style={styles.form}>{children}</View>
          {footer ? <View style={styles.footer}>{footer}</View> : null}
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: {
    flex: 1,
    backgroundColor: colors.bg,
  },
  flex: {
    flex: 1,
  },
  content: {
    flexGrow: 1,
    paddingHorizontal: spacing.xl,
    paddingBottom: spacing.xxxl,
  },
  brandRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
    paddingTop: spacing.md,
    minHeight: 56,
  },
  back: {
    width: 40,
    height: 40,
    borderRadius: radius.md,
    backgroundColor: colors.surface,
    alignItems: 'center',
    justifyContent: 'center',
    borderWidth: 1,
    borderColor: colors.line,
    marginLeft: -spacing.xs,
  },
  logo: {
    width: 44,
    height: 44,
    borderRadius: radius.md,
    backgroundColor: colors.surface,
    borderWidth: 1,
    borderColor: colors.line,
    overflow: 'hidden',
    alignItems: 'center',
    justifyContent: 'center',
  },
  logoImage: {
    width: '100%',
    height: '100%',
  },
  brandText: {
    flex: 1,
    gap: 1,
  },
  header: {
    marginTop: spacing.xxl,
    gap: spacing.xs,
  },
  form: {
    marginTop: spacing.xl,
    gap: spacing.md,
  },
  footer: {
    marginTop: 'auto',
    paddingTop: spacing.xxl,
    gap: spacing.sm,
  },
});
