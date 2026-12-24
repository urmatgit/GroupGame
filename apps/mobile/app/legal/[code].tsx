import { useLocalSearchParams, useRouter } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { useMemo } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { legalApi } from '@/api/endpoints';
import { AppText } from '@/components/ui/AppText';
import { Card } from '@/components/ui/Card';
import { ScreenHeader } from '@/components/ui/Screen';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { ErrorState } from '@/components/ui/States';
import { colors, spacing } from '@/design/tokens';
import { strings } from '@/i18n';

function clean(value: string): string {
  return value.replace(/\*\*/g, '').replace(/`/g, '');
}

function renderMarkdown(content: string) {
  const lines = content.replace(/\r\n?/g, '\n').split('\n');
  return lines.map((raw, index) => {
    const line = raw.trim();
    if (!line) return <View key={`gap-${index}`} style={styles.gap} />;
    if (line.startsWith('# ')) return null;
    if (line.startsWith('## ')) {
      return (
        <AppText key={`h-${index}`} variant="h3" style={styles.heading}>
          {clean(line.slice(3))}
        </AppText>
      );
    }
    if (line.startsWith('### ')) {
      return (
        <AppText key={`h-${index}`} variant="bodyStrong" style={styles.heading}>
          {clean(line.slice(4))}
        </AppText>
      );
    }
    if (line.startsWith('- ')) {
      return (
        <AppText key={`li-${index}`} variant="bodySm" color={colors.inkSoft} style={styles.paragraph}>
          • {clean(line.slice(2))}
        </AppText>
      );
    }
    return (
      <AppText key={`p-${index}`} variant="bodySm" color={colors.inkSoft} style={styles.paragraph}>
        {clean(line)}
      </AppText>
    );
  });
}

export default function LegalDocumentScreen() {
  const router = useRouter();
  const params = useLocalSearchParams<{ code: string }>();
  const code = typeof params.code === 'string' ? params.code : '';
  const query = useQuery({
    queryKey: ['legal', code],
    queryFn: () => legalApi.get(code),
    enabled: Boolean(code),
    staleTime: 5 * 60_000,
    retry: false,
  });
  const body = useMemo(() => renderMarkdown(query.data?.content ?? ''), [query.data?.content]);

  if (query.isLoading) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.legal.title} onBack={() => router.back()} />
        <View style={styles.skeleton}>
          <FormSkeleton />
        </View>
      </SafeAreaView>
    );
  }

  if (query.isError || !query.data) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.legal.title} onBack={() => router.back()} />
        {query.isError ? (
          <ErrorState error={query.error} onRetry={() => void query.refetch()} />
        ) : (
          <View style={styles.content}>
            <AppText variant="body" color={colors.muted}>
              {strings.legal.notFound}
            </AppText>
          </View>
        )}
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={query.data.title}
        subtitle={`${strings.legal.title} · ${query.data.version} / ${query.data.effectiveDate}`}
        onBack={() => router.back()}
      />
      <ScrollView contentContainerStyle={styles.content} showsVerticalScrollIndicator={false}>
        <Card>{body}</Card>
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: colors.bg },
  content: { padding: spacing.md, paddingBottom: spacing.xxl },
  skeleton: { padding: spacing.md },
  gap: { height: spacing.sm },
  heading: { marginTop: spacing.sm },
  paragraph: { marginTop: 2 },
});
