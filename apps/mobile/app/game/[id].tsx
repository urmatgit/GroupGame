import { LinearGradient } from 'expo-linear-gradient';
import { useLocalSearchParams, useRouter } from 'expo-router';
import {
  ArrowLeft,
  CalendarDays,
  ChevronLeft,
  ChevronRight,
  Clock,
  MapPin,
  Share2,
  Star,
  Users,
  Wallet,
} from 'lucide-react-native';
import * as ImagePicker from 'expo-image-picker';
import { useMemo, useState } from 'react';
import {
  Image,
  Linking,
  Modal,
  Pressable,
  ScrollView,
  Share,
  StyleSheet,
  View,
} from 'react-native';
import { SafeAreaView, useSafeAreaInsets } from 'react-native-safe-area-context';

import type { ParticipationDto } from '@/api/types';
import { Avatar } from '@/components/ui/Avatar';
import { AppText } from '@/components/ui/AppText';
import { Badge, GameStatusBadge, ParticipationBadge } from '@/components/ui/Badge';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card, Divider } from '@/components/ui/Card';
import { IconButton } from '@/components/ui/IconButton';
import { InfoRow } from '@/components/ui/ListRow';
import { ProgressBar } from '@/components/ui/ProgressBar';
import { RatingStars } from '@/components/ui/RatingStars';
import { TournamentTeamsCard } from '@/components/domain/TournamentTeamsCard';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { ErrorState, Notice } from '@/components/ui/States';
import { Stepper } from '@/components/ui/Stepper';
import { TextField } from '@/components/ui/TextField';
import { colors, radius, shadows, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useGame, useGameParticipants } from '@/hooks/queries';
import { useJoinGame, useLeaveGame, useUploadGamePhoto } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { formatDateTime, formatDuration, formatGameWhen, formatMoney } from '@/lib/datetime';
import { resolveMediaUrl } from '@/lib/media';
import { describeError } from '@/lib/errors';
import {
  canRateGame,
  formatOccupancyLabel,
  getCancellationDeadline,
  getGameShareMessage,
  getHoursLeftLabel,
  getJoinResultMessage,
  getOccupancy,
  getPrimaryAction,
  getVisibilityLabel,
  isOrganizer,
  normalizeGameStatus,
} from '@/lib/participation';
import { getSportIcon, getSportVisual } from '@/lib/sport';

type SheetKind = 'none' | 'join' | 'joinSuccess' | 'leave' | 'leaveSuccess';

export default function GameDetailsScreen() {
  const params = useLocalSearchParams<{ id: string }>();
  const gameId = typeof params.id === 'string' ? params.id : undefined;
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const { user } = useAuth();

  const gameQuery = useGame(gameId);
  const participantsQuery = useGameParticipants(gameId);
  const joinMutation = useJoinGame(gameId);
  const leaveMutation = useLeaveGame(gameId);
  const uploadPhotoMutation = useUploadGamePhoto(gameId);

  const [sheet, setSheet] = useState<SheetKind>('none');
  const [leaveReason, setLeaveReason] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);
  const [joinResult, setJoinResult] = useState<ParticipationDto | null>(null);
  const [photoIndex, setPhotoIndex] = useState<number | null>(null);
  const [photoError, setPhotoError] = useState<string | null>(null);
  const [joinSize, setJoinSize] = useState(1);

  const game = gameQuery.data;
  const participants = participantsQuery.data;
  const now = useMemo(() => new Date(), [game?.id, game?.status, game?.myParticipation?.status]);

  if (gameQuery.isLoading) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <View style={styles.floatingHeader}>
          <IconButton
            icon={ArrowLeft}
            accessibilityLabel={strings.common.back}
            onPress={() => router.back()}
            background="rgba(255,255,255,0.9)"
          />
        </View>
        <View style={styles.skeletonWrap}>
          <FormSkeleton />
        </View>
      </SafeAreaView>
    );
  }

  if (gameQuery.isError || !game) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <View style={styles.floatingHeader}>
          <IconButton
            icon={ArrowLeft}
            accessibilityLabel={strings.common.back}
            onPress={() => router.back()}
            background={colors.surface}
          />
        </View>
        <ErrorState
          error={gameQuery.error}
          title={strings.game.notFoundTitle}
          message={strings.game.notFoundText}
          onRetry={() => void gameQuery.refetch()}
        />
      </SafeAreaView>
    );
  }

  const visual = getSportVisual(game.sportName ?? game.name);
  const SportIcon = getSportIcon(game.sportName ?? game.name);
  const status = normalizeGameStatus(game.status);
  const occupancy = getOccupancy(game);
  const contactConfirmed = !user || user.emailConfirmed !== false || user.phoneConfirmed === true;
  const action = user
    ? getPrimaryAction(game, user.id, now)
    : { kind: 'join' as const, label: strings.game.loginToJoin, disabled: false };
  const canManage = isOrganizer(game, user?.id);

  const pickGamePhoto = async (): Promise<void> => {
    setPhotoError(null);
    const permission = await ImagePicker.requestMediaLibraryPermissionsAsync();
    if (!permission.granted) {
      setPhotoError(strings.game.photoPermission);
      return;
    }
    const result = await ImagePicker.launchImageLibraryAsync({
      mediaTypes: ['images'],
      quality: 0.8,
    });
    if (result.canceled) return;
    const asset = result.assets[0];
    if (!asset) return;
    const formData = new FormData();
    formData.append(
      'file',
      {
        uri: asset.uri,
        name: asset.fileName ?? 'game-photo.jpg',
        type: asset.mimeType ?? 'image/jpeg',
      } as unknown as Blob,
    );
    uploadPhotoMutation.mutate(formData, {
      onError: (error) => setPhotoError(describeError(error).message),
    });
  };
  const rating = canRateGame(game, user?.id, now, user?.emailConfirmed !== false);
  const myParticipation = game.myParticipation;
  const mainParticipants = participants?.main ?? [];
  const deadline = getCancellationDeadline(game);
  const deadlineHours = Number(game.cancellationDeadlineHours ?? 3);
  const organizer = game.organizer;
  const hoursLeft = getHoursLeftLabel(game, now);
  const venueLabel = game.venueName ?? game.address ?? strings.game.venueNotSet;
  const photos = game.photos ?? [];

  const openMap = (): void => {
    if (typeof game.latitude === 'number' && typeof game.longitude === 'number') {
      void Linking.openURL(`https://maps.google.com/?q=${game.latitude},${game.longitude}`);
    } else if (game.address) {
      void Linking.openURL(`https://maps.google.com/?q=${encodeURIComponent(game.address)}`);
    }
  };

  const shareGame = (): void => {
    void Share.share({ message: getGameShareMessage(game) });
  };

  const primaryAction = (): void => {
    setActionError(null);
    if (!user) {
      router.push('/login');
      return;
    }
    if (!contactConfirmed) {
      setActionError(strings.game.contactNotConfirmed);
      return;
    }
    if (action.kind === 'manage') {
      router.push(`/game/${game.id}/manage`);
      return;
    }
    if (action.kind === 'join' || action.kind === 'waitlist') {
      setJoinSize(1);
      setSheet('join');
      return;
    }
    if (action.kind === 'leave') {
      setLeaveReason('');
      setSheet('leave');
    }
  };

  const confirmJoin = (): void => {
    setActionError(null);
    joinMutation.mutate(joinSize - 1, {
      onSuccess: (result) => {
        setJoinResult(result);
        setSheet('joinSuccess');
        void gameQuery.refetch();
        void participantsQuery.refetch();
      },
      onError: (error) => setActionError(describeError(error).message),
    });
  };

  const confirmLeave = (): void => {
    setActionError(null);
    leaveMutation.mutate(
      { reason: leaveReason.trim() || undefined },
      {
        onSuccess: () => {
          setSheet('leaveSuccess');
          void gameQuery.refetch();
          void participantsQuery.refetch();
        },
        onError: (error) => setActionError(describeError(error).message),
      },
    );
  };

  const isCompleted = status === 'Completed';

  return (
    <SafeAreaView style={styles.screen} edges={['left', 'right']}>
      <ScrollView
        contentContainerStyle={[styles.content, { paddingBottom: 120 + insets.bottom }]}
        showsVerticalScrollIndicator={false}
      >
        <LinearGradient
          colors={[visual.gradient[0], visual.gradient[1]]}
          start={{ x: 0, y: 0 }}
          end={{ x: 1, y: 1 }}
          style={[styles.hero, { paddingTop: insets.top + spacing.md }]}
        >
          <SportIcon size={150} color="rgba(255,255,255,0.16)" strokeWidth={1} style={styles.watermark} />
          <View style={styles.heroActions}>
            <IconButton
              icon={ArrowLeft}
              accessibilityLabel={strings.common.back}
              onPress={() => router.back()}
              background="rgba(255,255,255,0.18)"
              color={colors.white}
            />
            <View style={styles.heroActionsRight}>
              <IconButton
                icon={Share2}
                accessibilityLabel={strings.game.share}
                onPress={shareGame}
                background="rgba(255,255,255,0.18)"
                color={colors.white}
              />
            </View>
          </View>

          <View style={styles.heroContent}>
            <View style={styles.heroBadges}>
              <GameStatusBadge status={game.status} />
              {hoursLeft && status === 'Open' ? (
                <Badge label={hoursLeft} tone="dark" />
              ) : null}
            </View>
            <AppText variant="h1" color={colors.white} numberOfLines={3}>
              {game.name}
            </AppText>
            <View style={styles.heroMeta}>
              <CalendarDays size={16} color="rgba(255,255,255,0.95)" strokeWidth={2.2} />
              <AppText variant="bodyStrong" color={colors.white} style={styles.flex}>
                {formatGameWhen(game.startDateTimeUtc, game.endDateTimeUtc)}
              </AppText>
            </View>
            <View style={styles.heroMeta}>
              <MapPin size={16} color="rgba(255,255,255,0.95)" strokeWidth={2.2} />
              <AppText variant="bodySm" color="rgba(255,255,255,0.92)" style={styles.flex} numberOfLines={2}>
                {venueLabel}
                {game.address && game.venueName ? ` · ${game.address}` : ''}
              </AppText>
            </View>
          </View>
        </LinearGradient>

        <View style={styles.body}>
          <View style={styles.badgeRow}>
            <Badge label={game.sportName ?? strings.common.allSports} tone="primary" />
            {game.levelName ? <Badge label={game.levelName} tone="neutral" /> : null}
            <Badge label={getVisibilityLabel(game.visibility)} tone="neutral" />
          </View>

          {canManage ? (
            <Button
              label={strings.game.addPhoto}
              variant="secondary"
              size="sm"
              loading={uploadPhotoMutation.isPending}
              onPress={pickGamePhoto}
            />
          ) : null}
          {photoError ? <Notice tone="danger" message={photoError} /> : null}

          {photos.length > 0 ? (
            <ScrollView
              horizontal
              showsHorizontalScrollIndicator={false}
              contentContainerStyle={styles.gallery}
            >
              {photos.map((photo, index) => (
                <Pressable
                  key={photo.id}
                  onPress={() => setPhotoIndex(index)}
                  accessibilityRole="imagebutton"
                  accessibilityLabel={strings.game.openPhoto}
                  style={styles.galleryItem}
                >
                  <Image
                    source={{ uri: resolveMediaUrl(photo.url) ?? '' }}
                    style={styles.galleryImage}
                    resizeMode="cover"
                  />
                  {photo.isCover ? <Badge label={strings.game.coverLabel} tone="primary" /> : null}
                </Pressable>
              ))}
            </ScrollView>
          ) : null}

          {action.kind === 'none' && action.helper ? (
            <Notice
              tone={status === 'Cancelled' ? 'danger' : 'warning'}
              message={action.helper}
            />
          ) : null}

          {isCompleted && myParticipation?.status === 'Main' && user?.emailConfirmed === false ? (
            <Notice tone="warning" message={strings.reviews.emailNotConfirmed} />
          ) : null}

          {user && !contactConfirmed ? (
            <Notice tone="warning" message={strings.game.contactNotConfirmed} />
          ) : null}

          <Card style={styles.organizerCard}>
            <AppText variant="caption" color={colors.muted}>
              {strings.game.organizer}
            </AppText>
            <View style={styles.organizerRow}>
              <Avatar name={organizer?.displayName} photoUrl={organizer?.photoUrl} size={44} />
              <View style={styles.flex}>
                <AppText variant="bodyStrong" numberOfLines={1}>
                  {organizer?.displayName ?? '—'}
                </AppText>
                <View style={styles.ratingRow}>
                  <RatingStars
                    value={organizer?.rating ?? 0}
                    size={13}
                    showValue
                    count={organizer?.ratingCount ?? 0}
                  />
                </View>
              </View>
              {rating.allowed ? (
                <Button
                  label={strings.reviews.rateTitle}
                  variant="secondary"
                  size="sm"
                  fullWidth={false}
                  icon={Star}
                  onPress={() => router.push(`/review/${game.id}`)}
                />
              ) : null}
            </View>
          </Card>

          <Card style={styles.card}>
            <InfoRow
              icon={CalendarDays}
              label={strings.game.when}
              value={formatGameWhen(game.startDateTimeUtc, game.endDateTimeUtc)}
            />
            <InfoRow
              icon={Clock}
              label={strings.game.duration}
              value={formatDuration(game.durationMinutes ?? 0)}
            />
            <Pressable
              onPress={openMap}
              disabled={!game.address && game.latitude == null}
              accessibilityRole="button"
              accessibilityLabel={strings.game.openMap}
              style={styles.mapRow}
            >
              <InfoRow
                icon={MapPin}
                label={strings.game.venue}
                value={venueLabel}
              />
              <ChevronRight size={16} color={colors.mutedLight} strokeWidth={2} />
            </Pressable>
            <InfoRow
              icon={Wallet}
              label={strings.game.price}
              value={formatMoney(game.priceAmount, game.currency)}
            />
            {deadlineHours > 0 ? (
              <InfoRow
                label={strings.game.cancellationDeadlineLabel}
                value={deadline ? formatDateTime(deadline) : '—'}
              />
            ) : null}
          </Card>

          <Card style={styles.card}>
            <View style={styles.occupancyHeader}>
              <View style={styles.flex}>
                <AppText variant="h3">{strings.game.participants}</AppText>
                <AppText variant="bodySm" color={colors.muted}>
                  {formatOccupancyLabel(game)}
                </AppText>
              </View>
              <Badge
                label={
                  occupancy.freePlaces > 0
                    ? strings.game.freePlacesValue(occupancy.freePlaces)
                    : strings.game.statusFull
                }
                tone={occupancy.freePlaces > 0 ? 'success' : 'warning'}
              />
            </View>
            <ProgressBar
              value={occupancy.percent}
              tone={occupancy.freePlaces > 0 ? 'primary' : 'warning'}
            />
            <View style={styles.occupancyStats}>
              <View style={styles.occupancyStat}>
                <AppText variant="bodyStrong">{occupancy.occupied}</AppText>
                <AppText variant="caption" color={colors.muted}>
                  {strings.game.mainList}
                </AppText>
              </View>
              <View style={styles.occupancyStat}>
                <AppText variant="bodyStrong">{occupancy.waitlistCount}</AppText>
                <AppText variant="caption" color={colors.muted}>
                  {strings.game.waitlist}
                </AppText>
              </View>
              <View style={styles.occupancyStat}>
                <AppText variant="bodyStrong">{occupancy.freePlaces}</AppText>
                <AppText variant="caption" color={colors.muted}>
                  {strings.game.freePlaces}
                </AppText>
              </View>
            </View>
            {mainParticipants.length > 0 ? (
              <>
                <Divider />
                <View style={styles.participantPreview}>
                  <View style={styles.avatarStack}>
                    {mainParticipants.slice(0, 6).map((participant) => (
                      <Avatar
                        key={participant.userId}
                        name={participant.displayName}
                        photoUrl={participant.photoUrl}
                        size={32}
                        style={styles.stackedAvatar}
                      />
                    ))}
                  </View>
                  <Pressable
                    onPress={() => router.push(`/game/${game.id}/participants`)}
                    accessibilityRole="button"
                    accessibilityLabel={strings.game.showAllParticipants}
                    style={styles.linkRow}
                  >
                    <AppText variant="bodySm" color={colors.primary} weight="600">
                      {strings.game.showAllParticipants}
                    </AppText>
                    <ChevronRight size={16} color={colors.primary} strokeWidth={2.2} />
                  </Pressable>
                </View>
              </>
            ) : (
              <Button
                label={strings.game.showParticipants}
                variant="secondary"
                size="sm"
                onPress={() => router.push(`/game/${game.id}/participants`)}
              />
            )}
            {myParticipation?.status ? (
              <ParticipationBadge
                status={myParticipation.status}
                queuePosition={myParticipation.queuePosition}
              />
            ) : null}
          </Card>

          <TournamentTeamsCard
            game={game}
            participants={participants ? [...participants.main, ...participants.waitlist] : undefined}
            currentUserId={user?.id}
          />

          <Card style={styles.card}>
            <AppText variant="h3">{strings.game.description}</AppText>
            <AppText variant="body" color={colors.inkSoft}>
              {game.description ?? strings.game.noDescription}
            </AppText>
          </Card>

          <Card style={styles.card}>
            <AppText variant="h3">{strings.game.rules}</AppText>
            <AppText variant="body" color={colors.inkSoft}>
              {game.rules ?? strings.game.noRules}
            </AppText>
          </Card>

          {canManage ? (
            <View style={styles.manageRow}>
              <Button
                label={strings.game.manage}
                onPress={() => router.push(`/game/${game.id}/manage`)}
                variant="secondary"
              />
              <Button
                label={strings.game.showParticipants}
                onPress={() => router.push(`/game/${game.id}/participants`)}
                variant="ghost"
              />
            </View>
          ) : null}

          {isCompleted ? (
            <Button
              label={strings.game.ratingLink}
              variant="secondary"
              icon={Star}
              onPress={() => router.push(`/review/${game.id}`)}
            />
          ) : null}

          <Pressable
            onPress={() => router.push(`/complaint?targetType=Game&targetGameId=${game.id}`)}
            accessibilityRole="button"
            accessibilityLabel={strings.game.report}
            style={styles.reportLink}
          >
            <AppText variant="caption" color={colors.muted}>
              {strings.game.report}
            </AppText>
          </Pressable>
        </View>
      </ScrollView>

      <View style={[styles.footer, { paddingBottom: Math.max(insets.bottom, spacing.md) }]}>
        <View style={styles.footerPrice}>
          <AppText variant="caption" color={colors.muted}>
            {strings.join.confirmPrice}
          </AppText>
          <AppText variant="h3" color={colors.primary}>
            {formatMoney(game.priceAmount, game.currency)}
          </AppText>
        </View>
        <Button
          label={action.label}
          variant={action.kind === 'leave' ? 'secondary' : 'primary'}
          icon={action.kind === 'manage' ? Users : undefined}
          disabled={action.disabled}
          onPress={primaryAction}
          style={styles.footerButton}
        />
      </View>

      <BottomSheet
        visible={sheet === 'join'}
        onClose={() => setSheet('none')}
        title={strings.join.confirmTitle}
        subtitle={game.name}
        footer={
          <>
            <Button
              label={joinMutation.isPending ? strings.join.joining : strings.join.confirm}
              loading={joinMutation.isPending}
              onPress={confirmJoin}
            />
            <Button
              label={strings.common.cancel}
              variant="ghost"
              onPress={() => setSheet('none')}
            />
          </>
        }
      >
        {actionError ? <Notice tone="danger" message={actionError} /> : null}
        {(game.maxPlayersPerBooking ?? 1) > 1 ? (
          <Stepper
            label={strings.join.playersTogether}
            value={joinSize}
            min={1}
            max={game.maxPlayersPerBooking ?? 1}
            onChange={setJoinSize}
          />
        ) : null}
        <Notice
          tone="primary"
          message={
            action.kind === 'waitlist'
              ? strings.join.confirmWaitlistText
              : strings.join.confirmMainText
                .replace('{occupied}', String(occupancy.occupied))
                .replace('{max}', String(occupancy.maxPlayers))
          }
        />
        <View style={styles.sheetRow}>
          <AppText variant="bodySm" color={colors.muted}>
            {strings.join.confirmPrice}
          </AppText>
          <AppText variant="bodyStrong">{formatMoney(game.priceAmount, game.currency)}</AppText>
        </View>
        <View style={styles.sheetRow}>
          <AppText variant="bodySm" color={colors.muted}>
            {strings.game.when}
          </AppText>
          <AppText variant="bodySm">{formatGameWhen(game.startDateTimeUtc, game.endDateTimeUtc)}</AppText>
        </View>
        <View style={styles.sheetRow}>
          <AppText variant="bodySm" color={colors.muted}>
            {strings.game.cancellationDeadline(deadlineHours)}
          </AppText>
        </View>
      </BottomSheet>

      <BottomSheet
        visible={sheet === 'joinSuccess'}
        onClose={() => setSheet('none')}
        title={strings.common.done}
        footer={
          <>
            <Button
              label={strings.profile.myGames}
              onPress={() => {
                setSheet('none');
                router.push('/my-games');
              }}
            />
            <Button
              label={strings.common.close}
              variant="ghost"
              onPress={() => setSheet('none')}
            />
          </>
        }
      >
        <Notice
          tone="success"
          title={strings.common.done}
          message={getJoinResultMessage(joinResult ?? myParticipation)}
        />
      </BottomSheet>

      <BottomSheet
        visible={sheet === 'leave'}
        onClose={() => setSheet('none')}
        title={strings.join.leaveConfirmTitle}
        subtitle={game.name}
        footer={
          <>
            <Button
              label={leaveMutation.isPending ? strings.join.leaving : strings.join.leave}
              variant="danger"
              loading={leaveMutation.isPending}
              onPress={confirmLeave}
            />
            <Button
              label={strings.common.cancel}
              variant="ghost"
              onPress={() => setSheet('none')}
            />
          </>
        }
      >
        {actionError ? <Notice tone="danger" message={actionError} /> : null}
        <Notice tone="warning" message={strings.join.leaveConfirmText} />
        <TextField
          label={strings.join.leaveReason}
          value={leaveReason}
          onChangeText={setLeaveReason}
          placeholder={strings.join.leaveReasonPlaceholder}
          multiline
          numberOfLines={3}
        />
      </BottomSheet>

      <BottomSheet
        visible={sheet === 'leaveSuccess'}
        onClose={() => setSheet('none')}
        title={strings.join.leftSuccess}
        footer={<Button label={strings.common.close} onPress={() => setSheet('none')} />}
      >
        <Notice tone="success" message={strings.join.leftSuccess} />
      </BottomSheet>

      <Modal
        visible={photoIndex !== null}
        transparent
        animationType="fade"
        onRequestClose={() => setPhotoIndex(null)}
      >
        <View style={styles.viewer}>
          <Pressable style={StyleSheet.absoluteFill} onPress={() => setPhotoIndex(null)} />
          {photoIndex !== null && photos[photoIndex] ? (
            <Image
              source={{ uri: resolveMediaUrl(photos[photoIndex].url) ?? '' }}
              style={styles.viewerImage}
              resizeMode="contain"
            />
          ) : null}
          <Pressable
            onPress={() => setPhotoIndex(null)}
            accessibilityRole="button"
            accessibilityLabel={strings.common.close}
            style={styles.viewerClose}
          >
            <AppText variant="h3" color={colors.white}>×</AppText>
          </Pressable>
          {photos.length > 1 ? (
            <>
              <Pressable
                onPress={() =>
                  setPhotoIndex((current) =>
                    current === null ? null : (current - 1 + photos.length) % photos.length,
                  )
                }
                accessibilityRole="button"
                accessibilityLabel={strings.game.previousPhoto}
                style={[styles.viewerNav, styles.viewerNavLeft]}
              >
                <ChevronLeft size={34} color={colors.white} strokeWidth={2.4} />
              </Pressable>
              <Pressable
                onPress={() =>
                  setPhotoIndex((current) =>
                    current === null ? null : (current + 1) % photos.length,
                  )
                }
                accessibilityRole="button"
                accessibilityLabel={strings.game.nextPhoto}
                style={[styles.viewerNav, styles.viewerNavRight]}
              >
                <ChevronRight size={34} color={colors.white} strokeWidth={2.4} />
              </Pressable>
            </>
          ) : null}
          <View style={styles.viewerCounter}>
            <AppText variant="caption" color={colors.white}>
              {(photoIndex ?? 0) + 1} / {photos.length}
            </AppText>
          </View>
        </View>
      </Modal>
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
    backgroundColor: colors.bg,
  },
  floatingHeader: {
    paddingHorizontal: spacing.xl,
    paddingTop: spacing.md,
  },
  skeletonWrap: {
    padding: spacing.xl,
  },
  hero: {
    paddingHorizontal: spacing.xl,
    paddingBottom: spacing.xxl,
    overflow: 'hidden',
    gap: spacing.lg,
  },
  watermark: {
    position: 'absolute',
    right: -24,
    bottom: -26,
  },
  heroActions: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
  },
  heroActionsRight: {
    flexDirection: 'row',
    gap: spacing.sm,
  },
  heroContent: {
    gap: spacing.sm,
  },
  heroBadges: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
    flexWrap: 'wrap',
  },
  heroMeta: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
  },
  body: {
    padding: spacing.xl,
    gap: spacing.md,
    marginTop: -spacing.xl,
  },
  badgeRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.xs,
  },
  gallery: {
    flexDirection: 'row',
    gap: spacing.sm,
    paddingVertical: spacing.xs,
  },
  galleryItem: {
    width: 240,
    height: 150,
    borderRadius: radius.lg,
    overflow: 'hidden',
    backgroundColor: colors.surface,
    borderWidth: 1,
    borderColor: colors.line,
  },
  galleryImage: {
    width: 240,
    height: 150,
  },
  viewer: {
    flex: 1,
    backgroundColor: 'rgba(2, 6, 23, 0.94)',
    alignItems: 'center',
    justifyContent: 'center',
    padding: spacing.lg,
  },
  viewerImage: {
    width: '100%',
    height: '82%',
    borderRadius: radius.lg,
  },
  viewerClose: {
    position: 'absolute',
    top: 48,
    right: 20,
    zIndex: 10,
    width: 40,
    height: 40,
    borderRadius: 20,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: 'rgba(15, 23, 42, 0.65)',
  },
  viewerNav: {
    position: 'absolute',
    top: '50%',
    marginTop: -32,
    zIndex: 10,
    width: 56,
    height: 74,
    borderRadius: radius.md,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: 'rgba(15, 23, 42, 0.65)',
  },
  viewerNavLeft: { left: 12 },
  viewerNavRight: { right: 12 },
  viewerCounter: {
    position: 'absolute',
    bottom: 32,
    zIndex: 10,
    paddingHorizontal: 12,
    paddingVertical: 4,
    borderRadius: radius.pill,
    backgroundColor: 'rgba(255,255,255,0.16)',
  },
  organizerCard: {
    gap: spacing.sm,
  },
  organizerRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  ratingRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.xs,
  },
  card: {
    gap: spacing.sm,
  },
  mapRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.xs,
  },
  occupancyHeader: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    gap: spacing.md,
  },
  occupancyStats: {
    flexDirection: 'row',
    gap: spacing.xl,
  },
  occupancyStat: {
    gap: 2,
  },
  participantPreview: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: spacing.md,
  },
  avatarStack: {
    flexDirection: 'row',
    alignItems: 'center',
  },
  stackedAvatar: {
    marginRight: -10,
    borderWidth: 2,
    borderColor: colors.surface,
    borderRadius: radius.pill,
  },
  linkRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 2,
  },
  manageRow: {
    gap: spacing.sm,
  },
  reportLink: {
    alignSelf: 'center',
    paddingVertical: spacing.md,
  },
  footer: {
    position: 'absolute',
    left: 0,
    right: 0,
    bottom: 0,
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
    paddingHorizontal: spacing.xl,
    paddingTop: spacing.md,
    backgroundColor: colors.surface,
    borderTopWidth: StyleSheet.hairlineWidth,
    borderTopColor: colors.line,
    ...shadows.floating,
  },
  footerPrice: {
    gap: 0,
  },
  footerButton: {
    flex: 1,
  },
  sheetRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: spacing.md,
  },
});
