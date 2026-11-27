import { LinearGradient } from 'expo-linear-gradient';
import { Clock, MapPin, Users } from 'lucide-react-native';
import { Image, Pressable, StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import type { GameDto } from '@/api/types';
import { colors, radius, shadows, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { Avatar } from '@/components/ui/Avatar';
import { GameStatusBadge, ParticipationBadge } from '@/components/ui/Badge';
import { ProgressBar } from '@/components/ui/ProgressBar';
import { RatingStars } from '@/components/ui/RatingStars';
import { strings } from '@/i18n';
import { formatGameWhen, formatMoney, formatRating } from '@/lib/datetime';
import { resolveMediaUrl } from '@/lib/media';
import { getOccupancy, getParticipationView, normalizeGameStatus } from '@/lib/participation';
import { getSportIcon, getSportVisual } from '@/lib/sport';

export type GameCardProps = {
  game: GameDto;
  onPress?: () => void;
  showParticipation?: boolean;
  style?: StyleProp<ViewStyle>;
};

/** Крупная карточка игры с «фото»-градиентом, временем в часовом поясе устройства и местами. */
export function GameCard({ game, onPress, showParticipation = true, style }: GameCardProps) {
  const visual = getSportVisual(game.sportName ?? game.name);
  const SportIcon = getSportIcon(game.sportName ?? game.name);
  const { occupied, maxPlayers, freePlaces, waitlistCount, percent } = getOccupancy(game);
  const participation = getParticipationView(game.myParticipation?.status);
  const cancelled = normalizeGameStatus(game.status) === 'Cancelled';
  const organizer = game.organizer;
  const venueLabel = game.venueName ?? game.address ?? game.cityName ?? strings.game.venueNotSet;
  const formatLabel = strings.formats[(game.format ?? 'Game') as keyof typeof strings.formats] ?? strings.formats.Game;

  return (
    <Pressable
      onPress={onPress}
      accessibilityRole="button"
      accessibilityLabel={`${game.name}. ${formatGameWhen(game.startDateTimeUtc, game.endDateTimeUtc)}. ${venueLabel}`}
      style={({ pressed }) => [
        styles.card,
        cancelled ? styles.cancelled : null,
        pressed ? styles.pressed : null,
        style,
      ]}
    >
      {game.coverImageUrl ? (
        <Image source={{ uri: resolveMediaUrl(game.coverImageUrl) ?? '' }} style={styles.cover} resizeMode="cover" />
      ) : null}
      <LinearGradient
        colors={[visual.gradient[0], visual.gradient[1]]}
        start={{ x: 0, y: 0 }}
        end={{ x: 1, y: 1 }}
        style={styles.hero}
      >
        <SportIcon size={118} color="rgba(255,255,255,0.16)" strokeWidth={1} style={styles.watermark} />
        <View style={styles.heroTop}>
          <View style={styles.sportPill}>
            <AppText variant="caption" color={colors.white} numberOfLines={1}>
              {formatLabel}
              {' · '}
              {game.sportName ?? strings.common.allSports}
              {game.levelName ? ` · ${game.levelName}` : ''}
            </AppText>
          </View>
          <GameStatusBadge status={game.status} />
        </View>
        <View style={styles.heroBottom}>
          <AppText variant="h3" color={colors.white} numberOfLines={2}>
            {game.name}
          </AppText>
          <View style={styles.metaRow}>
            <Clock size={14} color="rgba(255,255,255,0.92)" strokeWidth={2.2} />
            <AppText variant="bodySm" color={colors.white} numberOfLines={1} style={styles.heroMeta}>
              {formatGameWhen(game.startDateTimeUtc, game.endDateTimeUtc)}
            </AppText>
          </View>
        </View>
      </LinearGradient>

      <View style={styles.body}>
        <View style={styles.metaRow}>
          <MapPin size={16} color={colors.muted} strokeWidth={2.2} />
          <AppText variant="bodySm" color={colors.inkSoft} numberOfLines={1} style={styles.metaText}>
            {venueLabel}
          </AppText>
        </View>

        <View style={styles.organizerRow}>
          <Avatar name={organizer?.displayName} photoUrl={organizer?.photoUrl} size={32} />
          <View style={styles.organizerText}>
            <AppText variant="bodySm" color={colors.ink} numberOfLines={1}>
              {organizer?.displayName ?? strings.game.organizer}
            </AppText>
            <RatingStars value={organizer?.rating ?? 0} size={12} showValue count={organizer?.ratingCount ?? 0} />
          </View>
          <AppText variant="h3" color={colors.primary}>
            {formatMoney(game.priceAmount, game.currency)}
          </AppText>
        </View>

        <View style={styles.seatsBlock}>
          <View style={styles.seatsHeader}>
            <View style={styles.metaRow}>
              <Users size={15} color={colors.muted} strokeWidth={2.2} />
              <AppText variant="bodySm" color={colors.muted}>
                {occupied}/{maxPlayers} {strings.common.players}
                {waitlistCount > 0 ? ` · ${strings.game.waitlistCount}: ${waitlistCount}` : ''}
              </AppText>
            </View>
            <AppText variant="caption" color={freePlaces > 0 ? colors.success : colors.warning}>
              {freePlaces > 0 ? strings.game.freePlacesValue(freePlaces) : strings.game.statusFull}
            </AppText>
          </View>
          <ProgressBar value={percent} tone={freePlaces > 0 ? 'primary' : 'warning'} height={6} />
        </View>

        {showParticipation && participation.label ? (
          <ParticipationBadge
            status={game.myParticipation?.status}
            queuePosition={game.myParticipation?.queuePosition}
          />
        ) : null}
        {organizer?.rating ? (
          <AppText variant="caption" color={colors.mutedLight}>
            {strings.game.rating}: {formatRating(organizer.rating)}
          </AppText>
        ) : null}
      </View>
    </Pressable>
  );
}

const styles = StyleSheet.create({
  cover: {
    width: '100%',
    height: 120,
  },
  card: {
    backgroundColor: colors.surface,
    borderRadius: radius.xl,
    borderWidth: 1,
    borderColor: colors.line,
    overflow: 'hidden',
    ...shadows.card,
  },
  pressed: {
    opacity: 0.94,
    transform: [{ scale: 0.995 }],
  },
  cancelled: {
    opacity: 0.72,
  },
  hero: {
    height: 148,
    padding: spacing.md,
    justifyContent: 'space-between',
    overflow: 'hidden',
  },
  watermark: {
    position: 'absolute',
    right: -18,
    bottom: -22,
  },
  heroTop: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    justifyContent: 'space-between',
    gap: spacing.sm,
  },
  sportPill: {
    backgroundColor: 'rgba(15,23,42,0.32)',
    borderRadius: radius.pill,
    paddingHorizontal: spacing.sm + 2,
    paddingVertical: 4,
    maxWidth: '68%',
  },
  heroBottom: {
    gap: spacing.xs,
  },
  metaRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.xs + 2,
  },
  heroMeta: {
    flex: 1,
  },
  body: {
    padding: spacing.md + 2,
    gap: spacing.sm,
  },
  metaText: {
    flex: 1,
  },
  organizerRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
  },
  organizerText: {
    flex: 1,
    gap: 1,
  },
  seatsBlock: {
    gap: spacing.xs,
  },
  seatsHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: spacing.sm,
  },
});
