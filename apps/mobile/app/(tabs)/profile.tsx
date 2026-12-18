import { LinearGradient } from 'expo-linear-gradient';
import { useRouter } from 'expo-router';
import {
  BookOpen,
  CalendarDays,
  ChevronRight,
  CreditCard,
  LifeBuoy,
  LogOut,
  MessageSquare,
  Settings,
  Star,
  UserCog,
  Volleyball,
  BarChart3,
  Bell,
} from 'lucide-react-native';
import { useState } from 'react';
import { Pressable, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { AppText } from '@/components/ui/AppText';
import { EmailConfirmationCard } from '@/components/domain/EmailConfirmationCard';
import { Avatar } from '@/components/ui/Avatar';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card, Divider } from '@/components/ui/Card';
import { ListRow, SectionHeader } from '@/components/ui/ListRow';
import { ProgressBar, StatTile } from '@/components/ui/ProgressBar';
import { RatingStars } from '@/components/ui/RatingStars';
import { Screen } from '@/components/ui/Screen';
import { ErrorState, Notice } from '@/components/ui/States';
import { Skeleton } from '@/components/ui/Skeleton';
import { colors, radius, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useAttendanceSummary, useMySubscription, useProfile } from '@/hooks/queries';
import { strings } from '@/i18n';
import { formatDateFull, formatPercent, formatRating, toDate } from '@/lib/datetime';
import { getAttendanceRateTone } from '@/lib/attendance';

export default function ProfileScreen() {
  const router = useRouter();
  const { user: authUser, logout, refreshUser } = useAuth();
  const profileQuery = useProfile();
  const attendanceQuery = useAttendanceSummary();
  const subscriptionQuery = useMySubscription();
  const hasPremium = (subscriptionQuery.data?.entitlements ?? []).some(
    (item) => item.code === 'CREATE_GAME',
  );
  const [logoutVisible, setLogoutVisible] = useState(false);
  const [loggingOut, setLoggingOut] = useState(false);

  const user = profileQuery.data ?? authUser;
  const attendance = attendanceQuery.data;

  const attendanceRate = attendance?.attendanceRate ?? user?.attendanceRate ?? 0;
  const noShowCount = attendance?.noShow ?? user?.noShowCount ?? 0;
  const gamesPlayed = attendance?.played ?? user?.gamesPlayed ?? 0;

  const handleLogout = async (): Promise<void> => {
    setLoggingOut(true);
    try {
      await logout();
      setLogoutVisible(false);
      router.replace('/login');
    } finally {
      setLoggingOut(false);
    }
  };

  const memberSince = user?.createdAt ? formatDateFull(toDate(user.createdAt)) : null;
  const sports = user?.sports ?? [];

  if (profileQuery.isLoading && !user) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <View style={styles.skeletonWrap}>
          <Skeleton height={180} borderRadius={radius.xl} />
          <Skeleton height={88} borderRadius={radius.lg} />
          <Skeleton height={160} borderRadius={radius.lg} />
        </View>
      </SafeAreaView>
    );
  }

  if (profileQuery.isError && !user) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ErrorState error={profileQuery.error} title={strings.profile.errorTitle} onRetry={() => void profileQuery.refetch()} />
      </SafeAreaView>
    );
  }

  return (
    <Screen
      scroll
      edges={['top', 'left', 'right']}
      onRefresh={() => {
        void profileQuery.refetch();
        void attendanceQuery.refetch();
      }}
      refreshing={profileQuery.isRefetching || attendanceQuery.isRefetching}
      contentContainerStyle={styles.content}
    >
      <LinearGradient
        colors={['#1E3A8A', '#2563EB']}
        start={{ x: 0, y: 0 }}
        end={{ x: 1, y: 1 }}
        style={styles.hero}
      >
        <View style={styles.heroTop}>
          <Avatar
            name={user ? `${user.firstName} ${user.lastName}` : ''}
            photoUrl={user?.photoUrl}
            size={84}
            style={styles.avatar}
          />
          <Pressable
            onPress={() => router.push('/profile/edit')}
            accessibilityRole="button"
            accessibilityLabel={strings.profile.edit}
            style={styles.editButton}
          >
            <UserCog size={20} color={colors.white} strokeWidth={2.2} />
            <AppText variant="caption" color={colors.white}>
              {strings.profile.edit}
            </AppText>
          </Pressable>
        </View>
        <View style={styles.heroText}>
          <AppText variant="h1" color={colors.white} numberOfLines={1}>
            {user ? `${user.firstName} ${user.lastName}` : strings.profile.guest}
          </AppText>
          <AppText variant="bodySm" color="rgba(255,255,255,0.85)" numberOfLines={1}>
            {user?.cityName ?? strings.profile.cityUnknown}
            {memberSince ? ` · ${strings.profile.memberSince(memberSince)}` : ''}
          </AppText>
          <View style={styles.ratingRow}>
            <RatingStars value={user?.rating ?? 0} size={16} />
            <AppText variant="bodySm" color={colors.white}>
              {user?.rating ? formatRating(user.rating) : strings.profile.noRating}
            </AppText>
            {user?.ratingCount ? (
              <AppText variant="caption" color="rgba(255,255,255,0.8)">
                {strings.game.reviewsCount(user.ratingCount)}
              </AppText>
            ) : null}
          </View>
        </View>
      </LinearGradient>

      {user && user.emailConfirmed === false ? (
        <EmailConfirmationCard
          email={user.email}
          userId={user.id}
          onConfirmed={async () => {
            await profileQuery.refetch();
            await refreshUser();
          }}
        />
      ) : null}

      <View style={styles.statsRow}>
        <StatTile label={strings.profile.statsGames} value={String(gamesPlayed)} tone="primary" />
        <StatTile label={strings.profile.statsAttendance} value={formatPercent(attendanceRate)} tone={getAttendanceRateTone(attendanceRate)} />
        <StatTile label={strings.profile.statsNoShow} value={String(noShowCount)} tone={noShowCount > 0 ? 'warning' : 'neutral'} />
        <StatTile label={strings.profile.statsRating} value={user?.rating ? formatRating(user.rating) : '—'} tone="neutral" />
        <StatTile label={strings.profile.statsReliability} value={String(user?.reliability ?? 100)} tone="neutral" />
      </View>

      {attendanceRate > 0 ? (
        <View style={styles.attendanceBlock}>
          <View style={styles.attendanceHeader}>
            <AppText variant="bodySm" color={colors.muted}>
              {strings.profile.attendanceRate}
            </AppText>
            <AppText variant="bodySm" color={colors.muted}>
              {formatPercent(attendanceRate)}
            </AppText>
          </View>
          <ProgressBar value={attendanceRate} tone={getAttendanceRateTone(attendanceRate)} />
        </View>
      ) : null}

      <Card style={styles.card}>
        <SectionHeader
          title={strings.profile.sportsTitle}
          actionLabel={strings.profile.addSports}
          onAction={() => router.push('/profile/sports')}
        />
        {sports.length === 0 ? (
          <AppText variant="bodySm" color={colors.muted}>
            {strings.profile.noSports}
          </AppText>
        ) : (
          <View style={styles.sportsList}>
            {sports.map((sport) => (
              <View key={sport.sportId} style={styles.sportRow}>
                <View style={styles.sportIcon}>
                  <Volleyball size={18} color={colors.primary} strokeWidth={2} />
                </View>
                <View style={styles.sportText}>
                  <AppText variant="bodyStrong">{sport.sportName ?? '—'}</AppText>
                  <AppText variant="caption" color={colors.muted}>
                    {sport.levelName ?? strings.common.notSet}
                  </AppText>
                </View>
              </View>
            ))}
          </View>
        )}
      </Card>

      <Card style={styles.card} padded={false}>
        <View style={styles.menuContent}>
          <ListRow
            icon={CalendarDays}
            title={strings.profile.myGames}
            onPress={() => router.push('/my-games')}
          />
          <Divider style={styles.divider} />
          <ListRow
            icon={Star}
            title={strings.profile.myReviews}
            onPress={() => router.push('/profile/reviews')}
          />
          <Divider style={styles.divider} />
          {hasPremium ? (
            <>
              <ListRow
                icon={BarChart3}
                title={strings.profile.analytics}
                onPress={() => router.push('/analytics')}
              />
              <Divider style={styles.divider} />
            </>
          ) : null}
          <ListRow
            icon={CreditCard}
            title={strings.profile.subscription}
            onPress={() => router.push('/subscription')}
          />
          <Divider style={styles.divider} />
          <ListRow
            icon={Bell}
            title={strings.profile.notificationSettings}
            onPress={() => router.push('/notification-settings')}
          />
          <Divider style={styles.divider} />
          <ListRow
            icon={Settings}
            title={strings.profile.settings}
            onPress={() => router.push('/settings')}
          />
          <Divider style={styles.divider} />
          <ListRow
            icon={LifeBuoy}
            title={strings.profile.help}
            onPress={() => router.push('/help')}
          />
          <Divider style={styles.divider} />
          <ListRow
            icon={MessageSquare}
            title={strings.complaint.title}
            onPress={() => router.push('/complaint')}
          />
        </View>
      </Card>

      <Button
        label={strings.profile.logout}
        variant="secondary"
        icon={LogOut}
        onPress={() => setLogoutVisible(true)}
        style={styles.logout}
      />

      <BottomSheet
        visible={logoutVisible}
        onClose={() => setLogoutVisible(false)}
        title={strings.profile.logoutTitle}
        subtitle={strings.profile.logoutText}
        footer={
          <>
            <Button
              label={strings.profile.logoutConfirm}
              variant="danger"
              loading={loggingOut}
              onPress={() => void handleLogout()}
            />
            <Button
              label={strings.common.cancel}
              variant="ghost"
              onPress={() => setLogoutVisible(false)}
            />
          </>
        }
      >
        <Notice tone="neutral" icon={BookOpen} message={strings.profile.logoutText} />
      </BottomSheet>
    </Screen>
  );
}

const styles = StyleSheet.create({
  screen: {
    flex: 1,
    backgroundColor: colors.bg,
  },
  content: {
    paddingHorizontal: spacing.xl,
    paddingTop: spacing.md,
    paddingBottom: spacing.huge,
    gap: spacing.md,
  },
  hero: {
    borderRadius: radius.xxl,
    padding: spacing.lg,
    gap: spacing.md,
    overflow: 'hidden',
  },
  heroTop: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    justifyContent: 'space-between',
  },
  avatar: {
    borderWidth: 3,
    borderColor: 'rgba(255,255,255,0.35)',
  },
  editButton: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.xs,
    paddingHorizontal: spacing.md,
    minHeight: 40,
    borderRadius: radius.pill,
    backgroundColor: 'rgba(255,255,255,0.16)',
  },
  heroText: {
    gap: 2,
  },
  ratingRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
    marginTop: spacing.xs,
  },
  statsRow: {
    flexDirection: 'row',
    gap: spacing.sm,
  },
  attendanceBlock: {
    gap: spacing.xs,
    paddingHorizontal: spacing.xs,
  },
  attendanceHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
  },
  card: {
    gap: spacing.sm,
  },
  menuContent: {
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.xs,
  },
  divider: {
    marginVertical: 0,
  },
  sportsList: {
    gap: spacing.sm,
  },
  sportRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  sportIcon: {
    width: 36,
    height: 36,
    borderRadius: radius.md,
    backgroundColor: colors.primary50,
    alignItems: 'center',
    justifyContent: 'center',
  },
  sportText: {
    flex: 1,
  },
  logout: {
    marginTop: spacing.sm,
  },
  skeletonWrap: {
    padding: spacing.xl,
    gap: spacing.md,
  },
});
