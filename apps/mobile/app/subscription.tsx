import { useRouter } from 'expo-router';
import { CreditCard, Crown, Info, RefreshCw } from 'lucide-react-native';
import { useState } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import type { SubscriptionPlanDto } from '@/api/types';
import { AppText } from '@/components/ui/AppText';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card, Divider } from '@/components/ui/Card';
import { PlanCard } from '@/components/domain/PlanCard';
import { ProgressBar } from '@/components/ui/ProgressBar';
import { ScreenHeader } from '@/components/ui/Screen';
import { Skeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState, Notice } from '@/components/ui/States';
import { colors, spacing } from '@/design/tokens';
import { useMySubscription, usePlans } from '@/hooks/queries';
import { useCancelSubscription, useCheckout } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { formatDateFull, toDate } from '@/lib/datetime';
import { describeError } from '@/lib/errors';
import {
  formatEntitlementUsage,
  getPlanDisplayName,
  getSubscriptionEntitlements,
  isSubscriptionActive,
} from '@/lib/subscription';

export default function SubscriptionScreen() {
  const router = useRouter();
  const plansQuery = usePlans();
  const subscriptionQuery = useMySubscription();
  const checkoutMutation = useCheckout();
  const cancelMutation = useCancelSubscription();

  const [selectedPlan, setSelectedPlan] = useState<SubscriptionPlanDto | null>(null);
  const [cancelVisible, setCancelVisible] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const subscription = subscriptionQuery.data;
  const plans = plansQuery.data ?? [];
  const entitlements = getSubscriptionEntitlements(subscription);
  const currentPlanName = getPlanDisplayName(subscription);
  const active = isSubscriptionActive(subscription);
  const canCancelAutoRenew = Boolean(subscription?.autoRenew) && active;
  const periodEnd = subscription?.currentPeriodEndUtc ? toDate(subscription.currentPeriodEndUtc) : null;

  const confirmCheckout = (): void => {
    if (!selectedPlan) return;
    setError(null);
    checkoutMutation.mutate(selectedPlan.code, {
      onSuccess: () => {
        setNotice(strings.subscription.checkoutSuccess);
        setSelectedPlan(null);
        void subscriptionQuery.refetch();
        void plansQuery.refetch();
      },
      onError: (mutationError) => setError(describeError(mutationError).message),
    });
  };

  const confirmCancel = (): void => {
    setError(null);
    cancelMutation.mutate(undefined, {
      onSuccess: () => {
        setNotice(strings.subscription.cancelAutoRenewSuccess);
        setCancelVisible(false);
        void subscriptionQuery.refetch();
      },
      onError: (mutationError) => setError(describeError(mutationError).message),
    });
  };

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.subscription.title}
        subtitle={strings.subscription.subtitle}
        onBack={() => router.back()}
      />
      <ScrollView contentContainerStyle={styles.content} showsVerticalScrollIndicator={false}>
        {notice ? <Notice tone="success" message={notice} /> : null}
        {error ? <Notice tone="danger" message={error} /> : null}

        {subscriptionQuery.isLoading ? (
          <Skeleton height={160} borderRadius={16} />
        ) : subscriptionQuery.isError ? (
          <ErrorState
            error={subscriptionQuery.error}
            title={strings.subscription.errorTitle}
            onRetry={() => void subscriptionQuery.refetch()}
          />
        ) : (
          <Card style={styles.currentCard}>
            <View style={styles.currentHeader}>
              <View style={styles.currentIcon}>
                <Crown size={22} color={colors.primary} strokeWidth={2.2} />
              </View>
              <View style={styles.flex}>
                <AppText variant="caption" color={colors.muted}>
                  {strings.subscription.current}
                </AppText>
                <AppText variant="h2">{currentPlanName}</AppText>
                <AppText variant="bodySm" color={colors.muted}>
                  {active && periodEnd
                    ? strings.subscription.activeUntil(formatDateFull(periodEnd))
                    : strings.subscription.noActive}
                </AppText>
              </View>
            </View>

            {entitlements.length > 0 ? (
              <>
                <Divider />
                <AppText variant="label" color={colors.inkSoft}>
                  {strings.subscription.entitlements}
                </AppText>
                {entitlements.map((entitlement) => (
                  <View key={entitlement.code} style={styles.entitlementRow}>
                    <View style={styles.flex}>
                      <AppText variant="bodySm">{entitlement.name ?? entitlement.code}</AppText>
                      <AppText variant="caption" color={colors.muted}>
                        {formatEntitlementUsage(entitlement)}
                      </AppText>
                    </View>
                    {typeof entitlement.limitValue === 'number' && entitlement.limitValue > 0 ? (
                      <View style={styles.usageBar}>
                        <ProgressBar
                          value={Math.min(
                            1,
                            (entitlement.used ?? 0) / Math.max(1, entitlement.limitValue),
                          )}
                          height={6}
                        />
                      </View>
                    ) : null}
                  </View>
                ))}
              </>
            ) : null}

            {canCancelAutoRenew ? (
              <Button
                label={strings.subscription.cancelAutoRenew}
                variant="secondary"
                onPress={() => setCancelVisible(true)}
              />
            ) : null}
          </Card>
        )}

        <View style={styles.sectionRow}>
          <AppText variant="h3">{strings.subscription.choosePlan}</AppText>
          <Button
            label={strings.common.refresh}
            variant="ghost"
            size="sm"
            icon={RefreshCw}
            fullWidth={false}
            onPress={() => {
              void plansQuery.refetch();
              void subscriptionQuery.refetch();
            }}
          />
        </View>

        {plansQuery.isLoading ? (
          <View style={styles.plansLoading}>
            <Skeleton height={140} borderRadius={20} />
            <Skeleton height={140} borderRadius={20} />
          </View>
        ) : plansQuery.isError ? (
          <ErrorState
            error={plansQuery.error}
            title={strings.subscription.errorTitle}
            onRetry={() => void plansQuery.refetch()}
          />
        ) : plans.length === 0 ? (
          <EmptyState
            icon={CreditCard}
            title={strings.subscription.noPlansTitle}
            message={strings.subscription.noPlansText}
          />
        ) : (
          plans.map((plan) => (
            <PlanCard
              key={plan.id}
              plan={plan}
              current={plan.name === currentPlanName || plan.code === subscription?.planCode}
              // Сервер решает, доступна ли активация — кнопка лишь открывает подтверждение.
              onSelect={() => {
                setNotice(null);
                setSelectedPlan(plan);
              }}
            />
          ))
        )}

        <Notice tone="neutral" icon={Info} message={strings.subscription.paymentNote} />
      </ScrollView>

      <BottomSheet
        visible={selectedPlan !== null}
        onClose={() => setSelectedPlan(null)}
        title={strings.subscription.checkout}
        subtitle={selectedPlan?.name}
        footer={
          <>
            <Button
              label={checkoutMutation.isPending ? strings.common.loading : strings.subscription.checkout}
              loading={checkoutMutation.isPending}
              onPress={confirmCheckout}
            />
            <Button
              label={strings.common.cancel}
              variant="ghost"
              onPress={() => setSelectedPlan(null)}
            />
          </>
        }
      >
        {error ? <Notice tone="danger" message={error} /> : null}
        <Notice tone="primary" message={strings.subscription.checkoutNote} />
        {selectedPlan ? (
          <Notice
            tone="neutral"
            message={`${selectedPlan.name} · ${selectedPlan.priceAmount} ${selectedPlan.currency}`}
          />
        ) : null}
      </BottomSheet>

      <BottomSheet
        visible={cancelVisible}
        onClose={() => setCancelVisible(false)}
        title={strings.subscription.cancelAutoRenewTitle}
        subtitle={strings.subscription.cancelAutoRenewText}
        footer={
          <>
            <Button
              label={
                cancelMutation.isPending
                  ? strings.common.loading
                  : strings.subscription.cancelAutoRenew
              }
              variant="danger"
              loading={cancelMutation.isPending}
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
        <Notice tone="warning" message={strings.subscription.cancelAutoRenewText} />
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
    paddingBottom: spacing.huge,
    gap: spacing.md,
  },
  flex: {
    flex: 1,
    gap: 2,
  },
  currentCard: {
    gap: spacing.md,
    borderColor: colors.primary100,
    backgroundColor: colors.primary50,
  },
  currentHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  currentIcon: {
    width: 48,
    height: 48,
    borderRadius: 16,
    backgroundColor: colors.surface,
    alignItems: 'center',
    justifyContent: 'center',
  },
  entitlementRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  usageBar: {
    width: 80,
  },
  sectionRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    marginTop: spacing.sm,
  },
  plansLoading: {
    gap: spacing.md,
  },
});
