import { useRouter } from 'expo-router';
import { Check, Funnel, RotateCcw } from 'lucide-react-native';
import { useMemo, useState } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { GameCard } from '@/components/domain/GameCard';
import { AppText } from '@/components/ui/AppText';
import { BottomSheet, SheetOption } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Chip } from '@/components/ui/Chip';
import { DateField, TimeField } from '@/components/ui/DateTimeField';
import { SelectField, SectionHeader, SwitchRow } from '@/components/ui/ListRow';
import { ScreenHeader } from '@/components/ui/Screen';
import { SearchBar } from '@/components/ui/SearchBar';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { TextField } from '@/components/ui/TextField';
import { colors, sizes, spacing } from '@/design/tokens';
import { useCities, useGamesPreview, useSportLevels, useSports } from '@/hooks/queries';
import { strings } from '@/i18n';
import {
  countActiveFilters,
  createDefaultFilters,
  SORT_OPTIONS,
  type GameFilters,
} from '@/lib/filters';
import { useFilters } from '@/state/FilterContext';

/** Поиск и фильтры каталога: живой предпросмотр результата + применение. */
export default function SearchScreen() {
  const router = useRouter();
  const { filters, setFilters } = useFilters();
  const [draft, setDraft] = useState<GameFilters>(filters);
  const [levelSheet, setLevelSheet] = useState(false);
  const [citySheet, setCitySheet] = useState(false);
  const [sportSheet, setSportSheet] = useState(false);

  const { data: sports = [] } = useSports();
  const { data: levels = [] } = useSportLevels(draft.sportId);
  const { data: cities = [] } = useCities();
  const preview = useGamesPreview(draft, 5);

  const activeCount = countActiveFilters(draft);
  const selectedSport = sports.find((sport) => sport.id === draft.sportId);
  const selectedLevel = levels.find((level) => level.id === draft.levelId);
  const selectedCity = cities.find((city) => city.id === draft.cityId);
  const previewGames = preview.data?.items ?? [];

  const patch = (next: Partial<GameFilters>): void =>
    setDraft((current) => ({ ...current, ...next }));

  const apply = (): void => {
    setFilters(draft);
    router.back();
  };

  const reset = (): void => {
    const empty = createDefaultFilters();
    setDraft(empty);
    setFilters(empty);
  };

  const sportOptions = useMemo(
    () => [{ id: '', name: strings.common.allSports }, ...sports],
    [sports],
  );

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.filters.title}
        subtitle={strings.filters.subtitle}
        onBack={() => router.back()}
        right={
          activeCount > 0 ? (
            <Chip label={strings.filters.active(activeCount)} selected onPress={reset} compact />
          ) : undefined
        }
      />
      <ScrollView
        contentContainerStyle={styles.content}
        keyboardShouldPersistTaps="handled"
        showsVerticalScrollIndicator={false}
      >
        <SearchBar
          editable
          value={draft.query}
          onChangeText={(value) => patch({ query: value })}
        />

        <View style={styles.section}>
          <SectionHeader title={strings.filters.sport} />
          <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={styles.chipRow}>
            {sportOptions.map((sport) => (
              <Chip
                key={sport.id || 'all'}
                label={sport.name}
                selected={draft.sportId === (sport.id || null)}
                onPress={() => patch({ sportId: sport.id || null, levelId: null })}
              />
            ))}
          </ScrollView>
        </View>

        <View style={styles.row}>
          <SelectField
            label={strings.filters.sport}
            value={selectedSport?.name ?? strings.common.allSports}
            onPress={() => setSportSheet(true)}
            style={styles.rowItem}
          />
          <SelectField
            label={strings.filters.level}
            value={selectedLevel?.name ?? strings.common.anyLevel}
            onPress={() => setLevelSheet(true)}
            disabled={!draft.sportId}
            style={styles.rowItem}
          />
        </View>

        <SelectField
          label={strings.filters.city}
          value={selectedCity?.name ?? strings.common.allCities}
          onPress={() => setCitySheet(true)}
        />

        <View style={styles.row}>
          <DateField
            label={strings.filters.dateFrom}
            value={draft.dateFrom}
            onChange={(value) => patch({ dateFrom: value })}
            placeholder={strings.filters.dateAny}
            style={styles.rowItem}
          />
          <DateField
            label={strings.filters.dateTo}
            value={draft.dateTo}
            onChange={(value) => patch({ dateTo: value })}
            placeholder={strings.filters.dateAny}
            minDate={draft.dateFrom ?? undefined}
            style={styles.rowItem}
          />
        </View>

        <View style={styles.row}>
          <TimeField
            label={strings.filters.timeFrom}
            value={draft.timeFrom}
            onChange={(value) => patch({ timeFrom: value })}
            style={styles.rowItem}
          />
          <TimeField
            label={strings.filters.timeTo}
            value={draft.timeTo}
            onChange={(value) => patch({ timeTo: value })}
            style={styles.rowItem}
          />
        </View>

        <TextField
          label={strings.filters.price}
          value={draft.maxPrice}
          onChangeText={(value) => patch({ maxPrice: value.replace(/[^\d]/g, '') })}
          placeholder={strings.filters.pricePlaceholder}
          keyboardType="number-pad"
        />

        <View style={styles.switches}>
          <SwitchRow
            label={strings.filters.freeOnly}
            value={draft.freeOnly}
            onValueChange={(value) => patch({ freeOnly: value })}
          />
          <SwitchRow
            label={strings.filters.onlyWithPlaces}
            value={draft.status === 'Open'}
            onValueChange={(value) => patch({ status: value ? 'Open' : '' })}
          />
        </View>

        <View style={styles.section}>
          <SectionHeader title={strings.filters.sort} />
          <View style={styles.sortRow}>
            {SORT_OPTIONS.map((option) => (
              <Chip
                key={option.value}
                label={option.label}
                selected={draft.sort === option.value}
                onPress={() => patch({ sort: option.value })}
              />
            ))}
          </View>
        </View>

        <View style={styles.section}>
          <SectionHeader
            title={strings.filters.results}
            subtitle={preview.data ? strings.feed.found(preview.data.totalCount) : undefined}
          />
          {preview.isLoading ? (
            <AppText variant="bodySm" color={colors.muted}>
              {strings.common.loading}
            </AppText>
          ) : preview.isError ? (
            <ErrorState compact error={preview.error} onRetry={() => void preview.refetch()} />
          ) : previewGames.length === 0 ? (
            <EmptyState
              compact
              icon={Funnel}
              title={strings.filters.noResultsTitle}
              message={strings.filters.noResultsText}
            />
          ) : (
            <View style={styles.previewList}>
              {previewGames.map((game) => (
                <GameCard
                  key={game.id}
                  game={game}
                  onPress={() => router.push(`/game/${game.id}`)}
                  showParticipation={false}
                />
              ))}
            </View>
          )}
        </View>
      </ScrollView>

      <View style={styles.footer}>
        <Button
          label={strings.filters.reset}
          variant="secondary"
          icon={RotateCcw}
          onPress={reset}
          fullWidth={false}
          style={styles.footerSecondary}
        />
        <Button
          label={strings.filters.apply}
          icon={Check}
          onPress={apply}
          style={styles.footerPrimary}
        />
      </View>

      <BottomSheet
        visible={sportSheet}
        onClose={() => setSportSheet(false)}
        title={strings.filters.sport}
      >
        {sportOptions.map((sport) => (
          <SheetOption
            key={sport.id || 'all'}
            title={sport.name}
            selected={draft.sportId === (sport.id || null)}
            onPress={() => {
              patch({ sportId: sport.id || null, levelId: null });
              setSportSheet(false);
            }}
          />
        ))}
      </BottomSheet>

      <BottomSheet
        visible={levelSheet}
        onClose={() => setLevelSheet(false)}
        title={strings.filters.level}
      >
        <SheetOption
          title={strings.common.anyLevel}
          selected={!draft.levelId}
          onPress={() => {
            patch({ levelId: null });
            setLevelSheet(false);
          }}
        />
        {levels.map((level) => (
          <SheetOption
            key={level.id}
            title={level.name}
            selected={level.id === draft.levelId}
            onPress={() => {
              patch({ levelId: level.id });
              setLevelSheet(false);
            }}
          />
        ))}
      </BottomSheet>

      <BottomSheet
        visible={citySheet}
        onClose={() => setCitySheet(false)}
        title={strings.filters.city}
      >
        <SheetOption
          title={strings.common.allCities}
          selected={!draft.cityId}
          onPress={() => {
            patch({ cityId: null });
            setCitySheet(false);
          }}
        />
        {cities.map((city) => (
          <SheetOption
            key={city.id}
            title={city.name}
            selected={city.id === draft.cityId}
            onPress={() => {
              patch({ cityId: city.id });
              setCitySheet(false);
            }}
          />
        ))}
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
    paddingHorizontal: sizes.screenPadding,
    paddingBottom: spacing.huge,
    gap: spacing.lg,
  },
  section: {
    gap: spacing.sm,
  },
  row: {
    flexDirection: 'row',
    gap: spacing.md,
  },
  rowItem: {
    flex: 1,
  },
  chipRow: {
    gap: spacing.sm,
    paddingVertical: spacing.xs,
  },
  sortRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
  },
  switches: {
    gap: spacing.xs,
  },
  previewList: {
    gap: spacing.md,
  },
  footer: {
    flexDirection: 'row',
    gap: spacing.sm,
    paddingHorizontal: sizes.screenPadding,
    paddingTop: spacing.md,
    paddingBottom: spacing.lg,
    borderTopWidth: StyleSheet.hairlineWidth,
    borderTopColor: colors.line,
    backgroundColor: colors.surface,
  },
  footerSecondary: {
    paddingHorizontal: spacing.lg,
  },
  footerPrimary: {
    flex: 1,
  },
});
