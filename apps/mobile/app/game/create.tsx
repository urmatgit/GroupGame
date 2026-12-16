import { useRouter } from 'expo-router';
import { Lock, Plus } from 'lucide-react-native';
import { useState } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView, useSafeAreaInsets } from 'react-native-safe-area-context';

import type { GameFormat, GameVisibility } from '@/api/types';
import { AppText } from '@/components/ui/AppText';
import { BottomSheet, SheetOption } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { DateField, TimeField } from '@/components/ui/DateTimeField';
import { SelectField, SwitchRow } from '@/components/ui/ListRow';
import { ScreenHeader } from '@/components/ui/Screen';
import { SegmentedControl } from '@/components/ui/SegmentedControl';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { ErrorState, Notice } from '@/components/ui/States';
import { Stepper } from '@/components/ui/Stepper';
import { TextField } from '@/components/ui/TextField';
import { colors, spacing } from '@/design/tokens';
import { useCities, useMySubscription, useSportLevels, useSports, useVenues } from '@/hooks/queries';
import { useCreateGame } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { getDeviceTimeZone, todayDateKey, zonedTimeToUtc } from '@/lib/datetime';
import { describeError } from '@/lib/errors';
import { canCreateGame } from '@/lib/subscription';
import {
  isValid,
  validateGameForm,
  type GameFormValues,
  type ValidationErrors,
} from '@/lib/validators';

const DEADLINE_OPTIONS = [1, 3, 6, 12, 24] as const;

export default function CreateGameScreen() {
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const subscriptionQuery = useMySubscription();
  const allowed = canCreateGame(subscriptionQuery.data);
  const mutation = useCreateGame();
  const { data: sports = [] } = useSports();
  const { data: cities = [] } = useCities();

  const [form, setForm] = useState<GameFormValues>({
    sportId: '',
    name: '',
    levelId: '',
    venueMode: 'venue',
    venueId: '',
    customAddress: '',
    date: todayDateKey(),
    time: '19:00',
    durationMinutes: 90,
    maxPlayers: 12,
    priceAmount: '0',
    visibility: 'Public',
    cancellationDeadlineHours: 3,
    description: '',
    rules: '',
  });
  const [format, setFormat] = useState<GameFormat>('Game');
  const [minParticipants, setMinParticipants] = useState(0);
  const [maxPlayersPerBooking, setMaxPlayersPerBooking] = useState(1);
  const [maxTeams, setMaxTeams] = useState(2);
  const [maxTeamSize, setMaxTeamSize] = useState(4);
  const [allowPlayerTeams, setAllowPlayerTeams] = useState(true);
  const [cityId, setCityId] = useState<string | null>(null);
  const { data: levels = [] } = useSportLevels(form.sportId);
  const { data: venues = [] } = useVenues(cityId);
  const [errors, setErrors] = useState<ValidationErrors>({});
  const [serverError, setServerError] = useState<string | null>(null);
  const [sheet, setSheet] = useState<'sport' | 'level' | 'city' | 'venue' | 'none'>('none');

  const patch = (next: Partial<GameFormValues>): void =>
    setForm((current) => ({ ...current, ...next }));

  const selectedSport = sports.find((sport) => sport.id === form.sportId);
  const selectedLevel = levels.find((level) => level.id === form.levelId);
  const selectedCity = cities.find((city) => city.id === cityId);
  const selectedVenue = venues.find((venue) => venue.id === form.venueId);
  const timeZone = getDeviceTimeZone();

  const submit = (): void => {
    const nextErrors = validateGameForm(form);
    setErrors(nextErrors);
    setServerError(null);
    if (!isValid(nextErrors)) return;
    const start = zonedTimeToUtc(form.date, form.time, timeZone);
    if (!start) return;
    mutation.mutate(
      {
        sportId: form.sportId,
        name: form.name.trim(),
        levelId: form.levelId || null,
        venueId: form.venueMode === 'venue' ? form.venueId || null : null,
        customAddress: form.venueMode === 'custom' ? form.customAddress.trim() : null,
        startDateTimeUtc: start.toISOString(),
        durationMinutes: form.durationMinutes,
        timeZoneId: timeZone,
        maxPlayers: form.maxPlayers,
        minParticipants,
        maxPlayersPerBooking,
        priceAmount: Number(form.priceAmount.replace(',', '.')) || 0,
        currency: 'RUB',
        description: form.description.trim() || null,
        rules: form.rules.trim() || null,
        visibility: form.visibility,
        cancellationDeadlineHours: form.cancellationDeadlineHours,
        format,
        maxTeams: format === 'Tournament' ? maxTeams : null,
        maxTeamSize: format === 'Tournament' ? maxTeamSize : null,
        allowPlayerTeams,
      },
      {
        onSuccess: (game) => router.replace(`/game/${game.id}`),
        onError: (error) => setServerError(describeError(error).message),
      },
    );
  };

  if (subscriptionQuery.isLoading) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.createGame.title} onBack={() => router.back()} />
        <View style={styles.skeletonWrap}>
          <FormSkeleton />
        </View>
      </SafeAreaView>
    );
  }

  if (!allowed) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.createGame.title} onBack={() => router.back()} />
        <View style={styles.lockedWrap}>
          <Card style={styles.lockedCard}>
            <Lock size={28} color={colors.warning} strokeWidth={2} />
            <AppText variant="h3">{strings.create.entitlementRequired}</AppText>
            <AppText variant="bodySm" color={colors.muted} align="center">
              {strings.create.entitlementText}
            </AppText>
            <Button
              label={strings.create.goToSubscription}
              onPress={() => router.push('/subscription')}
            />
          </Card>
          {subscriptionQuery.isError ? (
            <ErrorState compact error={subscriptionQuery.error} onRetry={() => void subscriptionQuery.refetch()} />
          ) : null}
        </View>
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.createGame.title}
        subtitle={strings.createGame.subtitle}
        onBack={() => router.back()}
      />
      <ScrollView
        contentContainerStyle={[styles.content, { paddingBottom: 100 + insets.bottom }]}
        keyboardShouldPersistTaps="handled"
        showsVerticalScrollIndicator={false}
      >
        {serverError ? <Notice tone="danger" message={serverError} /> : null}
        <Notice tone="primary" message={strings.create.timezoneNote(timeZone)} />

        <Card style={styles.card}>
          <AppText variant="h3">{strings.createGame.basicSection}</AppText>
          <TextField
            label={strings.createGame.name}
            value={form.name}
            onChangeText={(value) => patch({ name: value })}
            placeholder={strings.createGame.namePlaceholder}
            error={errors.name}
          />
          <SelectField
            label={strings.createGame.sport}
            value={selectedSport?.name ?? ''}
            placeholder={strings.common.choose}
            onPress={() => setSheet('sport')}
            error={errors.sportId}
          />
          <SelectField
            label={strings.createGame.level}
            value={selectedLevel?.name ?? strings.common.anyLevel}
            onPress={() => setSheet('level')}
            disabled={!form.sportId}
          />
        </Card>

        <Card style={styles.card}>
          <AppText variant="h3">{strings.createGame.formatSection}</AppText>
          <View style={styles.switchBlock}>
            <SegmentedControl<GameFormat>
              value={format}
              onChange={setFormat}
              options={[
                { value: 'Game', label: strings.formats.Game },
                { value: 'Training', label: strings.formats.Training },
                { value: 'Leisure', label: strings.formats.Leisure },
                { value: 'Meetup', label: strings.formats.Meetup },
                { value: 'Tournament', label: strings.formats.Tournament },
              ]}
            />
          </View>
          {format === 'Tournament' ? (
            <>
              <Stepper
                label={strings.tournament.maxTeamsLabel}
                value={maxTeams}
                min={2}
                max={32}
                onChange={setMaxTeams}
              />
              <Stepper
                label={strings.tournament.maxTeamSizeLabel}
                value={maxTeamSize}
                min={2}
                max={30}
                onChange={setMaxTeamSize}
              />
              <SwitchRow
                label={strings.tournament.allowPlayerTeams}
                value={allowPlayerTeams}
                onValueChange={setAllowPlayerTeams}
              />
            </>
          ) : null}
        </Card>

        <Card style={styles.card}>
          <AppText variant="h3">{strings.createGame.placeSection}</AppText>
          <View style={styles.switchBlock}>
            <SegmentedControl<'venue' | 'custom'>
              value={form.venueMode}
              onChange={(value) => patch({ venueMode: value, venueId: '', customAddress: '' })}
              options={[
                { value: 'venue', label: strings.createGame.venueModeVenue },
                { value: 'custom', label: strings.createGame.venueModeCustom },
              ]}
            />
          </View>
          {form.venueMode === 'venue' ? (
            <>
              <SelectField
                label={strings.filters.city}
                value={selectedCity?.name ?? strings.common.allCities}
                onPress={() => setSheet('city')}
              />
              <SelectField
                label={strings.createGame.venue}
                value={selectedVenue?.name ?? ''}
                placeholder={strings.createGame.chooseVenue}
                onPress={() => setSheet('venue')}
                error={errors.venueId}
              />
              {selectedVenue ? (
                <AppText variant="caption" color={colors.muted}>
                  {selectedVenue.address}
                </AppText>
              ) : null}
            </>
          ) : (
            <TextField
              label={strings.createGame.customAddress}
              value={form.customAddress}
              onChangeText={(value) => patch({ customAddress: value })}
              placeholder={strings.createGame.addressPlaceholder}
              error={errors.customAddress}
            />
          )}
        </Card>

        <Card style={styles.card}>
          <AppText variant="h3">{strings.createGame.timeSection}</AppText>
          <DateField
            label={strings.createGame.date}
            value={form.date}
            onChange={(value) => patch({ date: value })}
            minDate={todayDateKey()}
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
        </Card>

        <Card style={styles.card}>
          <AppText variant="h3">{strings.createGame.participantsSection}</AppText>
          <Stepper
            label={strings.createGame.maxPlayersPerBooking}
            value={maxPlayersPerBooking}
            min={1}
            max={Math.min(20, form.maxPlayers)}
            onChange={setMaxPlayersPerBooking}
          />
          <Stepper
            label={strings.createGame.minParticipants}
            value={minParticipants}
            min={0}
            max={Math.min(100, form.maxPlayers)}
            onChange={setMinParticipants}
          />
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
            placeholder={strings.createGame.pricePlaceholder}
            error={errors.priceAmount}
            hint={strings.createGame.freeHint}
          />
        </Card>

        <Card style={styles.card}>
          <AppText variant="h3">{strings.createGame.detailsSection}</AppText>
          <TextField
            label={strings.createGame.description}
            value={form.description}
            onChangeText={(value) => patch({ description: value })}
            placeholder={strings.createGame.descriptionPlaceholder}
            multiline
            numberOfLines={4}
            error={errors.description}
          />
          <TextField
            label={strings.createGame.rules}
            value={form.rules}
            onChangeText={(value) => patch({ rules: value })}
            placeholder={strings.createGame.rulesPlaceholder}
            multiline
            numberOfLines={4}
            error={errors.rules}
          />
        </Card>

        <Card style={styles.card}>
          <AppText variant="h3">{strings.createGame.settingsSection}</AppText>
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
          <SwitchRow
            label={strings.filters.freeOnly}
            value={Number(form.priceAmount.replace(',', '.')) === 0}
            onValueChange={(value) => patch({ priceAmount: value ? '0' : '500' })}
          />
        </Card>

        <Button
          label={mutation.isPending ? strings.createGame.submitting : strings.createGame.submit}
          icon={Plus}
          loading={mutation.isPending}
          onPress={submit}
          style={styles.submit}
        />
        {!isValid(errors) ? (
          <AppText variant="caption" color={colors.danger} align="center">
            {strings.createGame.validationErrors}
          </AppText>
        ) : null}
      </ScrollView>

      <BottomSheet visible={sheet === 'sport'} onClose={() => setSheet('none')} title={strings.createGame.sport}>
        {sports.map((sport) => (
          <SheetOption
            key={sport.id}
            title={sport.name}
            selected={sport.id === form.sportId}
            onPress={() => {
              patch({ sportId: sport.id, levelId: '' });
              setSheet('none');
            }}
          />
        ))}
      </BottomSheet>

      <BottomSheet visible={sheet === 'level'} onClose={() => setSheet('none')} title={strings.createGame.level}>
        <SheetOption
          title={strings.common.anyLevel}
          selected={!form.levelId}
          onPress={() => {
            patch({ levelId: '' });
            setSheet('none');
          }}
        />
        {levels.map((level) => (
          <SheetOption
            key={level.id}
            title={level.name}
            selected={level.id === form.levelId}
            onPress={() => {
              patch({ levelId: level.id });
              setSheet('none');
            }}
          />
        ))}
      </BottomSheet>

      <BottomSheet visible={sheet === 'city'} onClose={() => setSheet('none')} title={strings.filters.city}>
        {cities.map((city) => (
          <SheetOption
            key={city.id}
            title={city.name}
            selected={city.id === cityId}
            onPress={() => {
              setCityId(city.id);
              patch({ venueId: '' });
              setSheet('none');
            }}
          />
        ))}
      </BottomSheet>

      <BottomSheet visible={sheet === 'venue'} onClose={() => setSheet('none')} title={strings.createGame.venue}>
        {venues.length === 0 ? (
          <AppText variant="bodySm" color={colors.muted}>
            {strings.common.noData}
          </AppText>
        ) : (
          venues.map((venue) => (
            <SheetOption
              key={venue.id}
              title={venue.name}
              subtitle={venue.address}
              selected={venue.id === form.venueId}
              onPress={() => {
                patch({ venueId: venue.id });
                setSheet('none');
              }}
            />
          ))
        )}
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
  lockedWrap: {
    padding: spacing.xl,
    gap: spacing.md,
  },
  lockedCard: {
    alignItems: 'center',
    gap: spacing.md,
    paddingVertical: spacing.xxl,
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
  switchBlock: {
    gap: spacing.xs,
  },
  field: {
    gap: spacing.xs,
  },
  chipRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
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
  submit: {
    marginTop: spacing.sm,
  },
});
