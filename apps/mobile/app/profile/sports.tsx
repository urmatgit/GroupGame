import { useQueries } from '@tanstack/react-query';
import { useRouter } from 'expo-router';
import { Check, Save, Volleyball } from 'lucide-react-native';
import { useEffect, useState } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { catalogApi, usersApi } from '@/api/endpoints';
import { queryKeys } from '@/api/queryKeys';
import { AppText } from '@/components/ui/AppText';
import { BottomSheet, SheetOption } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { ScreenHeader } from '@/components/ui/Screen';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { ErrorState, Notice } from '@/components/ui/States';
import { colors, radius, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useProfile, useSports } from '@/hooks/queries';
import { useUpdateSports } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';

export default function SportsScreen() {
  const router = useRouter();
  const { updateUser } = useAuth();
  const sportsQuery = useSports();
  const profileQuery = useProfile();
  const updateSports = useUpdateSports();

  const sports = sportsQuery.data ?? [];
  const levelsQueries = useQueries({
    queries: sports.map((sport) => ({
      queryKey: queryKeys.sportLevels(sport.id),
      queryFn: () => catalogApi.levels(sport.id),
      staleTime: 10 * 60_000,
    })),
  });

  const [selection, setSelection] = useState<Record<string, string>>({});
  const [initialized, setInitialized] = useState(false);
  const [activeSportId, setActiveSportId] = useState<string | null>(null);
  const [serverError, setServerError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    if (initialized || !profileQuery.data) return;
    const next: Record<string, string> = {};
    for (const sport of profileQuery.data.sports ?? []) {
      if (sport.levelId) next[sport.sportId] = sport.levelId;
      else next[sport.sportId] = '';
    }
    setSelection(next);
    setInitialized(true);
  }, [profileQuery.data, initialized]);

  const activeSportIndex = sports.findIndex((sport) => sport.id === activeSportId);
  const activeLevels =
    activeSportIndex >= 0 ? levelsQueries[activeSportIndex]?.data ?? [] : [];

  const save = (): void => {
    setServerError(null);
    setSaved(false);
    const payload = Object.entries(selection)
      .filter(([, levelId]) => levelId !== undefined)
      .map(([sportId, levelId]) => ({ sportId, levelId: levelId || null }));
    updateSports.mutate(
      { sports: payload },
      {
        onSuccess: (user) => {
          updateUser(user);
          setSaved(true);
        },
        onError: (error) => setServerError(describeError(error).message),
      },
    );
  };

  if (sportsQuery.isLoading || profileQuery.isLoading) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.sports.title} onBack={() => router.back()} />
        <View style={styles.skeletonWrap}>
          <FormSkeleton />
        </View>
      </SafeAreaView>
    );
  }

  if (sportsQuery.isError) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.sports.title} onBack={() => router.back()} />
        <ErrorState
          error={sportsQuery.error}
          title={strings.sports.errorTitle}
          onRetry={() => void sportsQuery.refetch()}
        />
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.sports.title}
        subtitle={strings.sports.subtitle}
        onBack={() => router.back()}
      />
      <ScrollView contentContainerStyle={styles.content} showsVerticalScrollIndicator={false}>
        {saved ? <Notice tone="success" message={strings.sports.successTitle} /> : null}
        {serverError ? <Notice tone="danger" message={serverError} /> : null}

        {sports.length === 0 ? (
          <ErrorState title={strings.sports.noSports} />
        ) : (
          sports.map((sport) => {
            const index = sports.findIndex((item) => item.id === sport.id);
            const levels = levelsQueries[index]?.data ?? [];
            const selectedLevelId = selection[sport.id];
            const levelName = levels.find((level) => level.id === selectedLevelId)?.name;
            const selected = selectedLevelId !== undefined;
            return (
              <Pressable
                key={sport.id}
                onPress={() => setActiveSportId(sport.id)}
                accessibilityRole="button"
                accessibilityLabel={sport.name}
                accessibilityState={{ selected }}
                style={({ pressed }) => [
                  styles.sportCard,
                  selected ? styles.sportSelected : null,
                  pressed ? styles.pressed : null,
                ]}
              >
                <View style={styles.sportIcon}>
                  <Volleyball size={20} color={colors.primary} strokeWidth={2} />
                </View>
                <View style={styles.flex}>
                  <AppText variant="bodyStrong">{sport.name}</AppText>
                  <AppText variant="caption" color={colors.muted}>
                    {levelName ?? strings.sports.chooseLevel}
                  </AppText>
                </View>
                {selected ? <Check size={20} color={colors.success} strokeWidth={2.6} /> : null}
              </Pressable>
            );
          })
        )}

        <Button
          label={updateSports.isPending ? strings.sports.saving : strings.sports.save}
          icon={Save}
          loading={updateSports.isPending}
          onPress={save}
        />
      </ScrollView>

      <BottomSheet
        visible={activeSportId !== null}
        onClose={() => setActiveSportId(null)}
        title={strings.sports.title}
        subtitle={sports[activeSportIndex]?.name}
      >
        <SheetOption
          title={strings.common.notSet}
          selected={activeSportId ? selection[activeSportId] === '' : false}
          onPress={() => {
            if (activeSportId) {
              setSelection((current) => ({ ...current, [activeSportId]: '' }));
            }
            setActiveSportId(null);
          }}
        />
        {activeLevels.map((level) => (
          <SheetOption
            key={level.id}
            title={level.name}
            selected={activeSportId ? selection[activeSportId] === level.id : false}
            onPress={() => {
              if (activeSportId) {
                setSelection((current) => ({ ...current, [activeSportId]: level.id }));
              }
              setActiveSportId(null);
            }}
          />
        ))}
        {activeLevels.length === 0 ? (
          <AppText variant="bodySm" color={colors.muted}>
            {strings.sports.errorLevels}
          </AppText>
        ) : null}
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
    gap: spacing.sm,
  },
  sportCard: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
    minHeight: 64,
    padding: spacing.md,
    borderRadius: radius.lg,
    borderWidth: 1.5,
    borderColor: colors.line,
    backgroundColor: colors.surface,
  },
  sportSelected: {
    borderColor: colors.primary,
    backgroundColor: colors.primary50,
  },
  pressed: {
    opacity: 0.85,
  },
  sportIcon: {
    width: 40,
    height: 40,
    borderRadius: radius.md,
    backgroundColor: colors.surface,
    alignItems: 'center',
    justifyContent: 'center',
  },
  flex: {
    flex: 1,
    gap: 2,
  },
});
