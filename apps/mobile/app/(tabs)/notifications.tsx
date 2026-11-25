import { useRouter } from 'expo-router';
import { Bell, CheckCheck, Settings } from 'lucide-react-native';
import { useMemo, useState } from 'react';
import { RefreshControl, SectionList, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import type { AppNotificationDto } from '@/api/types';
import { NotificationRow } from '@/components/domain/NotificationRow';
import { AppText } from '@/components/ui/AppText';
import { IconButton } from '@/components/ui/IconButton';
import { SegmentedControl } from '@/components/ui/SegmentedControl';
import { ListSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { colors, sizes, spacing } from '@/design/tokens';
import { useFlatNotifications, useNotificationsInfinite } from '@/hooks/queries';
import { useMarkNotificationRead, useReadAllNotifications } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';
import { getNotificationRoute, groupNotificationsByDay } from '@/lib/notifications';

type UnreadMode = 'all' | 'unread';

/** Уведомления с группировкой по дням, счётчиком непрочитанных и переходом в игру. */
export default function NotificationsScreen() {
  const router = useRouter();
  const [mode, setMode] = useState<UnreadMode>('all');
  const unreadOnly = mode === 'unread';
  const query = useNotificationsInfinite(unreadOnly);
  const notifications = useFlatNotifications(query);
  const markRead = useMarkNotificationRead();
  const readAll = useReadAllNotifications();

  const sections = useMemo(
    () => groupNotificationsByDay(notifications).map((group) => ({ title: group.label, data: group.items })),
    [notifications],
  );

  const openNotification = (notification: AppNotificationDto): void => {
    if (!notification.isRead) markRead.mutate(notification.id);
    const route = getNotificationRoute(notification);
    if (route) router.push(route);
  };

  const onReadAll = (): void => {
    readAll.mutate(undefined, {
      onSuccess: () => {},
    });
  };

  const header = (
    <View style={styles.header}>
      <View style={styles.titleRow}>
        <View style={styles.titleText}>
          <AppText variant="h1">{strings.notifications.title}</AppText>
          <AppText variant="bodySm" color={colors.muted}>
            {strings.notifications.subtitle}
          </AppText>
        </View>
        <IconButton
          icon={Settings}
          accessibilityLabel={strings.notifications.settings}
          onPress={() => router.push('/notification-settings')}
          background={colors.surface}
          style={styles.settingsButton}
        />
      </View>

      <SegmentedControl<UnreadMode>
        value={mode}
        onChange={setMode}
        options={[
          { value: 'all', label: strings.notifications.subtitle },
          { value: 'unread', label: strings.notifications.unread },
        ]}
      />

      <View style={styles.actionsRow}>
        <AppText variant="bodySm" color={colors.muted}>
          {notifications.length > 0 ? `${notifications.length}` : ''}
        </AppText>
        <IconButton
          icon={CheckCheck}
          accessibilityLabel={strings.notifications.markAllRead}
          onPress={onReadAll}
          size={36}
          iconSize={18}
          color={colors.primary}
          background={colors.primary50}
        />
      </View>

      {readAll.isError ? (
        <AppText variant="caption" color={colors.danger}>
          {describeError(readAll.error).message}
        </AppText>
      ) : null}
      {markRead.isError ? (
        <AppText variant="caption" color={colors.danger}>
          {describeError(markRead.error).message}
        </AppText>
      ) : null}
    </View>
  );

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <SectionList
        sections={sections}
        keyExtractor={(item) => item.id}
        ListHeaderComponent={header}
        stickySectionHeadersEnabled={false}
        renderSectionHeader={({ section }) => (
          <AppText variant="label" color={colors.muted} style={styles.sectionTitle}>
            {section.title}
          </AppText>
        )}
        renderItem={({ item }) => (
          <NotificationRow notification={item} onPress={() => openNotification(item)} />
        )}
        ItemSeparatorComponent={() => <View style={styles.separator} />}
        SectionSeparatorComponent={() => <View style={styles.sectionSeparator} />}
        contentContainerStyle={styles.content}
        showsVerticalScrollIndicator={false}
        refreshControl={
          <RefreshControl
            refreshing={query.isRefetching}
            onRefresh={() => void query.refetch()}
            tintColor={colors.primary}
            colors={[colors.primary]}
          />
        }
        onEndReachedThreshold={0.4}
        onEndReached={() => {
          if (query.hasNextPage && !query.isFetchingNextPage) void query.fetchNextPage();
        }}
        ListEmptyComponent={
          query.isLoading ? (
            <ListSkeleton count={2} />
          ) : query.isError ? (
            <ErrorState
              error={query.error}
              title={strings.notifications.errorTitle}
              onRetry={() => void query.refetch()}
            />
          ) : (
            <EmptyState
              icon={Bell}
              title={strings.notifications.emptyTitle}
              message={strings.notifications.emptyText}
            />
          )
        }
        ListFooterComponent={
          query.isFetchingNextPage ? <ListSkeleton count={1} /> : <View style={styles.footerSpace} />
        }
      />
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: {
    flex: 1,
    backgroundColor: colors.bg,
  },
  content: {
    paddingHorizontal: sizes.screenPadding,
    paddingBottom: spacing.huge,
  },
  header: {
    gap: spacing.md,
    paddingTop: spacing.md,
    paddingBottom: spacing.sm,
  },
  titleRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  titleText: {
    flex: 1,
    gap: 2,
  },
  settingsButton: {
    borderWidth: 1,
    borderColor: colors.line,
  },
  actionsRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
  },
  sectionTitle: {
    paddingTop: spacing.md,
    paddingBottom: spacing.xs,
  },
  separator: {
    height: spacing.sm,
  },
  sectionSeparator: {
    height: spacing.xs,
  },
  footerSpace: {
    height: spacing.xxl,
  },
});
