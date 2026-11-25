import { useRouter } from 'expo-router';
import { Save } from 'lucide-react-native';
import { useEffect, useState } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import type { NotificationPreferences } from '@/api/types';
import { AppText } from '@/components/ui/AppText';
import { Button } from '@/components/ui/Button';
import { Card, Divider } from '@/components/ui/Card';
import { SwitchRow } from '@/components/ui/ListRow';
import { ScreenHeader } from '@/components/ui/Screen';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { ErrorState, Notice } from '@/components/ui/States';
import { colors, spacing } from '@/design/tokens';
import { useNotificationPreferences } from '@/hooks/queries';
import { useUpdateNotificationPreferences } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';
import { getNotificationTypeLabel, NOTIFICATION_PREFERENCE_TYPES } from '@/lib/notifications';

const DEFAULT_PREFS: NotificationPreferences = {
  pushEnabled: true,
  emailEnabled: true,
  perType: {},
};

export default function NotificationSettingsScreen() {
  const router = useRouter();
  const query = useNotificationPreferences();
  const mutation = useUpdateNotificationPreferences();

  const [prefs, setPrefs] = useState<NotificationPreferences>(DEFAULT_PREFS);
  const [initialized, setInitialized] = useState(false);
  const [saved, setSaved] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (initialized || !query.data) return;
    setPrefs({
      pushEnabled: query.data.pushEnabled ?? true,
      emailEnabled: query.data.emailEnabled ?? true,
      perType: query.data.perType ?? {},
    });
    setInitialized(true);
  }, [query.data, initialized]);

  const setPerType = (type: string, value: boolean): void => {
    setPrefs((current) => ({
      ...current,
      perType: { ...current.perType, [type]: value },
    }));
  };

  const save = (): void => {
    setError(null);
    setSaved(false);
    mutation.mutate(prefs, {
      onSuccess: () => setSaved(true),
      onError: (mutationError) => setError(describeError(mutationError).message),
    });
  };

  if (query.isLoading) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.notificationSettings.title} onBack={() => router.back()} />
        <View style={styles.skeletonWrap}>
          <FormSkeleton />
        </View>
      </SafeAreaView>
    );
  }

  if (query.isError) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.notificationSettings.title} onBack={() => router.back()} />
        <ErrorState
          error={query.error}
          title={strings.notificationSettings.errorLoad}
          onRetry={() => void query.refetch()}
        />
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.notificationSettings.title}
        subtitle={strings.notificationSettings.subtitle}
        onBack={() => router.back()}
      />
      <ScrollView contentContainerStyle={styles.content} showsVerticalScrollIndicator={false}>
        {saved ? <Notice tone="success" message={strings.notificationSettings.successTitle} /> : null}
        {error ? <Notice tone="danger" message={error} /> : null}

        <Card style={styles.card}>
          <SwitchRow
            label={strings.notificationSettings.push}
            description={strings.notificationSettings.pushHint}
            value={prefs.pushEnabled}
            onValueChange={(value) => setPrefs((current) => ({ ...current, pushEnabled: value }))}
          />
          <Divider />
          <SwitchRow
            label={strings.notificationSettings.email}
            description={strings.notificationSettings.emailHint}
            value={prefs.emailEnabled}
            onValueChange={(value) => setPrefs((current) => ({ ...current, emailEnabled: value }))}
          />
        </Card>

        <Card style={styles.card}>
          <AppText variant="h3">{strings.notificationSettings.perType}</AppText>
          <AppText variant="bodySm" color={colors.muted}>
            {strings.notificationSettings.perTypeHint}
          </AppText>
          {NOTIFICATION_PREFERENCE_TYPES.map((type) => (
            <SwitchRow
              key={type}
              label={getNotificationTypeLabel(type)}
              value={prefs.perType[type] ?? true}
              onValueChange={(value) => setPerType(type, value)}
            />
          ))}
        </Card>

        <Button
          label={mutation.isPending ? strings.notificationSettings.saving : strings.notificationSettings.save}
          icon={Save}
          loading={mutation.isPending}
          onPress={save}
        />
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
  skeletonWrap: {
    padding: spacing.xl,
  },
  card: {
    gap: spacing.xs,
  },
});
