import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CreditCard, Pencil, Plus, RefreshCw, ShieldCheck, Trash2 } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi, referenceApi } from '@/api/endpoints';
import type {
  AdminSubscriptionDto,
  BillingPeriod,
  CreatePlanRequest,
  Currency,
  SubscriptionPlanDto,
  SubscriptionStatus,
} from '@/api/types';
import { useAuth } from '@/auth/AuthContext';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { ConfirmDialog } from '@/components/ui/ConfirmDialog';
import { DataTable, type Column } from '@/components/ui/DataTable';
import { CheckboxField, SelectField, TextField, ToggleField } from '@/components/ui/Field';
import { Modal } from '@/components/ui/Modal';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { Skeleton, TableSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { Tabs } from '@/components/ui/Tabs';
import { useToast } from '@/components/ui/Toast';
import { AdminSubscriptionActions } from '@/components/subscriptions/AdminSubscriptionActions';
import { ActivateSubscriptionModal } from '@/components/subscriptions/ActivateSubscriptionModal';
import { ru } from '@/i18n';
import { usePageTitle, usePersistentState } from '@/hooks/useUi';
import { formatDate, formatMoney } from '@/lib/format';
import { subscriptionStatusTone } from '@/lib/status';

type TabId = 'plans' | 'subscriptions';

interface PlanFormState {
  id?: string;
  code: string;
  name: string;
  description: string;
  priceAmount: string;
  currency: Currency;
  billingPeriod: BillingPeriod;
  isActive: boolean;
}

const EMPTY_PLAN: PlanFormState = {
  code: '',
  name: '',
  description: '',
  priceAmount: '0',
  currency: 'RUB',
  billingPeriod: 'Month',
  isActive: true,
};

const SUBSCRIPTION_STATUSES: SubscriptionStatus[] = [
  'Pending',
  'PendingApproval',
  'Active',
  'Suspended',
  'Cancelled',
  'Expired',
];

export function SubscriptionsPage() {
  usePageTitle(ru.pages.subscriptions.title);
  const { isAdministrator } = useAuth();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();

  const initialTab: TabId = searchParams.get('tab') === 'subscriptions' ? 'subscriptions' : 'plans';
  const [tab, setTab] = useState<TabId>(initialTab);

  const [status, setStatus] = usePersistentState<SubscriptionStatus | ''>('admin.subscriptions.status', '');
  const [planId, setPlanId] = usePersistentState('admin.subscriptions.planId', '');
  const [page, setPage] = usePersistentState('admin.subscriptions.page', 1);
  const [pageSize, setPageSize] = usePersistentState('admin.subscriptions.pageSize', 20);
  const [activateOpen, setActivateOpen] = useState(false);

  const [planModalOpen, setPlanModalOpen] = useState(false);
  const [planForm, setPlanForm] = useState<PlanFormState>(EMPTY_PLAN);
  const [planError, setPlanError] = useState<string | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<SubscriptionPlanDto | null>(null);

  const [entitlementsPlan, setEntitlementsPlan] = useState<SubscriptionPlanDto | null>(null);
  const [entitlementDraft, setEntitlementDraft] = useState<Record<string, string>>({});

  const plansQuery = useQuery({ queryKey: ['admin', 'plans'], queryFn: adminApi.subscriptions.plans });
  const entitlementsQuery = useQuery({
    queryKey: ['reference', 'entitlements'],
    queryFn: referenceApi.entitlements,
  });

  const subscriptionsQuery = useQuery({
    queryKey: ['admin', 'subscriptions', { status, planId, page, pageSize }],
    queryFn: () =>
      adminApi.subscriptions.list({
        status: status || undefined,
        planId: planId || undefined,
        page,
        pageSize,
      }),
    enabled: tab === 'subscriptions',
  });

  useEffect(() => {
    const current = searchParams.get('tab');
    if (tab === 'subscriptions' && current !== 'subscriptions') {
      const next = new URLSearchParams(searchParams);
      next.set('tab', 'subscriptions');
      setSearchParams(next, { replace: true });
    } else if (tab === 'plans' && current) {
      const next = new URLSearchParams(searchParams);
      next.delete('tab');
      setSearchParams(next, { replace: true });
    }
  }, [tab]);

  const savePlanMutation = useMutation({
    mutationFn: (payload: { id?: string; body: CreatePlanRequest }) =>
      payload.id ? adminApi.subscriptions.updatePlan(payload.id, payload.body) : adminApi.subscriptions.createPlan(payload.body),
    onSuccess: async (_result, payload) => {
      toast.success(payload.id ? ru.pages.subscriptions.planUpdated : ru.pages.subscriptions.planCreated);
      setPlanModalOpen(false);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'plans'] });
    },
    onError: (error) => setPlanError(getErrorMessage(error, ru.errors.unknown)),
  });

  const deletePlanMutation = useMutation({
    mutationFn: (id: string) => adminApi.subscriptions.deletePlan(id),
    onSuccess: async () => {
      toast.success(ru.pages.subscriptions.planDeleted);
      setDeleteTarget(null);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'plans'] });
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const entitlementsMutation = useMutation({
    mutationFn: (payload: { plan: SubscriptionPlanDto; draft: Record<string, string> }) =>
      adminApi.subscriptions.updateEntitlements(payload.plan.id, {
        entitlements: Object.entries(payload.draft).map(([code, limit]) => ({
          code,
          limitValue: limit.trim() === '' ? null : Number(limit),
        })),
      }),
    onSuccess: async () => {
      toast.success(ru.pages.subscriptions.entitlementsSaved);
      setEntitlementsPlan(null);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'plans'] });
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const openCreatePlan = () => {
    setPlanForm(EMPTY_PLAN);
    setPlanError(null);
    setPlanModalOpen(true);
  };

  const openEditPlan = (plan: SubscriptionPlanDto) => {
    setPlanForm({
      id: plan.id,
      code: plan.code,
      name: plan.name,
      description: plan.description ?? '',
      priceAmount: String(plan.priceAmount),
      currency: plan.currency,
      billingPeriod: plan.billingPeriod,
      isActive: plan.isActive,
    });
    setPlanError(null);
    setPlanModalOpen(true);
  };

  const openEntitlements = (plan: SubscriptionPlanDto) => {
    const draft: Record<string, string> = {};
    for (const entitlement of plan.entitlements) {
      draft[entitlement.code] =
        entitlement.limitValue === null || entitlement.limitValue === undefined
          ? ''
          : String(entitlement.limitValue);
    }
    setEntitlementDraft(draft);
    setEntitlementsPlan(plan);
  };

  const submitPlan = () => {
    if (!planForm.code.trim()) {
      setPlanError(ru.pages.subscriptions.planCode);
      return;
    }
    if (!planForm.name.trim()) {
      setPlanError(ru.pages.subscriptions.planName);
      return;
    }
    const price = Number(planForm.priceAmount);
    if (!Number.isFinite(price) || price < 0) {
      setPlanError(ru.common.invalidNumber);
      return;
    }
    savePlanMutation.mutate({
      id: planForm.id,
      body: {
        code: planForm.code.trim().toLowerCase(),
        name: planForm.name.trim(),
        description: planForm.description.trim() || null,
        priceAmount: price,
        currency: planForm.currency,
        billingPeriod: planForm.billingPeriod,
        isActive: planForm.isActive,
      },
    });
  };

  const toggleEntitlement = (code: string, selected: boolean) => {
    setEntitlementDraft((current) => {
      const next = { ...current };
      if (selected) next[code] = '';
      else delete next[code];
      return next;
    });
  };

  const totalPlans = plansQuery.data?.length ?? 0;

  const planCodeById = new Map((plansQuery.data ?? []).map((plan) => [plan.id, plan.code]));

  const subscriptionColumns: Column<AdminSubscriptionDto>[] = [
    {
      key: 'user',
      header: ru.pages.subscriptions.columnUser,
      sortValue: (item) => item.userDisplayName,
      render: (item) => (
        <div>
          <div className="table__cell-main">{item.userDisplayName}</div>
          <div className="table__cell-sub">{item.userEmail}</div>
        </div>
      ),
    },
    {
      key: 'plan',
      header: ru.pages.subscriptions.columnPlan,
      sortValue: (item) => item.planName,
      render: (item) => (
        <div>
          <div className="table__cell-main">{item.planName}</div>
          <div className="table__cell-sub mono">{planCodeById.get(item.planId) ?? item.planId}</div>
        </div>
      ),
    },
    {
      key: 'status',
      header: ru.pages.subscriptions.columnStatus,
      sortValue: (item) => item.status,
      render: (item) => (
        <div>
          <Badge tone={subscriptionStatusTone(item.status)} dot>
            {ru.statuses.subscription[item.status]}
          </Badge>
          {item.status === 'Pending' ? (
            <div className="table__cell-sub">{ru.pages.subscriptions.pendingPaymentHint}</div>
          ) : null}
          {item.status === 'PendingApproval' ? (
            <div className="table__cell-sub">{ru.pages.subscriptions.pendingApprovalHint}</div>
          ) : null}
        </div>
      ),
    },
    {
      key: 'period',
      header: ru.pages.subscriptions.columnPeriod,
      sortValue: (item) => item.startedAt,
      render: (item) => (
        <div>
          <div>{formatDate(item.currentPeriodStart || item.startedAt)}</div>
          <div className="table__cell-sub">→ {formatDate(item.currentPeriodEnd)}</div>
          {item.paidAt ? (
            <div className="table__cell-sub">
              {ru.pages.subscriptions.paidAt}: {formatDate(item.paidAt)}
            </div>
          ) : null}
          {item.confirmedAt ? (
            <div className="table__cell-sub">
              {ru.pages.subscriptions.confirmedAt}: {formatDate(item.confirmedAt)}
            </div>
          ) : null}
        </div>
      ),
    },
    {
      key: 'provider',
      header: ru.pages.subscriptions.columnProvider,
      sortValue: (item) => item.provider,
      render: (item) => (
        <Badge tone={item.provider === 'Simulated' ? 'info' : 'neutral'}>
          {ru.statuses.paymentProvider[item.provider]}
        </Badge>
      ),
    },
    {
      key: 'autoRenew',
      header: ru.pages.subscriptions.columnAutoRenew,
      sortValue: (item) => (item.autoRenew ? 1 : 0),
      render: (item) => (
        <Badge tone={item.autoRenew ? 'success' : 'neutral'}>
          {item.autoRenew ? ru.common.on : ru.common.off}
        </Badge>
      ),
    },
  ];

  if (isAdministrator) {
    subscriptionColumns.push({
      key: 'actions',
      header: ru.pages.subscriptions.subscriptionActions,
      align: 'right',
      render: (item) => <AdminSubscriptionActions subscription={item} />,
    });
  }

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.subscriptions.title}
        subtitle={ru.pages.subscriptions.subtitle}
        actions={
          <>
            <Button
              variant="secondary"
              icon={<RefreshCw size={16} />}
              onClick={() => {
                if (tab === 'plans') void plansQuery.refetch();
                else void subscriptionsQuery.refetch();
              }}
              loading={tab === 'plans' ? plansQuery.isFetching : subscriptionsQuery.isFetching}
            >
              {ru.common.refresh}
            </Button>
            {tab === 'plans' ? (
              <Button variant="primary" icon={<Plus size={16} />} onClick={openCreatePlan}>
                {ru.pages.subscriptions.addPlan}
              </Button>
            ) : isAdministrator ? (
              <Button variant="primary" icon={<Plus size={16} />} onClick={() => setActivateOpen(true)}>
                {ru.pages.subscriptions.activateManually}
              </Button>
            ) : null}
          </>
        }
      />

      <Tabs
        label={ru.pages.subscriptions.title}
        value={tab}
        onChange={(value) => setTab(value as TabId)}
        items={[
          { id: 'plans', label: ru.pages.subscriptions.tabPlans, count: totalPlans },
          {
            id: 'subscriptions',
            label: ru.pages.subscriptions.tabSubscriptions,
            count: subscriptionsQuery.data?.totalCount,
          },
        ]}
      />

      {tab === 'plans' ? (
        <>
          <div className="alert alert--info">
            <ShieldCheck size={18} className="alert__icon" aria-hidden="true" />
            {ru.pages.subscriptions.plansHint}
          </div>
          {plansQuery.isLoading ? (
            <div className="plan-card-grid">
              {Array.from({ length: 3 }, (_, index) => (
                <Skeleton key={index} height={280} style={{ borderRadius: 16 }} />
              ))}
            </div>
          ) : plansQuery.error ? (
            <Card>
              <CardBody>
                <ErrorState
                  error={plansQuery.error}
                  title={ru.pages.subscriptions.loadError}
                  onRetry={() => plansQuery.refetch()}
                />
              </CardBody>
            </Card>
          ) : (plansQuery.data ?? []).length === 0 ? (
            <Card>
              <CardBody>
                <EmptyState
                  icon={<CreditCard size={24} />}
                  title={ru.pages.subscriptions.plansEmpty}
                  text={ru.pages.subscriptions.plansHint}
                  action={
                    <Button variant="primary" icon={<Plus size={16} />} onClick={openCreatePlan}>
                      {ru.pages.subscriptions.addPlan}
                    </Button>
                  }
                />
              </CardBody>
            </Card>
          ) : (
            <div className="plan-card-grid">
              {(plansQuery.data ?? []).map((plan) => (
                <article
                  key={plan.id}
                  className={`plan-card${plan.isActive ? '' : ' plan-card--inactive'}`}
                >
                  <div className="plan-card__head">
                    <div>
                      <div className="plan-card__code">{plan.code}</div>
                      <h2 style={{ fontSize: 18, marginTop: 4 }}>{plan.name}</h2>
                    </div>
                    <Badge tone={plan.isActive ? 'success' : 'neutral'} dot>
                      {plan.isActive ? ru.common.active : ru.common.inactive}
                    </Badge>
                  </div>

                  <div>
                    <span className="plan-card__price">{formatMoney(plan.priceAmount, plan.currency)}</span>
                    <span className="plan-card__price-period">
                      {' '}
                      / {ru.statuses.billingPeriod[plan.billingPeriod]}
                    </span>
                  </div>

                  {plan.description ? <p className="text-sm muted">{plan.description}</p> : null}

                  <div className="plan-card__entitlements">
                    {plan.entitlements.map((entitlement) => (
                      <div key={entitlement.code} className="plan-card__entitlement">
                        <ShieldCheck size={14} aria-hidden="true" style={{ color: 'var(--primary)' }} />
                        <span>{entitlement.name}</span>
                        <span className="muted" style={{ marginLeft: 'auto', fontSize: 11.5 }}>
                          {entitlement.limitValue === null || entitlement.limitValue === undefined
                            ? ru.common.unlimited
                            : `${entitlement.limitValue} / ${ru.statuses.billingPeriod[plan.billingPeriod]}`}
                        </span>
                      </div>
                    ))}
                    {plan.entitlements.length === 0 ? (
                      <span className="text-sm muted">{ru.pages.subscriptions.entitlementsHint}</span>
                    ) : null}
                  </div>

                  <div className="plan-card__actions">
                    <Button size="sm" variant="secondary" icon={<Pencil size={14} />} onClick={() => openEditPlan(plan)}>
                      {ru.common.edit}
                    </Button>
                    <Button
                      size="sm"
                      variant="secondary"
                      icon={<ShieldCheck size={14} />}
                      onClick={() => openEntitlements(plan)}
                    >
                      {ru.pages.subscriptions.entitlements}
                    </Button>
                    <Button
                      size="sm"
                      variant="ghost"
                      icon={<Trash2 size={14} />}
                      onClick={() => setDeleteTarget(plan)}
                      aria-label={`${ru.pages.subscriptions.deletePlan}: ${plan.name}`}
                    >
                      {ru.common.delete}
                    </Button>
                  </div>
                </article>
              ))}
            </div>
          )}
        </>
      ) : (
        <>
          <div className="filters">
            <SelectField
              className="filters__field"
              label={ru.pages.subscriptions.filterStatus}
              value={status}
              onChange={(event) => {
                setStatus(event.target.value as SubscriptionStatus | '');
                setPage(1);
              }}
              options={SUBSCRIPTION_STATUSES.map((value) => ({
                value,
                label: ru.statuses.subscription[value],
              }))}
              placeholder={ru.common.all}
            />
            <SelectField
              className="filters__field"
              label={ru.pages.subscriptions.filterPlan}
              value={planId}
              onChange={(event) => {
                setPlanId(event.target.value);
                setPage(1);
              }}
              options={(plansQuery.data ?? []).map((plan) => ({ value: plan.id, label: plan.name }))}
              placeholder={ru.common.all}
            />
            <div className="filters__actions">
              <Button
                variant="ghost"
                onClick={() => {
                  setStatus('');
                  setPlanId('');
                  setPage(1);
                }}
                disabled={!status && !planId}
              >
                {ru.common.resetFilters}
              </Button>
            </div>
          </div>

          <Card>
            <CardHeader
              title={ru.pages.subscriptions.subscriptionsTitle}
              subtitle={
                subscriptionsQuery.data
                  ? `${ru.common.total}: ${subscriptionsQuery.data.totalCount}`
                  : ru.common.loading
              }
            />
            <CardBody flush>
              {subscriptionsQuery.isLoading ? (
                <TableSkeleton rows={6} columns={6} />
              ) : subscriptionsQuery.error ? (
                <ErrorState
                  error={subscriptionsQuery.error}
                  onRetry={() => subscriptionsQuery.refetch()}
                />
              ) : subscriptionsQuery.data && subscriptionsQuery.data.items.length === 0 ? (
                <EmptyState icon={<CreditCard size={24} />} title={ru.common.empty} text={ru.common.emptyText} />
              ) : subscriptionsQuery.data ? (
                <>
                  <DataTable
                    columns={subscriptionColumns}
                    rows={subscriptionsQuery.data.items}
                    rowKey={(item) => item.id}
                    caption={ru.pages.subscriptions.subscriptionsTitle}
                  />
                  <Pagination
                    page={subscriptionsQuery.data.page}
                    pageSize={subscriptionsQuery.data.pageSize}
                    totalCount={subscriptionsQuery.data.totalCount}
                    totalPages={subscriptionsQuery.data.totalPages}
                    onPageChange={setPage}
                    onPageSizeChange={(size) => {
                      setPageSize(size);
                      setPage(1);
                    }}
                  />
                </>
              ) : null}
            </CardBody>
          </Card>
        </>
      )}

      <Modal
        open={planModalOpen}
        onClose={() => setPlanModalOpen(false)}
        title={planForm.id ? ru.pages.subscriptions.editPlan : ru.pages.subscriptions.createPlan}
        subtitle={ru.pages.subscriptions.plansHint}
        size="lg"
        footer={
          <>
            <Button variant="secondary" onClick={() => setPlanModalOpen(false)} disabled={savePlanMutation.isPending}>
              {ru.common.cancel}
            </Button>
            <Button variant="primary" onClick={submitPlan} loading={savePlanMutation.isPending}>
              {ru.pages.subscriptions.savePlan}
            </Button>
          </>
        }
      >
        <div className="stack">
          {planError ? <div className="alert alert--danger">{planError}</div> : null}
          <div className="form-grid">
            <TextField
              label={ru.pages.subscriptions.planCode}
              value={planForm.code}
              onChange={(event) => setPlanForm((form) => ({ ...form, code: event.target.value }))}
              hint="free, premium, team"
              required
            />
            <TextField
              label={ru.pages.subscriptions.planName}
              value={planForm.name}
              onChange={(event) => setPlanForm((form) => ({ ...form, name: event.target.value }))}
              required
            />
            <TextField
              className="form-grid--full"
              label={ru.pages.subscriptions.planDescription}
              value={planForm.description}
              onChange={(event) => setPlanForm((form) => ({ ...form, description: event.target.value }))}
            />
            <TextField
              label={ru.pages.subscriptions.planPrice}
              type="number"
              min={0}
              step="0.01"
              value={planForm.priceAmount}
              onChange={(event) => setPlanForm((form) => ({ ...form, priceAmount: event.target.value }))}
            />
            <SelectField
              label={ru.pages.subscriptions.planCurrency}
              value={planForm.currency}
              onChange={(event) =>
                setPlanForm((form) => ({ ...form, currency: event.target.value as Currency }))
              }
              options={[
                { value: 'RUB', label: 'RUB — российский рубль' },
                { value: 'USD', label: 'USD — доллар США' },
                { value: 'EUR', label: 'EUR — евро' },
              ]}
            />
            <SelectField
              label={ru.pages.subscriptions.planBilling}
              value={planForm.billingPeriod}
              onChange={(event) =>
                setPlanForm((form) => ({
                  ...form,
                  billingPeriod: event.target.value as BillingPeriod,
                }))
              }
              options={[
                { value: 'Month', label: ru.statuses.billingPeriod.Month },
                { value: 'Year', label: ru.statuses.billingPeriod.Year },
              ]}
            />
            <div style={{ display: 'flex', alignItems: 'flex-end' }}>
              <ToggleField
                label={ru.pages.subscriptions.planActive}
                checked={planForm.isActive}
                onChange={(checked) => setPlanForm((form) => ({ ...form, isActive: checked }))}
              />
            </div>
          </div>
        </div>
      </Modal>

      <Modal
        open={Boolean(entitlementsPlan)}
        onClose={() => setEntitlementsPlan(null)}
        title={ru.pages.subscriptions.entitlementsTitle}
        subtitle={entitlementsPlan ? `${entitlementsPlan.name} · ${ru.pages.subscriptions.entitlementsHint}` : undefined}
        size="lg"
        footer={
          <>
            <Button variant="secondary" onClick={() => setEntitlementsPlan(null)} disabled={entitlementsMutation.isPending}>
              {ru.common.cancel}
            </Button>
            <Button
              variant="primary"
              loading={entitlementsMutation.isPending}
              onClick={() =>
                entitlementsPlan &&
                entitlementsMutation.mutate({ plan: entitlementsPlan, draft: entitlementDraft })
              }
            >
              {ru.common.save}
            </Button>
          </>
        }
      >
        {entitlementsQuery.isLoading ? (
          <p className="text-sm muted">{ru.common.loading}</p>
        ) : entitlementsQuery.error ? (
          <ErrorState error={entitlementsQuery.error} onRetry={() => entitlementsQuery.refetch()} compact />
        ) : (
          <div className="permission-grid">
            {(entitlementsQuery.data ?? []).map((entitlement) => {
              const selected = Object.prototype.hasOwnProperty.call(entitlementDraft, entitlement.code);
              return (
                <div
                  key={entitlement.code}
                  className={`permission-card${selected ? ' permission-card--selected' : ''}`}
                >
                  <div className="permission-card__body">
                    <CheckboxField
                      label={entitlement.name}
                      hint={entitlement.description ?? entitlement.code}
                      checked={selected}
                      onChange={(event) => toggleEntitlement(entitlement.code, event.target.checked)}
                    />
                    {selected ? (
                      <div className="permission-card__limit">
                        <span className="field__hint">{ru.pages.subscriptions.entitlementLimit}</span>
                        <input
                          className="input"
                          type="number"
                          min={0}
                          placeholder={ru.pages.subscriptions.entitlementLimitHint}
                          value={entitlementDraft[entitlement.code] ?? ''}
                          onChange={(event) =>
                            setEntitlementDraft((current) => ({
                              ...current,
                              [entitlement.code]: event.target.value,
                            }))
                          }
                          aria-label={`${ru.pages.subscriptions.entitlementLimit}: ${entitlement.name}`}
                        />
                      </div>
                    ) : null}
                  </div>
                </div>
              );
            })}
          </div>
        )}
      </Modal>

      <ConfirmDialog
        open={Boolean(deleteTarget)}
        title={ru.pages.subscriptions.deleteTitle}
        description={ru.pages.subscriptions.deleteText}
        confirmLabel={ru.common.delete}
        loading={deletePlanMutation.isPending}
        onConfirm={() => deleteTarget && deletePlanMutation.mutate(deleteTarget.id)}
        onClose={() => setDeleteTarget(null)}
      />
      <ActivateSubscriptionModal open={activateOpen} onClose={() => setActivateOpen(false)} />
    </div>
  );
}
