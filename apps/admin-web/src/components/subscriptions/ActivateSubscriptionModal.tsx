import { useEffect, useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Search, ShieldCheck, UserRound } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi } from '@/api/endpoints';
import type { AdminSubscriptionDto, SubscriptionPlanDto, UserDto } from '@/api/types';
import { Avatar } from '@/components/ui/Avatar';
import { Button } from '@/components/ui/Button';
import { Modal } from '@/components/ui/Modal';
import { SelectField, TextAreaField, TextField } from '@/components/ui/Field';
import { useToast } from '@/components/ui/Toast';
import { ru } from '@/i18n';
import { useDebouncedValue } from '@/hooks/useUi';
import { formatMoney } from '@/lib/format';

export interface PresetSubscriptionUser {
  id: string;
  displayName: string;
  email?: string | null;
}

export interface ActivateSubscriptionModalProps {
  open: boolean;
  onClose: () => void;
  /** Если задан — пользователь уже выбран (активация из карточки пользователя). */
  presetUser?: PresetSubscriptionUser | null;
  onActivated?: (subscription: AdminSubscriptionDto) => void;
}

function userDisplayName(user: UserDto): string {
  return `${user.firstName} ${user.lastName}`.trim() || user.email;
}

/**
 * Ручная активация подписки администратором: выбор пользователя, тарифа и срока.
 * Сервер проверяет права и валидирует срок (1..120 месяцев).
 */
export function ActivateSubscriptionModal({
  open,
  onClose,
  presetUser = null,
  onActivated,
}: ActivateSubscriptionModalProps) {
  const toast = useToast();
  const queryClient = useQueryClient();

  const [selectedUser, setSelectedUser] = useState<PresetSubscriptionUser | null>(presetUser);
  const [search, setSearch] = useState('');
  const debouncedSearch = useDebouncedValue(search, 350);
  const [planCode, setPlanCode] = useState('');
  const [durationMonths, setDurationMonths] = useState('');
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    setSelectedUser(presetUser);
    setSearch('');
    setPlanCode('');
    setDurationMonths('');
    setReason('');
    setError(null);
  }, [open, presetUser]);

  const searchEnabled =
    open && !presetUser && !selectedUser && debouncedSearch.trim().length >= 2;

  const usersQuery = useQuery({
    queryKey: ['admin', 'users', 'search', debouncedSearch],
    queryFn: () => adminApi.users.list({ search: debouncedSearch, page: 1, pageSize: 8 }),
    enabled: searchEnabled,
    staleTime: 15_000,
  });

  const plansQuery = useQuery({
    queryKey: ['admin', 'plans'],
    queryFn: adminApi.subscriptions.plans,
    enabled: open,
  });

  const plans: SubscriptionPlanDto[] = useMemo(
    () => (plansQuery.data ?? []).filter((plan) => plan.isActive),
    [plansQuery.data],
  );

  const activateMutation = useMutation({
    mutationFn: (payload: {
      userId: string;
      planCode: string;
      durationMonths: number | null;
      reason: string | null;
    }) =>
      adminApi.subscriptions.activate({
        userId: payload.userId,
        planCode: payload.planCode,
        durationMonths: payload.durationMonths,
        reason: payload.reason,
      }),
    onSuccess: async (subscription) => {
      toast.success(ru.pages.subscriptions.activateDone);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['admin', 'subscriptions'] }),
        queryClient.invalidateQueries({ queryKey: ['admin', 'users'] }),
      ]);
      onActivated?.(subscription);
      onClose();
    },
    onError: (mutationError) => setError(getErrorMessage(mutationError, ru.errors.unknown)),
  });

  const submit = () => {
    if (!selectedUser) {
      setError(ru.pages.subscriptions.activateUserRequired);
      return;
    }
    if (!planCode) {
      setError(ru.pages.subscriptions.activatePlanRequired);
      return;
    }
    let duration: number | null = null;
    if (durationMonths.trim() !== '') {
      const parsed = Number(durationMonths);
      if (!Number.isInteger(parsed) || parsed < 1 || parsed > 120) {
        setError(ru.pages.subscriptions.activateDurationInvalid);
        return;
      }
      duration = parsed;
    }
    setError(null);
    activateMutation.mutate({
      userId: selectedUser.id,
      planCode,
      durationMonths: duration,
      reason: reason.trim() || null,
    });
  };

  return (
    <Modal
      open={open}
      onClose={onClose}
      title={ru.pages.subscriptions.activateTitle}
      subtitle={ru.pages.subscriptions.activateSubtitle}
      size="lg"
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={activateMutation.isPending}>
            {ru.common.cancel}
          </Button>
          <Button variant="primary" onClick={submit} loading={activateMutation.isPending}>
            {ru.pages.subscriptions.activateConfirm}
          </Button>
        </>
      }
    >
      <div className="stack">
        {error ? <div className="alert alert--danger">{error}</div> : null}

        <div className="field">
          <span className="field__label">{ru.pages.subscriptions.activateUserLabel}</span>
          {selectedUser ? (
            <div className="user-cell" style={{ padding: 10, borderRadius: 12, background: 'var(--primary-50)' }}>
              <Avatar size="sm" name={selectedUser.displayName} />
              <div className="user-cell__text">
                <div className="user-cell__name">{selectedUser.displayName}</div>
                {selectedUser.email ? <div className="user-cell__meta">{selectedUser.email}</div> : null}
              </div>
              {presetUser ? null : (
                <Button
                  size="sm"
                  variant="ghost"
                  style={{ marginLeft: 'auto' }}
                  onClick={() => {
                    setSelectedUser(null);
                    setSearch('');
                  }}
                >
                  {ru.common.reset}
                </Button>
              )}
            </div>
          ) : (
            <>
              <div style={{ position: 'relative' }}>
                <Search
                  size={17}
                  aria-hidden="true"
                  style={{
                    position: 'absolute',
                    left: 12,
                    top: '50%',
                    transform: 'translateY(-50%)',
                    color: 'var(--muted-light)',
                  }}
                />
                <input
                  className="input"
                  style={{ paddingLeft: 38 }}
                  value={search}
                  onChange={(event) => setSearch(event.target.value)}
                  placeholder={ru.pages.subscriptions.activateUserSearchPlaceholder}
                  aria-label={ru.pages.subscriptions.activateUserSearchPlaceholder}
                />
              </div>
              <span className="field__hint">{ru.pages.subscriptions.activateSearchHint}</span>

              {searchEnabled ? (
                usersQuery.isLoading ? (
                  <p className="text-sm muted">{ru.common.loading}</p>
                ) : usersQuery.error ? (
                  <div className="alert alert--danger">{getErrorMessage(usersQuery.error)}</div>
                ) : (usersQuery.data?.items.length ?? 0) === 0 ? (
                  <p className="text-sm muted">{ru.pages.subscriptions.activateNoUsers}</p>
                ) : (
                  <div className="stack stack--sm" style={{ marginTop: 4 }}>
                    {(usersQuery.data?.items ?? []).map((user) => (
                      <button
                        key={user.id}
                        type="button"
                        className="dropdown__item"
                        onClick={() =>
                          setSelectedUser({
                            id: user.id,
                            displayName: userDisplayName(user),
                            email: user.email,
                          })
                        }
                      >
                        <Avatar size="sm" firstName={user.firstName} lastName={user.lastName} photoUrl={user.photoUrl} />
                        <span style={{ minWidth: 0 }}>
                          <span style={{ display: 'block', fontWeight: 600 }}>{userDisplayName(user)}</span>
                          <span className="text-sm muted">{user.email}</span>
                        </span>
                        <UserRound
                          size={16}
                          aria-hidden="true"
                          className="muted"
                          style={{ marginLeft: 'auto' }}
                        />
                      </button>
                    ))}
                  </div>
                )
              ) : null}
            </>
          )}
        </div>

        <SelectField
          label={ru.pages.subscriptions.activatePlanLabel}
          value={planCode}
          onChange={(event) => setPlanCode(event.target.value)}
          options={plans.map((plan) => ({
            value: plan.code,
            label:
              plan.priceAmount > 0
                ? `${plan.name} — ${formatMoney(plan.priceAmount, plan.currency)} / ${ru.statuses.billingPeriod[plan.billingPeriod]}`
                : plan.name,
          }))}
          placeholder={ru.common.select}
          disabled={plansQuery.isLoading}
          hint={plansQuery.error ? getErrorMessage(plansQuery.error) : undefined}
        />

        <TextField
          label={ru.pages.subscriptions.activateDurationLabel}
          hint={ru.pages.subscriptions.activateDurationHint}
          type="number"
          min={1}
          max={120}
          value={durationMonths}
          onChange={(event) => setDurationMonths(event.target.value)}
        />

        <TextAreaField
          label={ru.pages.subscriptions.activateReasonLabel}
          placeholder={ru.pages.subscriptions.activateReasonPlaceholder}
          value={reason}
          onChange={(event) => setReason(event.target.value)}
        />

        <div className="alert alert--info">
          <ShieldCheck size={18} className="alert__icon" aria-hidden="true" />
          {ru.pages.subscriptions.activateSubtitle}
        </div>
      </div>
    </Modal>
  );
}
