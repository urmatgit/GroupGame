import { useEffect, useState } from 'react';
import { useMutation } from '@tanstack/react-query';
import { CheckCircle2, CreditCard, ShieldCheck } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { playerApi } from '@/api/endpoints';
import type { PlayerSubscriptionDto, SubscriptionPlanDto } from '@/api/types';
import { Button } from '@/components/ui/Button';
import { Modal } from '@/components/ui/Modal';
import { ru } from '@/i18n';
import { formatMoney } from '@/lib/format';

export interface PaymentSimulatorModalProps {
  open: boolean;
  onClose: () => void;
  subscription: PlayerSubscriptionDto | null;
  plan: SubscriptionPlanDto | null;
  /** Вызывается после успешной симуляции оплаты (для инвалидации подписки). */
  onPaid?: (subscription: PlayerSubscriptionDto) => void;
}

type Step = 'form' | 'success';

/**
 * Страница-симулятор внешнего платёжного сервиса (демо-режим).
 * «Оплата» переводит подписку в PendingApproval — финально активирует администратор.
 */
export function PaymentSimulatorModal({
  open,
  onClose,
  subscription,
  plan,
  onPaid,
}: PaymentSimulatorModalProps) {
  const [step, setStep] = useState<Step>('form');
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (open) {
      setStep('form');
      setError(null);
    }
  }, [open, subscription?.id]);

  const payMutation = useMutation({
    mutationFn: (subscriptionId: string) => playerApi.subscriptions.simulatePayment(subscriptionId),
    onSuccess: (updated) => {
      setStep('success');
      onPaid?.(updated);
    },
    onError: (mutationError) => setError(getErrorMessage(mutationError, ru.errors.unknown)),
  });

  const amount =
    plan && plan.priceAmount > 0 ? formatMoney(plan.priceAmount, plan.currency) : null;

  const footer =
    step === 'success' ? (
      <Button variant="primary" onClick={onClose}>
        {ru.player.subscription.paymentSubmittedClose}
      </Button>
    ) : (
      <>
        <Button variant="secondary" onClick={onClose} disabled={payMutation.isPending}>
          {ru.common.cancel}
        </Button>
        <Button
          variant="primary"
          icon={<CreditCard size={16} />}
          loading={payMutation.isPending}
          disabled={!subscription}
          onClick={() => subscription && payMutation.mutate(subscription.id)}
        >
          {payMutation.isPending
            ? ru.player.subscription.simulatorPaying
            : ru.player.subscription.simulatorPay}
        </Button>
      </>
    );

  return (
    <Modal
      open={open}
      onClose={onClose}
      title={ru.player.subscription.simulatorTitle}
      subtitle={ru.player.subscription.simulatorBrand}
      footer={footer}
    >
      {step === 'success' ? (
        <div className="state-block state-block--compact" role="status">
          <div className="state-block__icon state-block__icon--primary" aria-hidden="true">
            <CheckCircle2 size={28} />
          </div>
          <div className="state-block__title">{ru.player.subscription.paymentSubmittedTitle}</div>
          <p className="state-block__text">{ru.player.subscription.paymentSubmittedText}</p>
        </div>
      ) : (
        <div className="stack">
          <div className="row row--between">
            <span className="row" style={{ gap: 8 }}>
              <ShieldCheck size={18} aria-hidden="true" style={{ color: 'var(--primary)' }} />
              <strong>{ru.player.subscription.simulatorBrand}</strong>
            </span>
            <span className="text-sm muted">{ru.player.subscription.simulatorSubtitle}</span>
          </div>

          <div
            style={{
              background: 'var(--bg)',
              border: '1px solid var(--line)',
              borderRadius: 16,
              padding: 20,
            }}
          >
            <div className="text-sm muted">{ru.player.subscription.simulatorAmount}</div>
            <div style={{ fontSize: 30, fontWeight: 700, letterSpacing: '-0.02em', marginTop: 4 }}>
              {amount ?? '—'}
            </div>
            <div className="text-sm muted" style={{ marginTop: 2 }}>
              {plan?.name ?? subscription?.planName ?? ''}
            </div>

            <div
              style={{
                marginTop: 20,
                borderRadius: 16,
                padding: 18,
                color: '#fff',
                background: 'linear-gradient(135deg, #1e3a8a 0%, #2563eb 60%, #3b82f6 100%)',
                boxShadow: '0 8px 24px rgba(37, 99, 235, 0.25)',
              }}
            >
              <div className="row row--between">
                <span style={{ fontSize: 11, letterSpacing: '0.12em', opacity: 0.85 }}>
                  {ru.player.subscription.simulatorCardLabel}
                </span>
                <CreditCard size={22} aria-hidden="true" style={{ opacity: 0.9 }} />
              </div>
              <div
                className="mono"
                style={{ marginTop: 18, fontSize: 18, letterSpacing: '0.12em' }}
              >
                {ru.player.subscription.simulatorCardNumber}
              </div>
              <div className="row row--between" style={{ marginTop: 14, gap: 12 }}>
                <span style={{ fontSize: 12, letterSpacing: '0.08em' }}>
                  {ru.player.subscription.simulatorCardHolder}
                </span>
                <span className="mono" style={{ fontSize: 12 }}>
                  {ru.player.subscription.simulatorCardExpiry} · {ru.player.subscription.simulatorCardCvc}
                </span>
              </div>
            </div>

            <div className="alert alert--warning" style={{ marginTop: 16 }}>
              <ShieldCheck size={18} className="alert__icon" aria-hidden="true" />
              {ru.player.subscription.simulatorNote}
            </div>
          </div>

          {error ? <div className="alert alert--danger">{error}</div> : null}
        </div>
      )}
    </Modal>
  );
}
