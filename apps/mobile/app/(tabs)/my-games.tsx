import { useRouter } from 'expo-router';
import { CalendarDays, Plus, UserRound } from 'lucide-react-native';
import { useMemo, useState } from 'react';
import { FlatList, RefreshControl, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import type { GameDto } from '@/api/types';
import { GameCard } from '@/components/domain/GameCard';
import { AppText } from '@/components/ui/AppText';
import { Button } from '@/components/ui/Button';
import { Chip } from '@/components/ui/Chip';
import { SegmentedControl } from '@/components/ui/SegmentedControl';
import { ListSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { colors, sizes, spacing } from '@/design/tokens';
import { useMyGames } from '@/hooks/queries';
import { strings } from '@/i18n';

type Scope = 'upcoming' | 'past';
type RoleFilter = 'all' | 'player' | 'organizer';

type GameEntry = { game: GameDto; asPlayer: boolean; asOrganizer: boolean };

/** Мои игры: предстоящие/прошедшие и роль (участник/организатор). */
export default function MyGamesScreen() {
  const router = useRouter();
  const [scope, setScope] = useState<Scope>('upcoming');
  const [roleFilter, setRoleFilter] = useState<RoleFilter>('all');

  const playerQuery = useMyGames('player', scope);
  const organizerQuery = useMyGames('organizer', scope);

  const entries = useMemo<GameEntry[]>(() => {
    const map = new Map<string, GameEntry>();
    for (const game of playerQuery.data ?? []) {
      map.set(game.id, { game, asPlayer: true, asOrganizer: false });
    }
    for (const game of organizerQuery.data ?? []) {
      const existing = map.get(game.id);
      if (existing) existing.asOrganizer = true;
      else map.set(game.id, { game, asPlayer: false, asOrganizer: true });
    }
    return Array.from(map.values());
  }, [playerQuery.data, organizerQuery.data]);

  const filtered = useMemo(() => {
    if (roleFilter === 'player') return entries.filter((entry) => entry.asPlayer);
    if (roleFilter === 'organizer') return entries.filter((entry) => entry.asOrganizer);
    return entries;
  }, [entries, roleFilter]);

  const isLoading = playerQuery.isLoading || organizerQuery.isLoading;
  const error = playerQuery.error ?? organizerQuery.error;
  const isRefreshing =
    (playerQuery.isRefetching && !playerQuery.isLoading) ||
    (organizerQuery.isRefetching && !organizerQuery.isLoading);

  const refresh = (): void => {
    void playerQuery.refetch();
    void organizerQuery.refetch();
  };

  const header = (
    <View style={styles.header}>
      <AppText variant="h1">{strings.myGames.title}</AppText>
      <AppText variant="bodySm" color={colors.muted}>
        {strings.myGames.subtitle}
      </AppText>
      <SegmentedControl<Scope>
        value={scope}
        onChange={setScope}
        options={[
          { value: 'upcoming', label: strings.myGames.upcoming },
          { value: 'past', label: strings.myGames.past },
        ]}
        style={styles.segment}
      />
      <View style={styles.chips}>
        <Chip
          label={strings.common.all}
          selected={roleFilter === 'all'}
          onPress={() => setRoleFilter('all')}
        />
        <Chip
          label={strings.myGames.asPlayer}
          selected={roleFilter === 'player'}
          onPress={() => setRoleFilter('player')}
          icon={UserRound}
        />
        <Chip
          label={strings.myGames.asOrganizer}
          selected={roleFilter === 'organizer'}
          onPress={() => setRoleFilter('organizer')}
          icon={CalendarDays}
        />
      </View>
    </View>
  );

  const empty = (): React.ReactElement => {
    if (isLoading) return <ListSkeleton count={2} />;
    if (error && filtered.length === 0) {
      return <ErrorState error={error} title={strings.myGames.errorTitle} onRetry={refresh} />;
    }
    const upcoming = scope === 'upcoming';
    return (
      <EmptyState
        icon={CalendarDays}
        title={upcoming ? strings.myGames.emptyUpcomingTitle : strings.myGames.emptyPastTitle}
        message={upcoming ? strings.myGames.emptyUpcomingText : strings.myGames.emptyPastText}
        actionLabel={upcoming ? strings.myGames.emptyAction : undefined}
        onAction={upcoming ? () => router.push('/') : undefined}
      />
    );
  };

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <FlatList
        data={filtered}
        keyExtractor={(item) => item.game.id}
        ListHeaderComponent={header}
        ListEmptyComponent={empty}
        renderItem={({ item }) => (
          <GameCard game={item.game} onPress={() => router.push(`/game/${item.game.id}`)} />
        )}
        ItemSeparatorComponent={() => <View style={styles.separator} />}
        contentContainerStyle={styles.content}
        showsVerticalScrollIndicator={false}
        refreshControl={
          <RefreshControl
            refreshing={isRefreshing}
            onRefresh={refresh}
            tintColor={colors.primary}
            colors={[colors.primary]}
          />
        }
        ListFooterComponent={
          filtered.length > 0 ? (
            <Button
              label={strings.myGames.emptyAction}
              variant="ghost"
              icon={Plus}
              onPress={() => router.push('/')}
              style={styles.footerButton}
            />
          ) : undefined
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
    gap: spacing.sm,
    paddingTop: spacing.md,
    paddingBottom: spacing.lg,
  },
  segment: {
    marginTop: spacing.sm,
  },
  chips: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
    marginTop: spacing.sm,
  },
  separator: {
    height: spacing.lg,
  },
  footerButton: {
    marginTop: spacing.xl,
  },
});
