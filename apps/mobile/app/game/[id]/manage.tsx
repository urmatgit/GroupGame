import { useLocalSearchParams, useRouter } from 'expo-router';
import { Ban, ClipboardCheck, Clock, Save, Users } from 'lucide-react-native';
import { useEffect, useState } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView, useSafeAreaInsets } from 'react-native-safe-area-context';

import type { GameVisibility } from '@/api/types';
import { AppText } from '@/components/ui/AppText';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card, Divider } from '@/components/ui/Card';
import { DateField, TimeField } from '@/components/ui/DateTimeField';
import { ListRow } from '@/components/ui/ListRow';
import { ScreenHeader } from '@/components/ui/Screen';
import { SegmentedControl } from '@/components/ui/SegmentedControl';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { ErrorState, Notice } from '@/components/ui/States';
import { Stepper } from '@/components/ui/Stepper';
import { TextField } from '@/components/ui/TextField';
import { colors, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useGame, useGameHistory, useGameParticipants } from '@/hooks/queries';
import { useCancelGame, useUpdateGame } from '@/hooks/mutations';
import { strings } from '@/i18n';
import {
  formatDateTime,
  formatDuration,
  formatGameWhen,
  getDeviceTimeZone,
  toDate,
  toDateKey,
  formatTime,
  zonedTimeToUtc,
} from '@/lib/datetime';
import { describeError } from '@/lib/errors';
import { formatOccupancyLabel, isOrganizer, normalizeVisibility } from '@/lib/participation';
import {
  isValid,
  validateGameForm,
  type GameFormValues,
  type ValidationErrors,
} from '@/lib/validators';

const DURATION_OPTIONS = [60, 90, 120, 180] as const;
const DEADLINE_OPTIONS = [1, 3, 6, 12, 24] as const;

export default function ManageGameScreen() {
  const params = useLocalSearchParams<{ id: string }>();
  const gameId = typeof params.id === 'string' ? params.id : undefined;
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const { user } = useAuth();

  const gameQuery = useGame(gameId);
  const participantsQuery = useGameParticipants(gameId);
  const historyQuery = useGameHistory(gameId);
  const updateMutation = useUpdateGame(gameId);
  const cancelMutation = useCancelGame(gameId);

  const [form, setForm] = useState<GameFormValues | null>(null);
  const [errors, setErrors] = useState<ValidationErrors>({});
  const [cancelVisible, setCancelVisible] = useState(false);
  const [cancelReason, setCancelReason] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);
  const [savedNotice, setSavedNotice] = useState<string | null>(null);

  const game = gameQuery.data;

  useEffect(() => {
    if (!game || form) return;
    const start = toDate(game.startDateTimeUtc);
    setForm({
      sportId: game.sportId ?? '',
      name: game.name,
      levelId: game.levelId ?? '',
      venueMode: game.venueId ? 'venue' : 'custom',
      venueId: game.venueId ?? '',
      customAddress: game.address ?? '',
      date: toDateKey(start),
      time: formatTime(start),
      durationMinutes: game.durationMinutes ?? 90,
      maxPlayers: game.maxPlayers,
      priceAmount: String(game.priceAmount ?? 0),
      visibility: normalizeVisibility(game.visibility),
      cancellationDeadlineHours: game.cancellationDeadlineHours ?? 3,
      description: game.description ?? '',
      rules: game.rules ?? '',
    });
  }, [game, form]);

  const patch = (next: Partial<GameFormValues>): void =>
    setForm((current) => (current ? { ...current, ...next } : current));

  if (gameQuery.isLoading || !form) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.manage.title} onBack={() => router.back()} />
        <View style={styles.skeletonWrap}>
          <FormSkeleton />
        </View>
      </SafeAreaView>
    );
  }

  if (gameQuery.isError || !game) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.manage.title} onBack={() => router.back()} />
        <ErrorState
          error={gameQuery.error}
          title={strings.game.notFoundTitle}
          onRetry={() => void gameQuery.refetch()}
        />
      </SafeAreaView>
    );
  }

  const isOwner = isOrganizer(game, user?.id);
  const participants = participantsQuery.data;
  const history = historyQuery.data ?? [];

  const save = (): void => {
    const nextErrors = validateGameForm(form);
    setErrors(nextErrors);
    setActionError(null);
    setSavedNotice(null);
    if (!isValid(nextErrors)) return;
    const timeZone = getDeviceTimeZone();
    const start = zonedTimeToUtc(form.date, form.time, timeZone);
    if (!start) return;
    updateMutation.mutate(
      {
        name: form.name.trim(),
        levelId: form.levelId || null,
        venueId: form.venueMode === 'venue' ? form.venueId || null : null,
        customAddress: form.venueMode === 'custom' ? form.customAddress.trim() : null,
        startDateTimeUtc: start.toISOString(),
        durationMinutes: form.durationMinutes,
        timeZoneId: timeZone,
        maxPlayers: form.maxPlayers,
        priceAmount: Number(form.priceAmount.replace(',', '.')) || 0,
        currency: game.currency ?? 'RUB',
        description: form.description.trim() || null,
        rules: form.rules.trim() || null,
        visibility: form.visibility,
        cancellationDeadlineHours: form.cancellationDeadlineHours,
      },
      {
        onSuccess: () => {
          setSavedNotice(strings.manage.savedText);
          void gameQuery.refetch();
        },
        onError: (error) => setActionError(describeError(error).message),
      },
    );
  };

  const confirmCancel = (): void => {
    if (cancelReason.trim().length === 0) return;
    cancelMutation.mutate(cancelReason.trim(), {
      onSuccess: () => {
        setCancelVisible(false);
        router.replace(`/game/${game.id}`);
      },
      onError: (error) => setActionError(describeError(error).message),
    });
  };

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.manage.title}
        subtitle={game.name}
        onBack={() => router.back()}
      />
      <ScrollView
        contentContainerStyle={[styles.content, { paddingBottom: 100 + insets.bottom }]}
        keyboardShouldPersistTaps="handled"
        showsVerticalScrollIndicator={false}
      >
        <Card style={styles.card}>
          <AppText variant="h3">{strings.manage.subtitle}</AppText>
          <AppText variant="bodySm" color={colors.muted}>
            {formatGameWhen(game.startDateTimeUtc, game.endDateTimeUtc)}
          </AppText>
          <AppText variant="bodySm" color={colors.muted}>
            {formatOccupancyLabel(game)}
          </AppText>
          <ListRow
            icon={Users}
            title={strings.manage.participants}
            subtitle={strings.manage.waitlistCount(participants?.waitlist.length ?? 0)}
            onPress={() => router.push(`/game/${game.id}/participants`)}
          />
          <Divider />
          <ListRow
            icon={ClipboardCheck}
            title={strings.manage.attendance}
            onPress={() => router.push(`/game/${game.id}/attendance`)}
          />
        </Card>

        {savedNotice ? <Notice tone="success" message={savedNotice} /> : null}
        {actionError ? <Notice tone="danger" message={actionError} /> : null}

        <Card style={styles.card}>
          <AppText variant="h3">{strings.manage.edit}</AppText>
          <TextField
            label={strings.createGame.name}
            value={form.name}
            onChangeText={(value) => patch({ name: value })}
            error={errors.name}
          />
          <DateField
            label={strings.createGame.date}
            value={form.date}
            onChange={(value) => patch({ date: value })}
            error={errors.date}
          />
          <View style={styles.row}>
            <TimeField
              label={strings.createGame.time}
              value={form.time}
              onChange={(value) => patch({ time: value })}
              error={errors.time}
              style={styles.rowItem}
            />
            <Stepper
              label={strings.createGame.duration}
              value={form.durationMinutes}
              onChange={(value) => patch({ durationMinutes: value })}
              min={30}
              max={480}
              step={15}
              suffix={strings.common.minutesShort}
              error={errors.durationMinutes}
              style={styles.rowItem}
            />
          </View>
          <View style={styles.chipRow}>
            {DURATION_OPTIONS.map((minutes) => (
              <AppText
                key={minutes}
                variant="caption"
                color={form.durationMinutes === minutes ? colors.primary : colors.muted}
                onPress={() => patch({ durationMinutes: minutes })}
                style={styles.durationOption}
              >
                {formatDuration(minutes)}
              </AppText>
            ))}
          </View>
          <Stepper
            label={strings.createGame.maxPlayers}
            value={form.maxPlayers}
            onChange={(value) => patch({ maxPlayers: value })}
            min={2}
            max={50}
            suffix={strings.common.players}
            error={errors.maxPlayers}
          />
          <TextField
            label={strings.createGame.price}
            value={form.priceAmount}
            onChangeText={(value) => patch({ priceAmount: value.replace(',', '.') })}
            keyboardType="decimal-pad"
            error={errors.priceAmount}
            hint={strings.createGame.freeHint}
          />
          <View style={styles.field}>
            <AppText variant="label" color={colors.inkSoft}>
              {strings.createGame.visibility}
            </AppText>
            <SegmentedControl<GameVisibility>
              value={form.visibility}
              onChange={(value) => patch({ visibility: value })}
              options={[
                { value: 'Public', label: strings.game.visibilityPublic },
                { value: 'Unlisted', label: strings.game.visibilityUnlisted },
                { value: 'Private', label: strings.game.visibilityPrivate },
              ]}
            />
          </View>
          <View style={styles.field}>
            <AppText variant="label" color={colors.inkSoft}>
              {strings.createGame.cancellationDeadline}
            </AppText>
            <View style={styles.chipRow}>
              {DEADLINE_OPTIONS.map((hours) => (
                <AppText
                  key={hours}
                  variant="bodySm"
                  color={form.cancellationDeadlineHours === hours ? colors.white : colors.inkSoft}
                  onPress={() => patch({ cancellationDeadlineHours: hours })}
                  style={[
                    styles.deadlineOption,
                    form.cancellationDeadlineHours === hours ? styles.deadlineSelected : null,
                  ]}
                >
                  {strings.createGame.hours(hours)}
                </AppText>
              ))}
            </View>
          </View>
          <TextField
            label={strings.createGame.description}
            value={form.description}
            onChangeText={(value) => patch({ description: value })}
            multiline
            numberOfLines={3}
            error={errors.description}
          />
          <TextField
            label={strings.createGame.rules}
            value={form.rules}
            onChangeText={(value) => patch({ rules: value })}
            multiline
            numberOfLines={3}
            error={errors.rules}
          />
          <Button
            label={updateMutation.isPending ? strings.manage.saving : strings.manage.save}
            icon={Save}
            loading={updateMutation.isPending}
            onPress={save}
          />
        </Card>

        <Card style={styles.card}>
          <AppText variant="h3">{strings.manage.history}</AppText>
          {history.length === 0 ? (
            <AppText variant="bodySm" color={colors.muted}>
              {strings.game.noHistory}
            </AppText>
          ) : (
            history.slice(0, 8).map((entry, index) => (
              <View key={`${entry.changedAt}-${index}`} style={styles.historyRow}>
                <Clock size={16} color={colors.muted} strokeWidth={2} />
                <View style={styles.flex}>
                  <AppText variant="bodySm">
                    {entry.description ?? entry.changeType ?? strings.game.history}
                  </AppText>
                  <AppText variant="caption" color={colors.mutedLight} numberOfLines={1}>
                    {formatDateTime(toDate(entry.changedAt))}
                    {entry.changedByUserName ? ` · ${entry.changedByUserName}` : ''}
                  </AppText>
                </View>
              </View>
            ))
          )}
        </Card>

        {game.status !== 'Cancelled' && game.status !== 'Completed' ? (
          <Card style={styles.card}>
            <AppText variant="h3" color={colors.danger}>
              {strings.manage.cancelGame}
            </AppText>
            <AppText variant="bodySm" color={colors.muted}>
              {strings.manage.cancelText}
            </AppText>
            <Button
              label={strings.manage.cancelGame}
              variant="danger"
              icon={Ban}
              onPress={() => {
                setCancelReason('');
                setCancelVisible(true);
              }}
            />
          </Card>
        ) : null}

        {!isOwner ? (
          <Notice tone="warning" message={strings.manage.onlyOrganizer} />
        ) : null}
      </ScrollView>

      <BottomSheet
        visible={cancelVisible}
        onClose={() => setCancelVisible(false)}
        title={strings.manage.cancelTitle}
        subtitle={strings.manage.cancelText}
        footer={
          <>
            <Button
              label={cancelMutation.isPending ? strings.common.loading : strings.manage.cancelConfirm}
              variant="danger"
              loading={cancelMutation.isPending}
              disabled={cancelReason.trim().length === 0}
              onPress={confirmCancel}
            />
            <Button
              label={strings.common.close}
              variant="ghost"
              onPress={() => setCancelVisible(false)}
            />
          </>
        }
      >
        <TextField
          label={strings.manage.cancelReason}
          value={cancelReason}
          onChangeText={setCancelReason}
          placeholder={strings.manage.cancelReasonPlaceholder}
          multiline
          numberOfLines={3}
        />
      </BottomSheet>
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
    gap: spacing.md,
  },
  skeletonWrap: {
    padding: spacing.xl,
  },
  card: {
    gap: spacing.md,
  },
  row: {
    flexDirection: 'row',
    gap: spacing.md,
  },
  rowItem: {
    flex: 1,
  },
  chipRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
  },
  durationOption: {
    textDecorationLine: 'underline',
  },
  field: {
    gap: spacing.xs,
  },
  deadlineOption: {
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.sm,
    borderRadius: 999,
    borderWidth: 1,
    borderColor: colors.line,
    backgroundColor: colors.surface,
    overflow: 'hidden',
  },
  deadlineSelected: {
    backgroundColor: colors.primary,
    borderColor: colors.primary,
  },
  historyRow: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    gap: spacing.sm,
  },
  flex: {
    flex: 1,
    gap: 2,
  },
});
