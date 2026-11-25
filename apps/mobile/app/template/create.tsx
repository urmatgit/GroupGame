import { useRouter } from 'expo-router';
import { CalendarClock, Lock, Repeat } from 'lucide-react-native';
import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView, useSafeAreaInsets } from 'react-native-safe-area-context';

import type { TemplateRecurrence } from '@/api/types';
import { AppText } from '@/components/ui/AppText';
import { BottomSheet, SheetOption } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { DateField, TimeField } from '@/components/ui/DateTimeField';
import { SelectField } from '@/components/ui/ListRow';
import { ScreenHeader } from '@/components/ui/Screen';
import { SegmentedControl } from '@/components/ui/SegmentedControl';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { ErrorState, Notice } from '@/components/ui/States';
import { Stepper } from '@/components/ui/Stepper';
import { TextField } from '@/components/ui/TextField';
import { colors, radius, spacing } from '@/design/tokens';
import { useCities, useMySubscription, useSportLevels, useSports, useVenues } from '@/hooks/queries';
import { useCreateTemplate } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { getDeviceTimeZone, todayDateKey } from '@/lib/datetime';
import { describeError } from '@/lib/errors';
import { canCreateTemplate } from '@/lib/subscription';
import {
  isValid,
  validateTemplateForm,
  type TemplateFormValues,
  type ValidationErrors,
} from '@/lib/validators';

const WEEKDAYS = strings.createTemplate.weekdays;

export default function CreateTemplateScreen() {
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const subscriptionQuery = useMySubscription();
  const allowed = canCreateTemplate(subscriptionQuery.data);
  const mutation = useCreateTemplate();
  const { data: sports = [] } = useSports();
  const { data: cities = [] } = useCities();

  const [form, setForm] = useState<TemplateFormValues>({
    name: '',
    sportId: '',
    levelId: '',
    venueId: '',
    recurrence: 'Weekly',
    daysOfWeek: [1, 3],
    startDate: todayDateKey(),
    endMode: 'count',
    endDate: '',
    occurrences: 8,
    startTime: '19:00',
    durationMinutes: 90,
    maxPlayers: 12,
    priceAmount: '0',
  });
  const [cityId, setCityId] = useState<string | null>(null);
  const { data: levels = [] } = useSportLevels(form.sportId);
  const { data: venues = [] } = useVenues(cityId);
  const [errors, setErrors] = useState<ValidationErrors>({});
  const [serverError, setServerError] = useState<string | null>(null);
  const [sheet, setSheet] = useState<'sport' | 'level' | 'city' | 'venue' | 'none'>('none');

  const patch = (next: Partial<TemplateFormValues>): void =>
    setForm((current) => ({ ...current, ...next }));

  const selectedSport = sports.find((sport) => sport.id === form.sportId);
  const selectedLevel = levels.find((level) => level.id === form.levelId);
  const selectedCity = cities.find((city) => city.id === cityId);
  const selectedVenue = venues.find((venue) => venue.id === form.venueId);

  const toggleDay = (day: number): void => {
    const exists = form.daysOfWeek.includes(day);
    patch({
      daysOfWeek: exists
        ? form.daysOfWeek.filter((item) => item !== day)
        : [...form.daysOfWeek, day].sort((a, b) => a - b),
    });
  };

  const submit = (): void => {
    const nextErrors = validateTemplateForm(form);
    setErrors(nextErrors);
    setServerError(null);
    if (!isValid(nextErrors)) return;
    mutation.mutate(
      {
        name: form.name.trim(),
        sportId: form.sportId,
        venueId: form.venueId || null,
        levelId: form.levelId || null,
        durationMinutes: form.durationMinutes,
        startTimeLocal: `${form.startTime}:00`,
        recurrence: form.recurrence,
        daysOfWeek: form.recurrence === 'SelectedDays' ? form.daysOfWeek : undefined,
        startDate: form.startDate,
        endDate: form.endMode === 'date' ? form.endDate : null,
        occurrences: form.endMode === 'count' ? form.occurrences : null,
        maxPlayers: form.maxPlayers,
        priceAmount: Number(form.priceAmount.replace(',', '.')) || 0,
        currency: 'RUB',
        timeZoneId: getDeviceTimeZone(),
        cancellationDeadlineHours: 3,
      },
      {
        onSuccess: (template) => router.replace(`/template/${template.id}`),
        onError: (error) => setServerError(describeError(error).message),
      },
    );
  };

  if (subscriptionQuery.isLoading) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.createTemplate.title} onBack={() => router.back()} />
        <View style={styles.skeletonWrap}>
          <FormSkeleton />
        </View>
      </SafeAreaView>
    );
  }

  if (!allowed) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.createTemplate.title} onBack={() => router.back()} />
        <View style={styles.lockedWrap}>
          <Card style={styles.lockedCard}>
            <Lock size={28} color={colors.warning} strokeWidth={2} />
            <AppText variant="h3">{strings.create.entitlementRequired}</AppText>
            <AppText variant="bodySm" color={colors.muted} align="center">
              {strings.create.entitlementTemplateText}
            </AppText>
            <Button
              label={strings.create.goToSubscription}
              onPress={() => router.push('/subscription')}
            />
          </Card>
        </View>
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.createTemplate.title}
        subtitle={strings.createTemplate.subtitle}
        onBack={() => router.back()}
      />
      <ScrollView
        contentContainerStyle={[styles.content, { paddingBottom: 100 + insets.bottom }]}
        keyboardShouldPersistTaps="handled"
        showsVerticalScrollIndicator={false}
      >
        {serverError ? <Notice tone="danger" message={serverError} /> : null}
        <Notice tone="primary" message={strings.create.timezoneNote(getDeviceTimeZone())} />

        <Card style={styles.card}>
          <AppText variant="h3">{strings.createGame.basicSection}</AppText>
          <TextField
            label={strings.createTemplate.name}
            value={form.name}
            onChangeText={(value) => patch({ name: value })}
            placeholder={strings.createTemplate.namePlaceholder}
            error={errors.name}
          />
          <SelectField
            label={strings.createTemplate.sport}
            value={selectedSport?.name ?? ''}
            placeholder={strings.common.choose}
            onPress={() => setSheet('sport')}
            error={errors.sportId}
          />
          <SelectField
            label={strings.createTemplate.level}
            value={selectedLevel?.name ?? strings.common.anyLevel}
            onPress={() => setSheet('level')}
            disabled={!form.sportId}
          />
          <SelectField
            label={strings.filters.city}
            value={selectedCity?.name ?? strings.common.allCities}
            onPress={() => setSheet('city')}
          />
          <SelectField
            label={strings.createTemplate.venue}
            value={selectedVenue?.name ?? ''}
            placeholder={strings.createGame.chooseVenue}
            onPress={() => setSheet('venue')}
          />
        </Card>

        <Card style={styles.card}>
          <AppText variant="h3">{strings.createTemplate.recurrence}</AppText>
          <SegmentedControl<TemplateRecurrence>
            value={form.recurrence}
            onChange={(value) => patch({ recurrence: value })}
            options={[
              { value: 'Daily', label: strings.createTemplate.daily },
              { value: 'Weekly', label: strings.createTemplate.weekly },
              { value: 'SelectedDays', label: strings.createTemplate.selectedDays },
            ]}
          />

          {form.recurrence === 'SelectedDays' ? (
            <View style={styles.daysBlock}>
              <AppText variant="label" color={colors.inkSoft}>
                {strings.createTemplate.daysOfWeek}
              </AppText>
              <View style={styles.daysRow}>
                {WEEKDAYS.map((label, index) => {
                  const day = index + 1;
                  const selected = form.daysOfWeek.includes(day);
                  return (
                    <Pressable
                      key={label}
                      onPress={() => toggleDay(day)}
                      accessibilityRole="button"
                      accessibilityLabel={label}
                      accessibilityState={{ selected }}
                      style={[styles.dayChip, selected ? styles.daySelected : null]}
                    >
                      <AppText
                        variant="caption"
                        color={selected ? colors.white : colors.inkSoft}
                        weight={selected ? '600' : '400'}
                      >
                        {label}
                      </AppText>
                    </Pressable>
                  );
                })}
              </View>
              {errors.daysOfWeek ? (
                <AppText variant="caption" color={colors.danger}>
                  {errors.daysOfWeek}
                </AppText>
              ) : null}
            </View>
          ) : null}

          <DateField
            label={strings.createTemplate.startDate}
            value={form.startDate}
            onChange={(value) => patch({ startDate: value })}
            minDate={todayDateKey()}
            error={errors.startDate}
          />
          <TimeField
            label={strings.createTemplate.startTime}
            value={form.startTime}
            onChange={(value) => patch({ startTime: value })}
            error={errors.startTime}
          />
          <SegmentedControl<'date' | 'count'>
            value={form.endMode}
            onChange={(value) => patch({ endMode: value })}
            options={[
              { value: 'count', label: strings.createTemplate.endByCount },
              { value: 'date', label: strings.createTemplate.endByDate },
            ]}
          />
          {form.endMode === 'date' ? (
            <DateField
              label={strings.createTemplate.endDate}
              value={form.endDate || null}
              onChange={(value) => patch({ endDate: value })}
              minDate={form.startDate}
              error={errors.endDate}
            />
          ) : (
            <Stepper
              label={strings.createTemplate.occurrences}
              value={form.occurrences}
              onChange={(value) => patch({ occurrences: value })}
              min={1}
              max={52}
              suffix={strings.plural.games[2]}
              error={errors.occurrences}
            />
          )}
        </Card>

        <Card style={styles.card}>
          <AppText variant="h3">{strings.createGame.participantsSection}</AppText>
          <Stepper
            label={strings.createTemplate.duration}
            value={form.durationMinutes}
            onChange={(value) => patch({ durationMinutes: value })}
            min={30}
            max={480}
            step={15}
            suffix={strings.common.minutesShort}
            error={errors.durationMinutes}
          />
          <Stepper
            label={strings.createTemplate.maxPlayers}
            value={form.maxPlayers}
            onChange={(value) => patch({ maxPlayers: value })}
            min={2}
            max={50}
            suffix={strings.common.players}
            error={errors.maxPlayers}
          />
          <TextField
            label={strings.createTemplate.price}
            value={form.priceAmount}
            onChangeText={(value) => patch({ priceAmount: value.replace(',', '.') })}
            keyboardType="decimal-pad"
            error={errors.priceAmount}
            hint={strings.createGame.freeHint}
          />
        </Card>

        <Button
          label={mutation.isPending ? strings.createTemplate.submitting : strings.createTemplate.submit}
          icon={CalendarClock}
          loading={mutation.isPending}
          onPress={submit}
        />
        {!isValid(errors) ? (
          <AppText variant="caption" color={colors.danger} align="center">
            {strings.createGame.validationErrors}
          </AppText>
        ) : null}
      </ScrollView>

      <BottomSheet visible={sheet === 'sport'} onClose={() => setSheet('none')} title={strings.createTemplate.sport}>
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

      <BottomSheet visible={sheet === 'level'} onClose={() => setSheet('none')} title={strings.createTemplate.level}>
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

      <BottomSheet visible={sheet === 'venue'} onClose={() => setSheet('none')} title={strings.createTemplate.venue}>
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
  },
  lockedCard: {
    alignItems: 'center',
    gap: spacing.md,
    paddingVertical: spacing.xxl,
  },
  card: {
    gap: spacing.md,
  },
  daysBlock: {
    gap: spacing.xs,
  },
  daysRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.xs,
  },
  dayChip: {
    width: 44,
    height: 44,
    borderRadius: radius.md,
    borderWidth: 1,
    borderColor: colors.line,
    backgroundColor: colors.surface,
    alignItems: 'center',
    justifyContent: 'center',
  },
  daySelected: {
    backgroundColor: colors.primary,
    borderColor: colors.primary,
  },
});
