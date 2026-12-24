import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Check, CreditCard, RefreshCw } from 'lucide-react';
import type { ApiError } from '@/api/errors';
import { playerApi } from '@/api/endpoints';
import type {
  PaymentProvider,
  PlayerSubscriptionDto,
  SubscriptionPlanDto,
} from '@/api/types';
import { subscriptionStatusTone } from '@/lib/status';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { PageHeader } from '@/components/ui/PageHeader';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { CheckboxField } from '@/components/ui/Field';
import { useToast } from '@/components/ui/Toast';
import { PaymentSimulatorModal } from '@/components/subscriptions/PaymentSimulatorModal';
import { formatDate, formatMoney } from '@/lib/format';

/**
 * Тарифы и подписка игрока (ТЗ §15). Оплата Premium — двухшаговая: checkout создаёт
 * Pending, на странице-симуляторе внешнего сервиса платёж проводится (PendingApproval),
 * финально подписку активирует администратор подтверждением оплаты.
 */
export function SubscriptionPage() {
  usePageTitle(ru.player.subscription.title);
  const toast = useToast();
  const queryClient = useQueryClient();

  const [organizerAccepted, setOrganizerAccepted] = useState(false);
  const [organizerError, setOrganizerError] = useState<string | null>(null);
  const [simulatorOpen, setSimulatorOpen] = useState(false);
  const [simulatorSubscription, setSimulatorSubscription] = useState<PlayerSubscriptionDto | null>(null);
  const [simulatorPlan, setSimulatorPlan] = useState<SubscriptionPlanDto | null>(null);

  const meQuery = useQuery({ queryKey: ['player', 'subscription'], queryFn: playerApi.subscriptions.me });
  const plansQuery = useQuery({ queryKey: ['player', 'plans'], queryFn: playerApi.subscriptions.plans });

  const invalidate = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['player', 'subscription'] }),
      queryClient.invalidateQueries({ queryKey: ['player', 'profile'] }),
    ]);
  };

  const openSimulator = (subscription: PlayerSubscriptionDto | null, planCode: string) => {
    const plan = (plansQuery.data ?? []).find((item) => item.code === planCode) ?? null;
    setSimulatorSubscription(subscription);
    setSimulatorPlan(plan);
    setSimulatorOpen(true);
  };

  const checkout = useMutation({
    mutationFn: (planCode: string) => playerApi.subscriptions.checkout(planCode, true),
    onSuccess: async (subscription, planCode) => {
      await invalidate();
      if (subscription.status === 'Pending' || subscription.status === 'PendingApproval') {
        toast.info(
          subscription.status === 'PendingApproval'
            ? ru.player.subscription.pendingApprovalHint
            : ru.player.subscription.pendingCreated,
        );
        openSimulator(subscription, planCode);
        return;
      }
      if (subscription.status === 'Active') {
        toast.info(ru.player.subscription.activated);
      }
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  const startCheckout = (planCode: string): void => {
    if (!organizerAccepted) {
      setOrganizerError(ru.player.subscription.organizerAgreementRequired);
      return;
    }
    setOrganizerError(null);
    checkout.mutate(planCode);
  };

  const cancel = useMutation({
    mutationFn: () => playerApi.subscriptions.cancel(),
    onSuccess: async () => {
      toast.success(ru.player.subscription.cancelled);
      await invalidate();
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  if (meQuery.isLoading || plansQuery.isLoading) return <PageSkeleton />;
  if (meQuery.isError) {
    return <ErrorState error={meQuery.error} onRetry={() => void meQuery.refetch()} />;
  }
  if (plansQuery.isError) {
    return <ErrorState error={plansQuery.error} onRetry={() => void plansQuery.refetch()} />;
  }

  const current = meQuery.data?.subscription ?? null;
  const plans = plansQuery.data ?? [];
  const currentCode = current?.planCode ?? 'free';

  const statusHint = (() => {
    if (!current) return null;
    switch (current.status) {
      case 'Pending':
        return ru.player.subscription.pendingAwaitingPaymentHint;
      case 'PendingApproval':
        return ru.player.subscription.pendingApprovalHint;
      case 'Suspended':
        return ru.player.subscription.pendingApprovalHint;
      default:
        return null;
    }
  })();

  return (
    <>
      <PageHeader title={ru.player.subscription.title} subtitle={ru.player.subscription.subtitle} />

      <Card className="subscription-current">
        <CardHeader
          title={ru.player.subscription.current}
          actions={
            <>
              {current?.status === 'PendingApproval' ? (
                <Button
                  variant="secondary"
                  size="sm"
                  icon={<RefreshCw size={14} />}
                  onClick={() => void meQuery.refetch()}
                  loading={meQuery.isFetching}
                >
                  {ru.common.refresh}
                </Button>
              ) : null}
              {current && current.autoRenew && current.status === 'Active' ? (
                <Button
                  variant="secondary"
                  size="sm"
                  loading={cancel.isPending}
                  onClick={() => cancel.mutate()}
                >
                  {ru.player.subscription.cancelSubscription}
                </Button>
              ) : null}
            </>
          }
        />
        <CardBody>
          {current ? (
            <div className="stack stack--sm">
              <div className="subscription-current__row">
                <div>
                  <div className="subscription-current__plan">{current.planName}</div>
                  <div className="text-sm muted">
                    {current.status === 'Active'
                      ? `${ru.player.subscription.activeUntil} ${formatDate(current.currentPeriodEnd)}`
                      : statusHint}
                  </div>
                </div>
                <div className="row-gap">
                  <Badge tone={subscriptionStatusTone(current.status)} dot>
                    {ru.statuses.subscription[current.status]}
                  </Badge>
                  <Badge tone="neutral">
                    {ru.player.subscription.autoRenew}: {current.autoRenew ? ru.common.on : ru.common.off}
                  </Badge>
                  <Badge tone="neutral">
                    {ru.player.subscription.provider}:{' '}
                    {ru.statuses.paymentProvider[current.provider as PaymentProvider] ?? current.provider}
                  </Badge>
                </div>
              </div>

              {current.status === 'Pending' ? (
                <div className="row" style={{ justifyContent: 'flex-start' }}>
                  <Button
                    variant="primary"
                    icon={<CreditCard size={16} />}
                    onClick={() => openSimulator(current, current.planCode)}
                  >
                    {ru.player.subscription.pay}
                  </Button>
                </div>
              ) : null}
            </div>
          ) : (
            <p className="text-sm muted">
              {ru.player.subscription.noSubscription}. {ru.player.subscription.freeHint}
            </p>
          )}
        </CardBody>
      </Card>

      <Card>
        <CardBody>
          <div className="field">
            <CheckboxField
              id="subscription-accept-organizer-agreement"
              label={ru.player.subscription.organizerAgreement}
              checked={organizerAccepted}
              onChange={(event) => {
                setOrganizerAccepted(event.target.checked);
                if (event.target.checked) setOrganizerError(null);
              }}
            />
            <Link
              to="/legal/organizer-agreement"
              target="_blank"
              rel="noopener noreferrer"
              className="btn btn--ghost btn--sm"
              style={{ marginTop: 8, alignSelf: 'flex-start' }}
            >
              {ru.player.subscription.showOrganizerAgreement}
            </Link>
            {organizerError ? (
              <span className="field__error" role="alert">
                {organizerError}
              </span>
            ) : null}
          </div>
        </CardBody>
      </Card>

      {plans.length === 0 ? (
        <Card>
          <CardBody>
            <EmptyState icon={<CreditCard size={24} />} title={ru.common.empty} text="" />
          </CardBody>
        </Card>
      ) : (
        <div className="plan-grid">
          {plans.map((plan: SubscriptionPlanDto) => {
            const isCurrent = plan.code === currentCode;
            return (
              <Card key={plan.id} className={`plan-card${isCurrent ? ' plan-card--current' : ''}`}>
                <CardBody>
                  <div className="plan-card__head">
                    <div>
                      <div className="plan-card__code">{plan.code}</div>
                      <h2 className="plan-card__name">{plan.name}</h2>
                    </div>
                    {isCurrent && current ? (
                      <Badge tone={subscriptionStatusTone(current.status)}>
                        {current.status === 'Active'
                          ? ru.player.subscription.currentPlan
                          : ru.statuses.subscription[current.status]}
                      </Badge>
                    ) : null}
                  </div>
                  <div className="plan-card__price">
                    {plan.priceAmount > 0
                      ? `${formatMoney(plan.priceAmount, plan.currency)} / ${ru.statuses.billingPeriod[plan.billingPeriod]}`
                      : ru.player.subscription.freeHint}
                  </div>
                  {plan.description ? <p className="text-sm muted">{plan.description}</p> : null}

                  <div className="plan-card__rights">
                    <div className="text-sm muted">{ru.player.subscription.includes}:</div>
                    <ul>
                      {plan.entitlements.length === 0 ? (
                        <li className="text-sm muted">{ru.player.subscription.noRights}</li>
                      ) : (
                        plan.entitlements.map((entitlement) => (
                          <li key={entitlement.code} className="plan-card__right">
                            <Check size={14} aria-hidden="true" /> {entitlement.name}
                          </li>
                        ))
                      )}
                    </ul>
                  </div>

                  {!isCurrent && plan.priceAmount > 0 ? (
                    <Button
                      variant="primary"
                      block
                      loading={checkout.isPending}
                      onClick={() => startCheckout(plan.code)}
                    >
                      {ru.player.subscription.activate}
                    </Button>
                  ) : null}
                </CardBody>
              </Card>
            );
          })}
        </div>
      )}

      <p className="text-sm muted">{ru.player.subscription.simulatorNote}</p>

      <PaymentSimulatorModal
        open={simulatorOpen}
        onClose={() => setSimulatorOpen(false)}
        subscription={simulatorSubscription}
        plan={simulatorPlan}
        onPaid={() => {
          void invalidate();
        }}
      />
    </>
  );
}
