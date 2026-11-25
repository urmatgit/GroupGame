import { LinearGradient } from 'expo-linear-gradient';
import { useRouter } from 'expo-router';
import { CalendarClock, ChevronRight, Lock, Plus, Repeat } from 'lucide-react-native';
import { FlatList, Pressable, RefreshControl, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import type { GameTemplateDto } from '@/api/types';
import { useMySubscription, useTemplates } from '@/hooks/queries';
import { canCreateGame, canCreateTemplate } from '@/lib/subscription';
import { describeTemplateNextOccurrence, describeTemplateSchedule, normalizeTemplateStatus } from '@/lib/template';
import { AppText } from '@/components/ui/AppText';
import { Badge } from '@/components/ui/Badge';
import { EmptyState, ErrorState, Notice } from '@/components/ui/States';
import { Skeleton } from '@/components/ui/Skeleton';
import { colors, radius, shadows, spacing } from '@/design/tokens';
import { strings } from '@/i18n';
import { formatGameWhen } from '@/lib/datetime';

function TemplateCard({ template, onPress }: { template: GameTemplateDto; onPress: () => void }) {
  const status = normalizeTemplateStatus(template.status);
  return (
    <Pressable
      onPress={onPress}
      accessibilityRole="button"
      accessibilityLabel={template.name}
      style={({ pressed }) => [styles.templateCard, pressed ? styles.pressed : null]}
    >
      <View style={styles.templateIcon}>
        <Repeat size={20} color={colors.primary} strokeWidth={2.2} />
      </View>
      <View style={styles.templateText}>
        <View style={styles.templateTitleRow}>
          <AppText variant="bodyStrong" numberOfLines={1} style={styles.templateName}>
            {template.name}
          </AppText>
          <Badge
            label={
              status === 'Active'
                ? strings.createTemplate.statusActive
                : status === 'Paused'
                  ? strings.createTemplate.statusPaused
                  : strings.createTemplate.statusArchived
            }
            tone={status === 'Active' ? 'success' : status === 'Paused' ? 'warning' : 'neutral'}
          />
        </View>
        <AppText variant="bodySm" color={colors.muted} numberOfLines={1}>
          {describeTemplateSchedule(template)}
        </AppText>
        <AppText variant="caption" color={colors.mutedLight} numberOfLines={1}>
          {describeTemplateNextOccurrence(template)}
        </AppText>
      </View>
      <ChevronRight size={18} color={colors.mutedLight} strokeWidth={2} />
    </Pressable>
  );
}

/** Хаб «Создать»: разовая игра, шаблон повторяющейся игры и список шаблонов. */
export default function CreateHubScreen() {
  const router = useRouter();
  const { data: subscription, isLoading: subscriptionLoading } = useMySubscription();
  const templatesQuery = useTemplates();

  const gameAllowed = canCreateGame(subscription);
  const templateAllowed = canCreateTemplate(subscription);
  const showUpsell = !subscriptionLoading && !gameAllowed && !templateAllowed;

  const templates = templatesQuery.data ?? [];

  const header = (
    <View style={styles.header}>
      <AppText variant="h1">{strings.create.title}</AppText>
      <AppText variant="bodySm" color={colors.muted}>
        {strings.create.subtitle}
      </AppText>

      {subscriptionLoading ? (
        <View style={styles.actions}>
          <Skeleton height={132} borderRadius={radius.xl} />
          <Skeleton height={132} borderRadius={radius.xl} />
        </View>
      ) : (
        <View style={styles.actions}>
          <Pressable
            onPress={() => router.push(gameAllowed ? '/game/create' : '/subscription')}
            accessibilityRole="button"
            accessibilityLabel={strings.create.gameTitle}
            style={({ pressed }) => [styles.actionCard, pressed ? styles.pressed : null]}
          >
            <LinearGradient
              colors={['#3B82F6', '#1D4ED8']}
              start={{ x: 0, y: 0 }}
              end={{ x: 1, y: 1 }}
              style={styles.actionGradient}
            >
              <View style={styles.actionIcon}>
                {gameAllowed ? (
                  <Plus size={24} color={colors.white} strokeWidth={2.4} />
                ) : (
                  <Lock size={22} color={colors.white} strokeWidth={2.2} />
                )}
              </View>
              <View style={styles.actionText}>
                <AppText variant="h3" color={colors.white}>
                  {strings.create.gameTitle}
                </AppText>
                <AppText variant="bodySm" color="rgba(255,255,255,0.86)">
                  {strings.create.gameText}
                </AppText>
              </View>
              <ChevronRight size={20} color={colors.white} strokeWidth={2.2} />
            </LinearGradient>
          </Pressable>

          <Pressable
            onPress={() => router.push(templateAllowed ? '/template/create' : '/subscription')}
            accessibilityRole="button"
            accessibilityLabel={strings.create.templateTitle}
            style={({ pressed }) => [styles.actionCard, pressed ? styles.pressed : null]}
          >
            <LinearGradient
              colors={['#1E3A8A', '#0F172A']}
              start={{ x: 0, y: 0 }}
              end={{ x: 1, y: 1 }}
              style={styles.actionGradient}
            >
              <View style={styles.actionIcon}>
                {templateAllowed ? (
                  <CalendarClock size={24} color={colors.white} strokeWidth={2.2} />
                ) : (
                  <Lock size={22} color={colors.white} strokeWidth={2.2} />
                )}
              </View>
              <View style={styles.actionText}>
                <AppText variant="h3" color={colors.white}>
                  {strings.create.templateTitle}
                </AppText>
                <AppText variant="bodySm" color="rgba(255,255,255,0.86)">
                  {strings.create.templateText}
                </AppText>
              </View>
              <ChevronRight size={20} color={colors.white} strokeWidth={2.2} />
            </LinearGradient>
          </Pressable>
        </View>
      )}

      {showUpsell ? (
        <Notice
          tone="warning"
          icon={Lock}
          title={strings.create.entitlementRequired}
          message={strings.create.entitlementText}
          actionLabel={strings.create.goToSubscription}
          onAction={() => router.push('/subscription')}
        />
      ) : null}

      <View style={styles.sectionRow}>
        <AppText variant="h3">{strings.create.templates}</AppText>
        {templates.length > 0 ? (
          <AppText variant="bodySm" color={colors.muted}>
            {templates.length}
          </AppText>
        ) : null}
      </View>

      {templatesQuery.isLoading ? <Skeleton height={84} borderRadius={radius.lg} /> : null}
      {templatesQuery.isError ? (
        <ErrorState
          compact
          error={templatesQuery.error}
          onRetry={() => void templatesQuery.refetch()}
        />
      ) : null}
    </View>
  );

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <FlatList
        data={templates}
        keyExtractor={(item) => item.id}
        ListHeaderComponent={header}
        renderItem={({ item }) => (
          <TemplateCard template={item} onPress={() => router.push(`/template/${item.id}`)} />
        )}
        ItemSeparatorComponent={() => <View style={styles.separator} />}
        contentContainerStyle={styles.content}
        showsVerticalScrollIndicator={false}
        refreshControl={
          <RefreshControl
            refreshing={templatesQuery.isRefetching}
            onRefresh={() => void templatesQuery.refetch()}
            tintColor={colors.primary}
            colors={[colors.primary]}
          />
        }
        ListEmptyComponent={
          templatesQuery.isLoading || templatesQuery.isError ? undefined : (
            <EmptyState
              icon={Repeat}
              title={strings.create.noTemplatesTitle}
              message={strings.create.noTemplatesText}
              actionLabel={strings.create.templateTitle}
              onAction={() => router.push(templateAllowed ? '/template/create' : '/subscription')}
            />
          )
        }
      />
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
  },
  header: {
    gap: spacing.md,
    paddingTop: spacing.md,
    paddingBottom: spacing.lg,
  },
  actions: {
    gap: spacing.md,
    marginTop: spacing.xs,
  },
  actionCard: {
    borderRadius: radius.xl,
    overflow: 'hidden',
    ...shadows.card,
  },
  actionGradient: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
    padding: spacing.lg,
    minHeight: 108,
  },
  actionIcon: {
    width: 48,
    height: 48,
    borderRadius: radius.md,
    backgroundColor: 'rgba(255,255,255,0.16)',
    alignItems: 'center',
    justifyContent: 'center',
  },
  actionText: {
    flex: 1,
    gap: 2,
  },
  pressed: {
    opacity: 0.9,
    transform: [{ scale: 0.995 }],
  },
  sectionRow: {
    flexDirection: 'row',
    alignItems: 'baseline',
    justifyContent: 'space-between',
    marginTop: spacing.lg,
  },
  templateCard: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
    padding: spacing.md,
    borderRadius: radius.lg,
    borderWidth: 1,
    borderColor: colors.line,
    backgroundColor: colors.surface,
  },
  templateIcon: {
    width: 40,
    height: 40,
    borderRadius: radius.md,
    backgroundColor: colors.primary50,
    alignItems: 'center',
    justifyContent: 'center',
  },
  templateText: {
    flex: 1,
    gap: 1,
  },
  templateTitleRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
  },
  templateName: {
    flex: 1,
  },
  separator: {
    height: spacing.sm,
  },
});
