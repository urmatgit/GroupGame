import { useRouter } from 'expo-router';
import { MessageSquare, Star } from 'lucide-react-native';
import { useState } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { AppText } from '@/components/ui/AppText';
import { Avatar } from '@/components/ui/Avatar';
import { Button } from '@/components/ui/Button';
import { Card, Divider } from '@/components/ui/Card';
import { RatingStars } from '@/components/ui/RatingStars';
import { ScreenHeader } from '@/components/ui/Screen';
import { Skeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { colors, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useProfile, useUserRatings } from '@/hooks/queries';
import { strings } from '@/i18n';
import { formatDayMonth, formatRating, toDate } from '@/lib/datetime';

export default function ProfileReviewsScreen() {
  const router = useRouter();
  const { user } = useAuth();
  const profileQuery = useProfile();
  const profile = profileQuery.data ?? user;
  const [page, setPage] = useState(1);
  const ratingsQuery = useUserRatings(profile?.id, page);

  const ratings = ratingsQuery.data?.items ?? [];
  const totalPages = ratingsQuery.data?.totalPages ?? 1;

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader title={strings.reviews.title} subtitle={strings.profile.myReviews} onBack={() => router.back()} />
      <ScrollView contentContainerStyle={styles.content} showsVerticalScrollIndicator={false}>
        {ratingsQuery.isLoading ? (
          <View style={styles.loading}>
            <Skeleton height={96} borderRadius={16} />
            <Skeleton height={96} borderRadius={16} />
          </View>
        ) : ratingsQuery.isError ? (
          <ErrorState error={ratingsQuery.error} onRetry={() => void ratingsQuery.refetch()} />
        ) : ratings.length === 0 ? (
          <EmptyState
            icon={Star}
            title={strings.reviews.emptyTitle}
            message={strings.reviews.emptyText}
          />
        ) : (
          <>
            {ratings.map((rating, index) => {
              const created = toDate(rating.createdAt);
              return (
                <Card key={rating.id ?? `${rating.fromUserId ?? 'anon'}-${index}`} style={styles.card}>
                  <View style={styles.row}>
                    <Avatar name={rating.fromUserName ?? undefined} size={40} />
                    <View style={styles.flex}>
                      <AppText variant="bodyStrong" numberOfLines={1}>
                        {rating.fromUserName ?? strings.common.notSet}
                      </AppText>
                      <AppText variant="caption" color={colors.mutedLight}>
                        {Number.isFinite(created.getTime()) ? formatDayMonth(created) : ''}
                        {rating.gameName ? ` · ${rating.gameName}` : ''}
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
            })}
            {page < totalPages ? (
              <Button
                label={strings.reviews.loadMore}
                variant="secondary"
                icon={MessageSquare}
                loading={ratingsQuery.isFetching}
                onPress={() => setPage((current) => current + 1)}
              />
            ) : (
              <AppText variant="caption" color={colors.muted} align="center">
                {strings.reviews.avg}:{' '}
                {formatRating(
                  ratings.reduce((acc, rating) => acc + (rating.score || 0), 0) / ratings.length,
                )}
              </AppText>
            )}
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
  loading: {
    gap: spacing.md,
  },
  card: {
    gap: spacing.sm,
  },
  row: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  flex: {
    flex: 1,
    gap: 2,
  },
});
