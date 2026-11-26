import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Check } from 'lucide-react';
import type { ApiError } from '@/api/errors';
import { playerApi } from '@/api/endpoints';
import type { PaymentProvider, SubscriptionPlanDto } from '@/api/types';
import { subscriptionStatusTone } from '@/lib/status';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { PageHeader } from '@/components/ui/PageHeader';
import { ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { useToast } from '@/components/ui/Toast';
import { formatDate, formatMoney } from '@/lib/format';

/** Тарифы и подписка игрока (ТЗ §15). Оплата в MVP тестовая: тариф активируется сразу. */
export function SubscriptionPage() {
  usePageTitle(ru.player.subscription.title);
  const toast = useToast();
  const queryClient = useQueryClient();

  const meQuery = useQuery({ queryKey: ['player', 'subscription'], queryFn: playerApi.subscriptions.me });
  const plansQuery = useQuery({ queryKey: ['player', 'plans'], queryFn: playerApi.subscriptions.plans });

  const invalidate = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['player', 'subscription'] }),
      queryClient.invalidateQueries({ queryKey: ['player', 'profile'] }),
    ]);
  };

  const checkout = useMutation({
    mutationFn: (planCode: string) => playerApi.subscriptions.checkout(planCode),
    onSuccess: async () => {
      toast.success(ru.player.subscription.activated);
      await invalidate();
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  const cancel = useMutation({
    mutationFn: () => playerApi.subscriptions.cancel(),
    onSuccess: async () => {
      toast.success(ru.player.subscription.cancelled);
      await invalidate();
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  if (meQuery.isLoading || plansQuery.isLoading) return <PageSkeleton />;
  if (meQuery.isError) return <ErrorState error={meQuery.error} onRetry={() => void meQuery.refetch()} />;

  const current = meQuery.data?.subscription ?? null;
  const plans = plansQuery.data ?? [];
  const currentCode = current?.planCode ?? 'free';

  return (
    <>
      <PageHeader title={ru.player.subscription.title} subtitle={ru.player.subscription.subtitle} />

      <Card className="subscription-current">
        <CardHeader
          title={ru.player.subscription.current}
          actions={
            current && current.autoRenew ? (
              <Button variant="secondary" size="sm" loading={cancel.isPending} onClick={() => cancel.mutate()}>
                {ru.player.subscription.cancelSubscription}
              </Button>
            ) : null
          }
        />
        <CardBody>
          {current ? (
            <div className="subscription-current__row">
              <div>
                <div className="subscription-current__plan">{current.planName}</div>
                <div className="text-sm muted">
                  {ru.player.subscription.activeUntil} {formatDate(current.currentPeriodEnd)}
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
          ) : (
            <p className="text-sm muted">{ru.player.subscription.noSubscription}. {ru.player.subscription.freeHint}</p>
          )}
        </CardBody>
      </Card>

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
                  {isCurrent ? <Badge tone="success">{ru.player.subscription.currentPlan}</Badge> : null}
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
                    onClick={() => checkout.mutate(plan.code)}
                  >
                    {ru.player.subscription.activate}
                  </Button>
                ) : null}
              </CardBody>
            </Card>
          );
        })}
      </div>

      <p className="text-sm muted">{ru.player.subscription.simulatorNote}</p>
    </>
  );
}
