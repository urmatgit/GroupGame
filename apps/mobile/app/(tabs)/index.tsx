import { useRouter } from 'expo-router';
import { CalendarDays, Funnel, Sparkles } from 'lucide-react-native';
import { useMemo } from 'react';
import { FlatList, RefreshControl, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { Avatar } from '@/components/ui/Avatar';
import { AppText } from '@/components/ui/AppText';
import { Chip } from '@/components/ui/Chip';
import { GameCard } from '@/components/domain/GameCard';
import { ListSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { SearchBar } from '@/components/ui/SearchBar';
import { colors, sizes, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useFlatGames, useGamesInfinite, useSports } from '@/hooks/queries';
import { strings } from '@/i18n';
import { getQuickDateRange } from '@/lib/filters';
import { useFilters } from '@/state/FilterContext';

/** Лента игр — главный экран: спортивные чипы, быстрые фильтры, карточки игр. */
export default function FeedScreen() {
  const router = useRouter();
  const { user } = useAuth();
  const { filters, updateFilters, resetFilters } = useFilters();
  const { data: sports = [] } = useSports();
  const gamesQuery = useGamesInfinite(filters);
  const games = useFlatGames(gamesQuery);

  const totalCount = gamesQuery.data?.pages[0]?.totalCount ?? games.length;
  const isFiltered = Boolean(
    filters.sportId ||
      filters.freeOnly ||
      filters.status ||
      filters.dateFrom ||
      filters.dateTo ||
      filters.query ||
      filters.format,
  );

  const quickDate = useMemo(() => getQuickDateRange('today'), []);
  const weekendDate = useMemo(() => getQuickDateRange('weekend'), []);

  const header = (
    <View style={styles.header}>
      <View style={styles.greetingRow}>
        <View style={styles.greetingText}>
          <AppText variant="bodySm" color={colors.muted}>
            {strings.feed.title}
          </AppText>
          <AppText variant="h1">
            {user?.firstName ? strings.feed.greeting(user.firstName) : strings.app.name}
          </AppText>
          <AppText variant="bodySm" color={colors.muted}>
            {strings.feed.subtitle}
          </AppText>
        </View>
        <Avatar
          name={user ? `${user.firstName} ${user.lastName}` : ''}
          photoUrl={user?.photoUrl}
          size={52}
        />
      </View>

      <SearchBar
        value={filters.query}
        onPress={() => router.push('/search')}
        onFilterPress={() => router.push('/search')}
        activeFilters={isFiltered ? 1 : 0}
        style={styles.search}
      />

      <FlatList
        horizontal
        data={[{ id: 'all', name: strings.common.allSports }, ...sports]}
        keyExtractor={(item) => item.id}
        showsHorizontalScrollIndicator={false}
        contentContainerStyle={styles.chipsRow}
        renderItem={({ item }) => (
          <Chip
            label={item.name}
            selected={filters.sportId === item.id || (item.id === 'all' && !filters.sportId)}
            onPress={() =>
              updateFilters({ sportId: item.id === 'all' ? null : item.id, levelId: null })
            }
          />
        )}
      />

      <FlatList
        horizontal
        data={[
          { key: 'format-all', label: strings.filters.allFormats, format: '' },
          { key: 'format-game', label: strings.formats.Game, format: 'Game' },
          { key: 'format-training', label: strings.formats.Training, format: 'Training' },
          { key: 'format-leisure', label: strings.formats.Leisure, format: 'Leisure' },
          { key: 'format-meetup', label: strings.formats.Meetup, format: 'Meetup' },
        ]}
        keyExtractor={(item) => item.key}
        showsHorizontalScrollIndicator={false}
        contentContainerStyle={styles.chipsRow}
        renderItem={({ item }) => (
          <Chip
            label={item.label}
            selected={filters.format === item.format}
            onPress={() => updateFilters({ format: item.format as typeof filters.format })}
          />
        )}
      />

      <FlatList
        horizontal
        data={[
          {
            key: 'free',
            label: strings.feed.freeOnly,
            selected: filters.freeOnly,
            onPress: () => updateFilters({ freeOnly: !filters.freeOnly }),
          },
          {
            key: 'places',
            label: strings.feed.hasPlaces,
            selected: filters.status === 'Open',
            onPress: () =>
              updateFilters({ status: filters.status === 'Open' ? '' : 'Open' }),
          },
          {
            key: 'today',
            label: strings.feed.today,
            selected: filters.dateFrom === quickDate.dateFrom && filters.dateTo === quickDate.dateTo,
            onPress: () =>
              updateFilters({
                dateFrom:
                  filters.dateFrom === quickDate.dateFrom && filters.dateTo === quickDate.dateTo
                    ? null
                    : quickDate.dateFrom,
                dateTo:
                  filters.dateFrom === quickDate.dateFrom && filters.dateTo === quickDate.dateTo
                    ? null
                    : quickDate.dateTo,
              }),
          },
          {
            key: 'weekend',
            label: strings.feed.weekend,
            selected: filters.dateFrom === weekendDate.dateFrom,
            onPress: () =>
              updateFilters({
                dateFrom: filters.dateFrom === weekendDate.dateFrom ? null : weekendDate.dateFrom,
                dateTo: filters.dateFrom === weekendDate.dateFrom ? null : weekendDate.dateTo,
              }),
          },
        ]}
        keyExtractor={(item) => item.key}
        showsHorizontalScrollIndicator={false}
        contentContainerStyle={styles.chipsRow}
        renderItem={({ item }) => (
          <Chip
            label={item.label}
            selected={item.selected}
            onPress={item.onPress}
            icon={item.key === 'free' ? Sparkles : item.key === 'places' ? CalendarDays : Funnel}
          />
        )}
      />

      <View style={styles.sectionRow}>
        <AppText variant="h3">{strings.feed.upcomingTitle}</AppText>
        <AppText variant="bodySm" color={colors.muted}>
          {strings.feed.found(totalCount)}
        </AppText>
      </View>
    </View>
  );

  const listEmpty = (): React.ReactElement => {
    if (gamesQuery.isLoading) return <ListSkeleton count={3} />;
    if (gamesQuery.isError) {
      return (
        <ErrorState
          error={gamesQuery.error}
          title={strings.feed.errorTitle}
          onRetry={() => void gamesQuery.refetch()}
        />
      );
    }
    return (
      <EmptyState
        icon={CalendarDays}
        title={strings.feed.emptyTitle}
        message={strings.feed.emptyText}
        actionLabel={isFiltered ? strings.feed.emptyAction : undefined}
        onAction={isFiltered ? resetFilters : undefined}
      />
    );
  };

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <FlatList
        data={games}
        keyExtractor={(item) => item.id}
        renderItem={({ item }) => (
          <GameCard game={item} onPress={() => router.push(`/game/${item.id}`)} />
        )}
        ListHeaderComponent={header}
        ListEmptyComponent={listEmpty}
        ItemSeparatorComponent={() => <View style={styles.separator} />}
        ListFooterComponent={
          gamesQuery.isFetchingNextPage ? (
            <View style={styles.footer}>
              <ListSkeleton count={1} />
            </View>
          ) : games.length > 0 ? (
            <AppText variant="caption" color={colors.mutedLight} align="center" style={styles.endText}>
              {strings.feed.noMoreGames}
            </AppText>
          ) : undefined
        }
        contentContainerStyle={styles.listContent}
        showsVerticalScrollIndicator={false}
        onEndReachedThreshold={0.4}
        onEndReached={() => {
          if (gamesQuery.hasNextPage && !gamesQuery.isFetchingNextPage) {
            void gamesQuery.fetchNextPage();
          }
        }}
        refreshControl={
          <RefreshControl
            refreshing={gamesQuery.isRefetching && !gamesQuery.isFetchingNextPage}
            onRefresh={() => void gamesQuery.refetch()}
            tintColor={colors.primary}
            colors={[colors.primary]}
          />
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
  listContent: {
    paddingHorizontal: sizes.screenPadding,
    paddingBottom: spacing.huge,
  },
  header: {
    gap: spacing.md,
    paddingTop: spacing.md,
    paddingBottom: spacing.sm,
  },
  greetingRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  greetingText: {
    flex: 1,
    gap: 2,
  },
  search: {
    marginTop: spacing.xs,
  },
  chipsRow: {
    gap: spacing.sm,
    paddingVertical: spacing.xs,
  },
  sectionRow: {
    flexDirection: 'row',
    alignItems: 'baseline',
    justifyContent: 'space-between',
    marginTop: spacing.sm,
    marginBottom: spacing.xs,
  },
  separator: {
    height: spacing.lg,
  },
  footer: {
    paddingVertical: spacing.lg,
  },
  endText: {
    paddingVertical: spacing.xl,
  },
});
