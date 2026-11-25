import { useLocalSearchParams, useRouter } from 'expo-router';
import { Flag } from 'lucide-react-native';
import { useState } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import type { ComplaintCategory, ComplaintTargetType } from '@/api/types';
import { AppText } from '@/components/ui/AppText';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { Chip } from '@/components/ui/Chip';
import { ListRow } from '@/components/ui/ListRow';
import { ScreenHeader } from '@/components/ui/Screen';
import { ErrorState, Notice } from '@/components/ui/States';
import { TextField } from '@/components/ui/TextField';
import { colors, spacing } from '@/design/tokens';
import { useGame } from '@/hooks/queries';
import { useCreateComplaint } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';
import { isValid, validateReportForm } from '@/lib/validators';

const CATEGORIES: ComplaintCategory[] = [
  'NoShow',
  'Insult',
  'AggressiveBehavior',
  'Fraud',
  'InappropriateContent',
  'Other',
];

export default function ComplaintScreen() {
  const params = useLocalSearchParams<{
    targetType?: string;
    targetGameId?: string;
    targetUserId?: string;
  }>();
  const router = useRouter();
  const mutation = useCreateComplaint();

  const targetType: ComplaintTargetType =
    params.targetType === 'User' || params.targetType === 'Game' ? params.targetType : 'Game';
  const targetGameId = typeof params.targetGameId === 'string' ? params.targetGameId : undefined;
  const targetUserId = typeof params.targetUserId === 'string' ? params.targetUserId : undefined;
  const gameQuery = useGame(targetGameId);

  const [category, setCategory] = useState<ComplaintCategory | ''>('');
  const [description, setDescription] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [serverError, setServerError] = useState<string | null>(null);
  const [success, setSuccess] = useState(false);

  const submit = (): void => {
    const nextErrors = validateReportForm({ category, description });
    setErrors(nextErrors);
    setServerError(null);
    if (!isValid(nextErrors) || !category) return;
    mutation.mutate(
      {
        targetType,
        targetGameId: targetType === 'Game' ? targetGameId : undefined,
        targetUserId: targetType === 'User' ? targetUserId : undefined,
        category,
        description: description.trim(),
      },
      {
        onSuccess: () => setSuccess(true),
        onError: (error) => setServerError(describeError(error).message),
      },
    );
  };

  if (success) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.complaint.title} onBack={() => router.back()} />
        <View style={styles.content}>
          <Notice
            tone="success"
            icon={Flag}
            title={strings.complaint.successTitle}
            message={strings.complaint.successText}
          />
          <Button label={strings.complaint.backToGame} onPress={() => router.back()} />
        </View>
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.complaint.title}
        subtitle={strings.complaint.subtitle}
        onBack={() => router.back()}
      />
      <ScrollView
        contentContainerStyle={styles.content}
        keyboardShouldPersistTaps="handled"
        showsVerticalScrollIndicator={false}
      >
        <Card style={styles.card}>
          <AppText variant="h3">{strings.complaint.target}</AppText>
          <ListRow
            title={strings.complaint.targetGame}
            subtitle={targetType === 'Game' ? gameQuery.data?.name : undefined}
            value={targetType === 'Game' ? undefined : undefined}
          />
          {targetType === 'Game' && gameQuery.isError ? (
            <ErrorState compact error={gameQuery.error} />
          ) : null}
        </Card>

        <Card style={styles.card}>
          <AppText variant="h3">{strings.complaint.category}</AppText>
          <View style={styles.chips}>
            {CATEGORIES.map((item) => (
              <Chip
                key={item}
                label={strings.complaint.categories[item] ?? item}
                selected={category === item}
                onPress={() => setCategory(item)}
              />
            ))}
          </View>
          {errors.category ? (
            <AppText variant="caption" color={colors.danger}>
              {errors.category}
            </AppText>
          ) : null}
        </Card>

        <TextField
          label={strings.complaint.description}
          value={description}
          onChangeText={setDescription}
          placeholder={strings.complaint.descriptionPlaceholder}
          multiline
          numberOfLines={5}
          error={errors.description}
        />

        <Notice tone="neutral" message={strings.complaint.anonymousNote} />
        {serverError ? <Notice tone="danger" message={serverError} /> : null}

        <Button
          label={mutation.isPending ? strings.complaint.submitting : strings.complaint.submit}
          variant="danger"
          icon={Flag}
          loading={mutation.isPending}
          onPress={submit}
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
  card: {
    gap: spacing.sm,
  },
  chips: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
  },
});
