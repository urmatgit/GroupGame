import type { LucideIcon } from 'lucide-react-native';
import { AlertCircle, RefreshCw, WifiOff } from 'lucide-react-native';
import { StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import type { Tone } from '@/design/tokens';
import { colors, radius, spacing, tones } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { Button } from '@/components/ui/Button';
import { describeError } from '@/lib/errors';

export type EmptyStateProps = {
  title: string;
  message?: string;
  icon?: LucideIcon;
  actionLabel?: string;
  onAction?: () => void;
  style?: StyleProp<ViewStyle>;
  compact?: boolean;
};

export function EmptyState({
  title,
  message,
  icon: Icon,
  actionLabel,
  onAction,
  style,
  compact = false,
}: EmptyStateProps) {
  return (
    <View style={[styles.state, compact ? styles.compact : null, style]}>
      {Icon ? (
        <View style={styles.iconCircle}>
          <Icon size={28} color={colors.primary} strokeWidth={2} />
        </View>
      ) : null}
      <AppText variant="h3" align="center">
        {title}
      </AppText>
      {message ? (
        <AppText variant="bodySm" color={colors.muted} align="center">
          {message}
        </AppText>
      ) : null}
      {actionLabel && onAction ? (
        <View style={styles.action}>
          <Button label={actionLabel} onPress={onAction} variant="secondary" size="sm" fullWidth={false} />
        </View>
      ) : null}
    </View>
  );
}

export type ErrorStateProps = {
  error?: unknown;
  title?: string;
  message?: string;
  onRetry?: () => void;
  retryLabel?: string;
  style?: StyleProp<ViewStyle>;
  compact?: boolean;
};

export function ErrorState({
  error,
  title,
  message,
  onRetry,
  retryLabel,
  style,
  compact = false,
}: ErrorStateProps) {
  const described = error !== undefined ? describeError(error) : null;
  const network = described?.isNetworkError ?? false;
  const Icon = network ? WifiOff : AlertCircle;
  return (
    <View style={[styles.state, compact ? styles.compact : null, style]}>
      <View style={[styles.iconCircle, styles.errorIcon]}>
        <Icon size={28} color={colors.danger} strokeWidth={2} />
      </View>
      <AppText variant="h3" align="center">
        {title ?? (network ? 'Нет соединения' : 'Не удалось загрузить')}
      </AppText>
      <AppText variant="bodySm" color={colors.muted} align="center">
        {message ?? described?.message ?? 'Проверьте подключение и попробуйте снова.'}
      </AppText>
      {onRetry ? (
        <View style={styles.action}>
          <Button
            label={retryLabel ?? 'Повторить'}
            onPress={onRetry}
            variant="secondary"
            size="sm"
            icon={RefreshCw}
            fullWidth={false}
          />
        </View>
      ) : null}
    </View>
  );
}

export type NoticeProps = {
  tone?: Tone;
  title?: string;
  message?: string;
  icon?: LucideIcon;
  actionLabel?: string;
  onAction?: () => void;
  style?: StyleProp<ViewStyle>;
};

/** Инлайн-уведомление (успех/предупреждение/ошибка) без модальных окон. */
export function Notice({ tone = 'primary', title, message, icon, actionLabel, onAction, style }: NoticeProps) {
  const palette = tones[tone];
  const Icon = icon;
  return (
    <View style={[styles.notice, { backgroundColor: palette.bg, borderColor: palette.border }, style]}>
      {Icon ? <Icon size={20} color={palette.fg} strokeWidth={2.2} /> : null}
      <View style={styles.noticeBody}>
        {title ? (
          <AppText variant="bodyStrong" color={palette.fg}>
            {title}
          </AppText>
        ) : null}
        {message ? (
          <AppText variant="bodySm" color={palette.fg}>
            {message}
          </AppText>
        ) : null}
        {actionLabel && onAction ? (
          <Button
            label={actionLabel}
            onPress={onAction}
            variant="ghost"
            size="sm"
            fullWidth={false}
            style={styles.noticeAction}
          />
        ) : null}
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  state: {
    alignItems: 'center',
    justifyContent: 'center',
    paddingHorizontal: spacing.xxl,
    paddingVertical: spacing.huge,
    gap: spacing.sm,
  },
  compact: {
    paddingVertical: spacing.xxl,
  },
  iconCircle: {
    width: 64,
    height: 64,
    borderRadius: radius.pill,
    backgroundColor: colors.primary50,
    alignItems: 'center',
    justifyContent: 'center',
    marginBottom: spacing.sm,
  },
  errorIcon: {
    backgroundColor: colors.danger50,
  },
  action: {
    marginTop: spacing.md,
  },
  notice: {
    flexDirection: 'row',
    gap: spacing.sm,
    padding: spacing.md,
    borderRadius: radius.md,
    borderWidth: 1,
    alignItems: 'flex-start',
  },
  noticeBody: {
    flex: 1,
    gap: spacing.xs,
  },
  noticeAction: {
    alignSelf: 'flex-start',
    marginTop: spacing.xs,
    paddingHorizontal: 0,
    minHeight: 36,
  },
});
