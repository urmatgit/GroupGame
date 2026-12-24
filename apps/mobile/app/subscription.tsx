import { LinearGradient } from 'expo-linear-gradient';
import { useRouter } from 'expo-router';
import { Check, CreditCard, Crown, Info, Lock, RefreshCw, Wallet } from 'lucide-react-native';
import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import type { SubscriptionDto, SubscriptionPlanDto } from '@/api/types';
import { AppText } from '@/components/ui/AppText';
import { Badge } from '@/components/ui/Badge';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card, Divider } from '@/components/ui/Card';
import { PlanCard } from '@/components/domain/PlanCard';
import { ProgressBar } from '@/components/ui/ProgressBar';
import { ScreenHeader } from '@/components/ui/Screen';
import { Skeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState, Notice } from '@/components/ui/States';
import { colors, radius, spacing } from '@/design/tokens';
import { useMySubscription, usePlans } from '@/hooks/queries';
import { useCancelSubscription, useCheckout, useSimulatePayment } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { formatDateFull, formatMoney, toDate } from '@/lib/datetime';
import { describeError } from '@/lib/errors';
import {
  formatEntitlementUsage,
  getPlanDisplayName,
  getSubscriptionEntitlements,
  getSubscriptionStatusView,
  isSubscriptionActive,
  isSubscriptionAwaitingApproval,
  isSubscriptionPending,
} from '@/lib/subscription';

/**
 * Тарифы и подписка.
 *
 * Флоу оплаты (демо): «Подключить» → checkout создаёт подписку в статусе Pending →
 * открывается симулятор внешнего платёжного сервиса → «Оплатить» →
 * simulate-payment переводит подписку в PendingApproval («Ожидает подтверждения
 * администратора»). Права выдаёт администратор в веб-панели, клиент лишь
 * показывает актуальный статус.
 */
export default function SubscriptionScreen() {
  const router = useRouter();
  const plansQuery = usePlans();
  const subscriptionQuery = useMySubscription();
  const checkoutMutation = useCheckout();
  const simulateMutation = useSimulatePayment();
  const cancelMutation = useCancelSubscription();

  const [payableSubscription, setPayableSubscription] = useState<SubscriptionDto | null>(null);
  const [simulatorVisible, setSimulatorVisible] = useState(false);
  const [simulatorSuccess, setSimulatorSuccess] = useState(false);
  const [simulatorError, setSimulatorError] = useState<string | null>(null);
  const [cancelVisible, setCancelVisible] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [activePlanCode, setActivePlanCode] = useState<string | null>(null);
  const [organizerAccepted, setOrganizerAccepted] = useState(false);
  const [organizerError, setOrganizerError] = useState<string | null>(null);

  const subscription = subscriptionQuery.data;
  const plans = plansQuery.data ?? [];
  const entitlements = getSubscriptionEntitlements(subscription);
  const currentPlanName = getPlanDisplayName(subscription);
  const statusView = getSubscriptionStatusView(subscription?.status);
  const active = isSubscriptionActive(subscription);
  const pending = isSubscriptionPending(subscription);
  const awaitingApproval = isSubscriptionAwaitingApproval(subscription);
  const canCancelAutoRenew = Boolean(subscription?.autoRenew) && active;
  const periodEnd = subscription?.currentPeriodEndUtc ? toDate(subscription.currentPeriodEndUtc) : null;

  const simulatorPlanName =
    payableSubscription?.planName ??
    plans.find((plan) => plan.code === payableSubscription?.planCode)?.name ??
    currentPlanName;
  const simulatorAmount = payableSubscription?.priceAmount ?? 0;
  const simulatorCurrency = payableSubscription?.currency ?? 'RUB';

  const openSimulator = (target: SubscriptionDto): void => {
    setPayableSubscription(target);
    setSimulatorSuccess(false);
    setSimulatorError(null);
    setSimulatorVisible(true);
  };

  const startCheckout = (plan: SubscriptionPlanDto): void => {
    if (!organizerAccepted) {
      setOrganizerError(strings.subscription.organizerAgreementRequired);
      return;
    }
    setOrganizerError(null);
    setError(null);
    setNotice(null);
    setActivePlanCode(plan.code);
    checkoutMutation.mutate({ planCode: plan.code, acceptOrganizerAgreement: true }, {
      onSuccess: (created) => {
        void subscriptionQuery.refetch();
        if (created.status === 'PendingApproval') {
          setNotice(strings.subscription.alreadyPendingApproval);
          return;
        }
        setNotice(strings.subscription.checkoutCreated);
        openSimulator(created);
      },
      onError: (mutationError) => setError(describeError(mutationError).message),
      onSettled: () => setActivePlanCode(null),
    });
  };

  const openSimulatorForCurrent = (): void => {
    if (!subscription?.id) {
      setError(strings.subscription.simulatorError);
      return;
    }
    openSimulator({
      id: subscription.id,
      planCode: subscription.planCode ?? null,
      planName: subscription.planName ?? null,
      status: 'Pending',
      provider: subscription.provider ?? null,
      priceAmount: subscription.priceAmount ?? 0,
      currency: subscription.currency ?? 'RUB',
    });
  };

  const pay = (): void => {
    if (!payableSubscription) return;
    setSimulatorError(null);
    simulateMutation.mutate(payableSubscription.id, {
      onSuccess: (updated) => {
        setPayableSubscription(updated);
        setSimulatorSuccess(true);
        setNotice(strings.subscription.simulatorSuccessText);
        void subscriptionQuery.refetch();
      },
      onError: (mutationError) => {
        setSimulatorError(describeError(mutationError).message);
      },
    });
  };

  const closeSimulator = (): void => {
    setSimulatorVisible(false);
    setSimulatorSuccess(false);
    setSimulatorError(null);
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
          <Skeleton height={170} borderRadius={radius.lg} />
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
                <View style={styles.statusRow}>
                  <Badge label={statusView.label} tone={statusView.tone} />
                  {periodEnd && active ? (
                    <AppText variant="caption" color={colors.muted}>
                      {strings.subscription.activeUntil(formatDateFull(periodEnd))}
                    </AppText>
                  ) : null}
                </View>
              </View>
            </View>

            {statusView.hint ? (
              <Notice
                tone={statusView.tone === 'neutral' ? 'neutral' : statusView.tone}
                icon={awaitingApproval ? Info : pending ? Wallet : undefined}
                message={statusView.hint}
              />
            ) : null}

            {pending ? (
              <Button
                label={strings.subscription.payNow}
                icon={CreditCard}
                onPress={openSimulatorForCurrent}
                disabled={!subscription?.id}
              />
            ) : null}

            {awaitingApproval ? (
              <Badge label={strings.subscription.awaitingAdmin} tone="primary" />
            ) : null}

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
            <Skeleton height={140} borderRadius={radius.xl} />
            <Skeleton height={140} borderRadius={radius.xl} />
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
          <>
            <Card>
              <Pressable
                onPress={() => {
                  setOrganizerAccepted((value) => !value);
                  if (organizerError) setOrganizerError(null);
                }}
                accessibilityRole="checkbox"
                accessibilityState={{ checked: organizerAccepted }}
                accessibilityLabel={strings.subscription.organizerAgreement}
                style={styles.agreementRow}
              >
                <View style={[styles.agreementCheckbox, organizerAccepted ? styles.agreementCheckboxChecked : null]}>
                  {organizerAccepted ? <Check size={14} color={colors.white} strokeWidth={3} /> : null}
                </View>
                <AppText variant="bodySm" color={colors.ink} style={styles.agreementText}>
                  {strings.subscription.organizerAgreement}
                </AppText>
              </Pressable>
              {organizerError ? (
                <AppText variant="caption" color={colors.danger}>
                  {organizerError}
                </AppText>
              ) : null}
              <Button
                label={strings.subscription.showOrganizerAgreement}
                variant="ghost"
                onPress={() =>
                  router.push({ pathname: '/legal/[code]', params: { code: 'organizer-agreement' } })
                }
              />
            </Card>
            {plans.map((plan) => (
            <PlanCard
              key={plan.id}
              plan={plan}
              current={plan.code === subscription?.planCode && active}
              busy={activePlanCode === plan.code}
              onSelect={() => startCheckout(plan)}
            />
            ))}
          </>
        )}

        <Notice tone="neutral" icon={Info} message={strings.subscription.paymentNote} />
      </ScrollView>

      <BottomSheet
        visible={simulatorVisible}
        onClose={closeSimulator}
        title={strings.subscription.simulatorTitle}
        subtitle={strings.subscription.simulatorProvider}
        footer={
          simulatorSuccess ? (
            <Button label={strings.common.done} onPress={closeSimulator} />
          ) : (
            <>
              <Button
                label={
                  simulateMutation.isPending
                    ? strings.subscription.simulatorPaying
                    : strings.subscription.simulatorPay
                }
                icon={CreditCard}
                loading={simulateMutation.isPending}
                onPress={pay}
              />
              <Button
                label={strings.common.cancel}
                variant="ghost"
                onPress={closeSimulator}
              />
            </>
          )
        }
      >
        {simulatorSuccess ? (
          <>
            <Notice
              tone="success"
              title={strings.subscription.simulatorSuccessTitle}
              message={strings.subscription.simulatorSuccessText}
            />
            <Notice tone="primary" icon={Lock} message={strings.subscription.pendingApprovalHint} />
          </>
        ) : (
          <>
            <LinearGradient
              colors={['#0F172A', '#1E3A8A']}
              start={{ x: 0, y: 0 }}
              end={{ x: 1, y: 1 }}
              style={styles.demoCard}
            >
              <View style={styles.demoCardTop}>
                <AppText variant="caption" color="rgba(255,255,255,0.75)">
                  {strings.subscription.simulatorCard}
                </AppText>
                <CreditCard size={22} color="rgba(255,255,255,0.85)" strokeWidth={2} />
              </View>
              <AppText variant="h2" color={colors.white} style={styles.demoNumber}>
                {strings.subscription.simulatorCardNumber}
              </AppText>
              <View style={styles.demoCardBottom}>
                <View>
                  <AppText variant="caption" color="rgba(255,255,255,0.6)">
                    {strings.subscription.simulatorCard}
                  </AppText>
                  <AppText variant="bodySm" color={colors.white}>
                    {strings.subscription.simulatorCardHolder}
                  </AppText>
                </View>
                <View>
                  <AppText variant="caption" color="rgba(255,255,255,0.6)">
                    {strings.subscription.simulatorCardExpiry}
                  </AppText>
                  <AppText variant="bodySm" color={colors.white}>
                    {strings.subscription.simulatorCardExpiry}
                  </AppText>
                </View>
              </View>
            </LinearGradient>

            <View style={styles.sheetRow}>
              <AppText variant="bodySm" color={colors.muted}>
                {strings.subscription.simulatorPlan}
              </AppText>
              <AppText variant="bodyStrong">{simulatorPlanName}</AppText>
            </View>
            <View style={styles.sheetRow}>
              <AppText variant="bodySm" color={colors.muted}>
                {strings.subscription.simulatorAmount}
              </AppText>
              <AppText variant="h3" color={colors.primary}>
                {formatMoney(simulatorAmount, simulatorCurrency)}
              </AppText>
            </View>
            <Notice tone="neutral" icon={Info} message={strings.subscription.simulatorNote} />
            {simulatorError ? <Notice tone="danger" message={simulatorError} /> : null}
          </>
        )}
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
  statusRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
    flexWrap: 'wrap',
    marginTop: spacing.xs,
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
  demoCard: {
    borderRadius: radius.xl,
    padding: spacing.lg,
    gap: spacing.xl,
    minHeight: 190,
    justifyContent: 'space-between',
  },
  demoCardTop: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
  },
  demoNumber: {
    letterSpacing: 2,
  },
  demoCardBottom: {
    flexDirection: 'row',
    alignItems: 'flex-end',
    justifyContent: 'space-between',
  },
  sheetRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: spacing.md,
  },

  agreementRow: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    gap: spacing.sm,
    paddingVertical: spacing.xs,
  },
  agreementCheckbox: {
    width: 22,
    height: 22,
    borderRadius: radius.sm - 2,
    borderWidth: 1.5,
    borderColor: colors.line,
    backgroundColor: colors.surface,
    alignItems: 'center',
    justifyContent: 'center',
    marginTop: 1,
  },
  agreementCheckboxChecked: {
    borderColor: colors.primary,
    backgroundColor: colors.primary,
  },
  agreementText: {
    flex: 1,
  },
});
