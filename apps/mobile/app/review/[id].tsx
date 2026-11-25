import { useLocalSearchParams, useRouter } from 'expo-router';
import { Star } from 'lucide-react-native';
import { useState } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { AppText } from '@/components/ui/AppText';
import { Avatar } from '@/components/ui/Avatar';
import { Button } from '@/components/ui/Button';
import { Card, Divider } from '@/components/ui/Card';
import { ScreenHeader } from '@/components/ui/Screen';
import { SegmentedControl } from '@/components/ui/SegmentedControl';
import { Skeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState, Notice } from '@/components/ui/States';
import { RatingStars } from '@/components/ui/RatingStars';
import { TextField } from '@/components/ui/TextField';
import { colors, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useGame, useGameParticipants, useGameRatings } from '@/hooks/queries';
import { useSubmitRatings } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { formatDayMonth, formatRating, toDate } from '@/lib/datetime';
import { describeError } from '@/lib/errors';
import { buildRatingsRequest, countRated } from '@/lib/rating';
import { canRateGame } from '@/lib/participation';
import { isValid, validateRatingsForm } from '@/lib/validators';

type Tab = 'rate' | 'reviews';

export default function GameReviewsScreen() {
  const params = useLocalSearchParams<{ id: string }>();
  const gameId = typeof params.id === 'string' ? params.id : undefined;
  const router = useRouter();
  const { user } = useAuth();

  const gameQuery = useGame(gameId);
  const participantsQuery = useGameParticipants(gameId);
  const ratingsQuery = useGameRatings(gameId);
  const mutation = useSubmitRatings(gameId);

  const [tab, setTab] = useState<Tab>('rate');
  const [scores, setScores] = useState<Record<string, number>>({});
  const [comment, setComment] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [serverError, setServerError] = useState<string | null>(null);
  const [success, setSuccess] = useState(false);

  const game = gameQuery.data;
  const participants = (participantsQuery.data?.main ?? []).filter(
    (participant) => participant.userId !== user?.id,
  );
  const ratings = ratingsQuery.data ?? [];
  const rateAvailability = game ? canRateGame(game, user?.id) : { allowed: false, reason: strings.reviews.notAvailable };

  const submit = (): void => {
    const nextErrors = validateRatingsForm({ scores, comment });
    setErrors(nextErrors);
    setServerError(null);
    setSuccess(false);
    if (!isValid(nextErrors)) return;
    mutation.mutate(buildRatingsRequest(scores, comment), {
      onSuccess: () => {
        setSuccess(true);
        setScores({});
        setComment('');
        void ratingsQuery.refetch();
      },
      onError: (error) => setServerError(describeError(error).message),
    });
  };

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.reviews.title}
        subtitle={game?.name}
        onBack={() => router.back()}
      />
      <ScrollView
        contentContainerStyle={styles.content}
        showsVerticalScrollIndicator={false}
        keyboardShouldPersistTaps="handled"
      >
        <SegmentedControl<Tab>
          value={tab}
          onChange={setTab}
          options={[
            { value: 'rate', label: strings.reviews.rateTitle },
            { value: 'reviews', label: strings.reviews.reviewsTitle },
          ]}
        />

        {tab === 'rate' ? (
          <>
            <Card style={styles.card}>
              <AppText variant="h3">{strings.reviews.rateTitle}</AppText>
              <AppText variant="bodySm" color={colors.muted}>
                {rateAvailability.allowed
                  ? strings.reviews.subtitle
                  : rateAvailability.reason ?? strings.reviews.notAvailable}
              </AppText>
            </Card>

            {!rateAvailability.allowed ? (
              <Notice tone="warning" message={rateAvailability.reason ?? strings.reviews.notAvailable} />
            ) : null}

            {participants.length === 0 ? (
              <EmptyState
                icon={Star}
                title={strings.reviews.noOneToRate}
                message={strings.reviews.noOneToRateText}
              />
            ) : (
              participants.map((participant) => (
                <Card key={participant.userId} style={styles.participantCard}>
                  <View style={styles.participantRow}>
                    <Avatar
                      name={participant.displayName}
                      photoUrl={participant.photoUrl}
                      size={40}
                    />
                    <View style={styles.flex}>
                      <AppText variant="bodyStrong" numberOfLines={1}>
                        {participant.displayName}
                      </AppText>
                      <AppText variant="caption" color={colors.muted}>
                        {strings.reviews.yourRating}
                      </AppText>
                    </View>
                    <RatingStars
                      value={scores[participant.userId] ?? 0}
                      size={24}
                      onChange={(value) =>
                        setScores((current) => ({ ...current, [participant.userId]: value }))
                      }
                      accessibilityLabel={`${strings.reviews.score}: ${participant.displayName}`}
                    />
                  </View>
                </Card>
              ))
            )}

            {errors.scores ? (
              <AppText variant="caption" color={colors.danger}>
                {errors.scores}
              </AppText>
            ) : null}

            <TextField
              label={strings.reviews.comment}
              value={comment}
              onChangeText={setComment}
              placeholder={strings.reviews.commentPlaceholder}
              multiline
              numberOfLines={4}
              error={errors.comment}
            />

            {serverError ? <Notice tone="danger" message={serverError} /> : null}
            {success ? (
              <Notice
                tone="success"
                title={strings.reviews.successTitle}
                message={strings.reviews.successText}
              />
            ) : null}

            <Button
              label={mutation.isPending ? strings.reviews.submitting : strings.reviews.submit}
              icon={Star}
              loading={mutation.isPending}
              disabled={!rateAvailability.allowed || countRated(scores) === 0}
              onPress={submit}
            />
          </>
        ) : (
          <>
            {ratingsQuery.isLoading ? <Skeleton height={120} /> : null}
            {ratingsQuery.isError ? (
              <ErrorState
                error={ratingsQuery.error}
                onRetry={() => void ratingsQuery.refetch()}
              />
            ) : null}
            {!ratingsQuery.isLoading && ratings.length === 0 ? (
              <EmptyState
                icon={Star}
                title={strings.reviews.emptyTitle}
                message={strings.reviews.emptyText}
              />
            ) : (
              ratings.map((rating, index) => {
                const created = toDate(rating.createdAt);
                return (
                  <Card key={`${rating.fromUserId ?? 'anon'}-${index}`} style={styles.card}>
                    <View style={styles.reviewHeader}>
                      <View style={styles.flex}>
                        <AppText variant="bodyStrong">
                          {rating.fromUserName ?? strings.common.notSet}
                        </AppText>
                        <AppText variant="caption" color={colors.mutedLight}>
                          {Number.isFinite(created.getTime()) ? formatDayMonth(created) : ''}
                        </AppText>
                      </View>
                      {rating.isRevealed === false ? (
                        <AppText variant="caption" color={colors.muted}>
                          {strings.reviews.hidden}
                        </AppText>
                      ) : (
                        <RatingStars value={rating.score} size={16} showValue />
                      )}
                    </View>
                    {rating.comment ? (
                      <>
                        <Divider />
                        <AppText variant="bodySm" color={colors.inkSoft}>
                          {rating.comment}
                        </AppText>
                      </>
                    ) : null}
                  </Card>
                );
              })
            )}
            {ratings.length > 0 ? (
              <AppText variant="caption" color={colors.muted} align="center">
                {strings.reviews.avg}:{' '}
                {formatRating(
                  ratings.reduce((acc, rating) => acc + (rating.score || 0), 0) / ratings.length,
                )}
              </AppText>
            ) : null}
          </>
        )}
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: {
    flex: 1,
    backgroundColor: colors.bg,
  },
  content: {
    paddingHorizontal: spacing.xl,
    paddingBottom: spacing.huge,
    gap: spacing.md,
  },
  card: {
    gap: spacing.sm,
  },
  participantCard: {
    paddingVertical: spacing.md,
  },
  participantRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  flex: {
    flex: 1,
    gap: 2,
  },
  reviewHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
});
