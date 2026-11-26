import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { CheckCircle2, Pause, Play, Trash2, XCircle } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi } from '@/api/endpoints';
import type { AdminSubscriptionDto } from '@/api/types';
import { useAuth } from '@/auth/AuthContext';
import { Button } from '@/components/ui/Button';
import { ConfirmDialog } from '@/components/ui/ConfirmDialog';
import { TextAreaField } from '@/components/ui/Field';
import { useToast } from '@/components/ui/Toast';
import { ru } from '@/i18n';

export interface AdminSubscriptionActionsProps {
  subscription: AdminSubscriptionDto;
  /** Компактный режим — иконочные кнопки без подписей (карточка пользователя). */
  compact?: boolean;
}

/**
 * Ручные операции администратора с подпиской: подтверждение/отклонение оплаты,
 * пауза, возобновление и удаление. Кнопки доступны только роли Administrator
 * (backend проверяет права независимо).
 */
export function AdminSubscriptionActions({ subscription, compact = false }: AdminSubscriptionActionsProps) {
  const { isAdministrator } = useAuth();
  const toast = useToast();
  const queryClient = useQueryClient();

  const [pauseOpen, setPauseOpen] = useState(false);
  const [pauseReason, setPauseReason] = useState('');
  const [deleteOpen, setDeleteOpen] = useState(false);
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [rejectOpen, setRejectOpen] = useState(false);
  const [rejectReason, setRejectReason] = useState('');

  const invalidate = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['admin', 'subscriptions'] }),
      queryClient.invalidateQueries({ queryKey: ['admin', 'users'] }),
    ]);
  };

  const confirmMutation = useMutation({
    mutationFn: () => adminApi.subscriptions.confirmPayment(subscription.id),
    onSuccess: async () => {
      toast.success(ru.pages.subscriptions.confirmPaymentDone);
      setConfirmOpen(false);
      await invalidate();
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const rejectMutation = useMutation({
    mutationFn: () => adminApi.subscriptions.rejectPayment(subscription.id, rejectReason.trim() || null),
    onSuccess: async () => {
      toast.success(ru.pages.subscriptions.rejectPaymentDone);
      setRejectOpen(false);
      setRejectReason('');
      await invalidate();
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const pauseMutation = useMutation({
    mutationFn: () =>
      adminApi.subscriptions.pause(subscription.id, {
        reason: pauseReason.trim() || null,
      }),
    onSuccess: async () => {
      toast.success(ru.pages.subscriptions.pauseDone);
      setPauseOpen(false);
      setPauseReason('');
      await invalidate();
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const resumeMutation = useMutation({
    mutationFn: () => adminApi.subscriptions.resume(subscription.id),
    onSuccess: async () => {
      toast.success(ru.pages.subscriptions.resumeDone);
      await invalidate();
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const deleteMutation = useMutation({
    mutationFn: () => adminApi.subscriptions.delete(subscription.id),
    onSuccess: async () => {
      toast.success(ru.pages.subscriptions.deleteSubscriptionDone);
      setDeleteOpen(false);
      await invalidate();
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  if (!isAdministrator) return null;

  const busy =
    confirmMutation.isPending ||
    rejectMutation.isPending ||
    pauseMutation.isPending ||
    resumeMutation.isPending ||
    deleteMutation.isPending;

  const awaitingApproval = subscription.status === 'PendingApproval';
  const awaitingPayment = subscription.status === 'Pending';

  return (
    <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
      {awaitingApproval ? (
        <Button
          size="sm"
          variant="primary"
          icon={<CheckCircle2 size={14} />}
          onClick={() => setConfirmOpen(true)}
          disabled={busy}
          aria-label={ru.pages.subscriptions.confirmPayment}
        >
          {compact ? null : ru.pages.subscriptions.confirmPayment}
        </Button>
      ) : null}

      {awaitingApproval || awaitingPayment ? (
        <Button
          size="sm"
          variant="danger-soft"
          icon={<XCircle size={14} />}
          onClick={() => setRejectOpen(true)}
          disabled={busy}
          aria-label={ru.pages.subscriptions.rejectPayment}
        >
          {compact ? null : ru.pages.subscriptions.rejectPayment}
        </Button>
      ) : null}

      {subscription.status === 'Active' ? (
        <Button
          size="sm"
          variant="secondary"
          icon={<Pause size={14} />}
          onClick={() => setPauseOpen(true)}
          disabled={busy}
          aria-label={ru.pages.subscriptions.pauseSubscription}
        >
          {compact ? null : ru.pages.subscriptions.pauseSubscription}
        </Button>
      ) : null}

      {subscription.status === 'Suspended' ? (
        <Button
          size="sm"
          variant="secondary"
          icon={<Play size={14} />}
          onClick={() => resumeMutation.mutate()}
          loading={resumeMutation.isPending}
          aria-label={ru.pages.subscriptions.resumeSubscription}
        >
          {compact ? null : ru.pages.subscriptions.resumeSubscription}
        </Button>
      ) : null}

      <Button
        size="sm"
        variant="ghost"
        icon={<Trash2 size={14} />}
        onClick={() => setDeleteOpen(true)}
        disabled={busy}
        aria-label={ru.pages.subscriptions.deleteSubscription}
      >
        {compact ? null : ru.pages.subscriptions.deleteSubscription}
      </Button>

      <ConfirmDialog
        open={confirmOpen}
        title={ru.pages.subscriptions.confirmPaymentTitle}
        description={ru.pages.subscriptions.confirmPaymentText}
        confirmLabel={ru.pages.subscriptions.confirmPayment}
        tone="primary"
        loading={confirmMutation.isPending}
        onConfirm={() => confirmMutation.mutate()}
        onClose={() => setConfirmOpen(false)}
      />

      <ConfirmDialog
        open={rejectOpen}
        title={ru.pages.subscriptions.rejectPaymentTitle}
        description={ru.pages.subscriptions.rejectPaymentText}
        confirmLabel={ru.pages.subscriptions.rejectPayment}
        loading={rejectMutation.isPending}
        onConfirm={() => rejectMutation.mutate()}
        onClose={() => setRejectOpen(false)}
      >
        <TextAreaField
          label={ru.pages.subscriptions.rejectPaymentReasonLabel}
          placeholder={ru.pages.subscriptions.rejectPaymentReasonPlaceholder}
          value={rejectReason}
          onChange={(event) => setRejectReason(event.target.value)}
        />
      </ConfirmDialog>

      <ConfirmDialog
        open={pauseOpen}
        title={ru.pages.subscriptions.pauseTitle}
        description={ru.pages.subscriptions.pauseText}
        confirmLabel={ru.pages.subscriptions.pauseSubscription}
        tone="primary"
        loading={pauseMutation.isPending}
        onConfirm={() => pauseMutation.mutate()}
        onClose={() => setPauseOpen(false)}
      >
        <TextAreaField
          label={ru.pages.subscriptions.pauseReasonLabel}
          placeholder={ru.pages.subscriptions.pauseReasonPlaceholder}
          value={pauseReason}
          onChange={(event) => setPauseReason(event.target.value)}
        />
      </ConfirmDialog>

      <ConfirmDialog
        open={deleteOpen}
        title={ru.pages.subscriptions.deleteSubscriptionTitle}
        description={ru.pages.subscriptions.deleteSubscriptionText}
        confirmLabel={ru.common.delete}
        loading={deleteMutation.isPending}
        onConfirm={() => deleteMutation.mutate()}
        onClose={() => setDeleteOpen(false)}
      />
    </div>
  );
}