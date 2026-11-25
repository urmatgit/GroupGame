import { useLocalSearchParams, useRouter } from 'expo-router';
import { CalendarClock, Pause, Play, Repeat, Trash2, Users } from 'lucide-react-native';
import { useState } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { GameCard } from '@/components/domain/GameCard';
import { AppText } from '@/components/ui/AppText';
import { Badge } from '@/components/ui/Badge';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { InfoRow } from '@/components/ui/ListRow';
import { ScreenHeader } from '@/components/ui/Screen';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState, Notice } from '@/components/ui/States';
import { colors, spacing } from '@/design/tokens';
import { useTemplate, useTemplateGames } from '@/hooks/queries';
import { useDeleteTemplate, usePauseTemplate } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { formatDuration, formatGameWhen, formatMoney } from '@/lib/datetime';
import { describeError } from '@/lib/errors';
import {
  describeTemplateNextOccurrence,
  describeTemplateSchedule,
  isTemplatePaused,
  normalizeTemplateStatus,
} from '@/lib/template';

export default function TemplateDetailsScreen() {
  const params = useLocalSearchParams<{ id: string }>();
  const templateId = typeof params.id === 'string' ? params.id : undefined;
  const router = useRouter();

  const templateQuery = useTemplate(templateId);
  const gamesQuery = useTemplateGames(templateId);
  const pauseMutation = usePauseTemplate(templateId);
  const deleteMutation = useDeleteTemplate(templateId);

  const [deleteVisible, setDeleteVisible] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const template = templateQuery.data;
  const games = gamesQuery.data ?? [];
  const status = normalizeTemplateStatus(template?.status);
  const paused = isTemplatePaused(template);

  const togglePause = (): void => {
    setError(null);
    pauseMutation.mutate(!paused, {
      onSuccess: () => {
        setNotice(paused ? strings.createTemplate.resume : strings.createTemplate.pause);
        void templateQuery.refetch();
      },
      onError: (mutationError) => setError(describeError(mutationError).message),
    });
  };

  const confirmDelete = (): void => {
    setError(null);
    deleteMutation.mutate(undefined, {
      onSuccess: () => {
        setDeleteVisible(false);
        router.replace('/create');
      },
      onError: (mutationError) => setError(describeError(mutationError).message),
    });
  };

  if (templateQuery.isLoading) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.create.templateTitle} onBack={() => router.back()} />
        <View style={styles.skeletonWrap}>
          <FormSkeleton />
        </View>
      </SafeAreaView>
    );
  }

  if (templateQuery.isError || !template) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.create.templateTitle} onBack={() => router.back()} />
        <ErrorState
          error={templateQuery.error}
          title={strings.createTemplate.templateNotFound}
          onRetry={() => void templateQuery.refetch()}
        />
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader title={template.name} onBack={() => router.back()} />
      <ScrollView contentContainerStyle={styles.content} showsVerticalScrollIndicator={false}>
        {notice ? <Notice tone="success" message={notice} /> : null}
        {error ? <Notice tone="danger" message={error} /> : null}

        <Card style={styles.card}>
          <View style={styles.titleRow}>
            <View style={styles.flex}>
              <AppText variant="h2" numberOfLines={2}>
                {template.name}
              </AppText>
              <AppText variant="bodySm" color={colors.muted}>
                {describeTemplateSchedule(template)}
              </AppText>
            </View>
            <Badge
              label={
                status === 'Active'
                  ? strings.createTemplate.statusActive
                  : status === 'Paused'
                    ? strings.createTemplate.statusPaused
                    : strings.createTemplate.statusArchived
              }
              tone={status === 'Active' ? 'success' : status === 'Paused' ? 'warning' : 'neutral'}
            />
          </View>

          <InfoRow
            icon={CalendarClock}
            label={strings.createTemplate.nextOccurrence}
            value={describeTemplateNextOccurrence(template)}
          />
          <InfoRow
            icon={Repeat}
            label={strings.createTemplate.generated}
            value={String(template.generatedCount ?? games.length)}
          />
          <InfoRow
            icon={Users}
            label={strings.createGame.maxPlayers}
            value={`${template.maxPlayers} ${strings.common.players}`}
          />
          <InfoRow
            label={strings.game.duration}
            value={formatDuration(template.durationMinutes)}
          />
          <InfoRow
            label={strings.game.price}
            value={formatMoney(template.priceAmount, template.currency)}
          />

          <View style={styles.actions}>
            <Button
              label={paused ? strings.createTemplate.resume : strings.createTemplate.pause}
              variant="secondary"
              icon={paused ? Play : Pause}
              loading={pauseMutation.isPending}
              onPress={togglePause}
            />
            <Button
              label={strings.common.delete}
              variant="ghost"
              icon={Trash2}
              onPress={() => setDeleteVisible(true)}
            />
          </View>
        </Card>

        <AppText variant="h3">{strings.createTemplate.generatedGames}</AppText>
        {gamesQuery.isLoading ? <FormSkeleton /> : null}
        {gamesQuery.isError ? (
          <ErrorState
            compact
            error={gamesQuery.error}
            onRetry={() => void gamesQuery.refetch()}
          />
        ) : null}
        {!gamesQuery.isLoading && games.length === 0 ? (
          <EmptyState title={strings.createTemplate.noGeneratedGames} />
        ) : null}
        {games.map((game) => (
          <GameCard
            key={game.id}
            game={game}
            onPress={() => router.push(`/game/${game.id}`)}
            showParticipation={false}
          />
        ))}
        {games.length > 0 ? (
          <AppText variant="caption" color={colors.muted} align="center">
            {formatGameWhen(games[0]?.startDateTimeUtc ?? null, games[0]?.endDateTimeUtc)}
          </AppText>
        ) : null}
      </ScrollView>

      <BottomSheet
        visible={deleteVisible}
        onClose={() => setDeleteVisible(false)}
        title={strings.createTemplate.deleteConfirmTitle}
        subtitle={strings.createTemplate.deleteConfirmText}
        footer={
          <>
            <Button
              label={deleteMutation.isPending ? strings.common.loading : strings.common.delete}
              variant="danger"
              loading={deleteMutation.isPending}
              onPress={confirmDelete}
            />
            <Button
              label={strings.common.close}
              variant="ghost"
              onPress={() => setDeleteVisible(false)}
            />
          </>
        }
      >
        <Notice tone="danger" message={strings.createTemplate.deleteConfirmText} />
      </BottomSheet>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: {
    flex: 1,
    backgroundColor: colors.bg,
  },
  skeletonWrap: {
    padding: spacing.xl,
  },
  content: {
    paddingHorizontal: spacing.xl,
    paddingBottom: spacing.huge,
    gap: spacing.md,
  },
  card: {
    gap: spacing.sm,
  },
  titleRow: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    gap: spacing.md,
  },
  flex: {
    flex: 1,
    gap: 2,
  },
  actions: {
    gap: spacing.xs,
    marginTop: spacing.xs,
  },
});
