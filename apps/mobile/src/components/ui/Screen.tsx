import { ArrowLeft } from 'lucide-react-native';
import type { ReactNode } from 'react';
import {
  RefreshControl,
  ScrollView,
  StyleSheet,
  View,
  type ScrollViewProps,
  type StyleProp,
  type ViewStyle,
} from 'react-native';
import { SafeAreaView, type Edge } from 'react-native-safe-area-context';

import { colors, sizes, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { IconButton } from '@/components/ui/IconButton';
import { strings } from '@/i18n';

export type ScreenProps = {
  children: ReactNode;
  header?: ReactNode;
  footer?: ReactNode;
  scroll?: boolean;
  style?: StyleProp<ViewStyle>;
  contentContainerStyle?: StyleProp<ViewStyle>;
  edges?: Edge[];
  refreshing?: boolean;
  onRefresh?: () => void;
  keyboardShouldPersistTaps?: ScrollViewProps['keyboardShouldPersistTaps'];
  testID?: string;
};

/** Каркас экрана: safe-area, фон, опциональный скролл и нижняя панель. */
export function Screen({
  children,
  header,
  footer,
  scroll = false,
  style,
  contentContainerStyle,
  edges = ['top', 'left', 'right'],
  refreshing,
  onRefresh,
  keyboardShouldPersistTaps = 'handled',
  testID,
}: ScreenProps) {
  const refreshControl =
    typeof onRefresh === 'function' ? (
      <RefreshControl
        refreshing={refreshing ?? false}
        onRefresh={onRefresh}
        tintColor={colors.primary}
        colors={[colors.primary]}
      />
    ) : undefined;

  return (
    <SafeAreaView style={[styles.screen, style]} edges={edges} testID={testID}>
      {header}
      {scroll ? (
        <ScrollView
          contentContainerStyle={[styles.scrollContent, contentContainerStyle]}
          keyboardShouldPersistTaps={keyboardShouldPersistTaps}
          refreshControl={refreshControl}
          showsVerticalScrollIndicator={false}
        >
          {children}
        </ScrollView>
      ) : (
        <View style={styles.content}>{children}</View>
      )}
      {footer}
    </SafeAreaView>
  );
}

export type ScreenHeaderProps = {
  title: string;
  subtitle?: string;
  onBack?: () => void;
  right?: ReactNode;
  large?: boolean;
  style?: StyleProp<ViewStyle>;
};

export function ScreenHeader({ title, subtitle, onBack, right, large = false, style }: ScreenHeaderProps) {
  return (
    <View style={[styles.header, style]}>
      <View style={styles.headerTop}>
        {onBack ? (
          <IconButton
            icon={ArrowLeft}
            accessibilityLabel={strings.common.back}
            onPress={onBack}
            size={sizes.tap}
            background={colors.surface}
            style={styles.back}
          />
        ) : null}
        <View style={styles.headerText}>
          <AppText variant={large ? 'h1' : 'h2'} numberOfLines={1}>
            {title}
          </AppText>
          {subtitle ? (
            <AppText variant="bodySm" color={colors.muted} numberOfLines={2}>
              {subtitle}
            </AppText>
          ) : null}
        </View>
        {right ? <View style={styles.right}>{right}</View> : null}
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  screen: {
    flex: 1,
    backgroundColor: colors.bg,
  },
  content: {
    flex: 1,
  },
  scrollContent: {
    paddingBottom: spacing.xxxl,
  },
  header: {
    paddingHorizontal: sizes.screenPadding,
    paddingTop: spacing.md,
    paddingBottom: spacing.md,
  },
  headerTop: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  back: {
    marginLeft: -spacing.sm,
  },
  headerText: {
    flex: 1,
    gap: 2,
  },
  right: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
  },
});
