import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { BarChart3, CalendarClock, CreditCard, Flag, MailCheck, Plus, ShieldCheck, UserCog } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi } from '@/api/endpoints';
import type { AccountStatus, Role, UpdateUserRolesRequest, UpdateUserStatusRequest } from '@/api/types';
import { useAuth } from '@/auth/AuthContext';
import { Avatar } from '@/components/ui/Avatar';
import { Badge } from '@/components/ui/Badge';
import { Button, buttonClassName } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { DataTable, type Column } from '@/components/ui/DataTable';
import { CheckboxField, SelectField, TextAreaField } from '@/components/ui/Field';
import { Modal } from '@/components/ui/Modal';
import { PageHeader, BackLink } from '@/components/ui/PageHeader';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { useToast } from '@/components/ui/Toast';
import { AdminSubscriptionActions } from '@/components/subscriptions/AdminSubscriptionActions';
import { ActivateSubscriptionModal } from '@/components/subscriptions/ActivateSubscriptionModal';
import { ru } from '@/i18n';
import { usePageTitle } from '@/hooks/useUi';
import { formatDate, formatDateTime, formatPercent } from '@/lib/format';
import { accountStatusTone, complaintStatusTone, gameStatusTone, roleTone, subscriptionStatusTone } from '@/lib/status';
import type { UserSessionDto } from '@/api/types';

const STATUS_VALUES: AccountStatus[] = ['Active', 'Suspended', 'Blocked'];

export function UserDetailPage() {
  const { id = '' } = useParams();
  const { isAdministrator } = useAuth();
  const toast = useToast();
  const queryClient = useQueryClient();

  const [statusOpen, setStatusOpen] = useState(false);
  const [statusValue, setStatusValue] = useState<AccountStatus>('Active');
  const [statusReason, setStatusReason] = useState('');
  const [statusError, setStatusError] = useState<string | null>(null);

  const [rolesOpen, setRolesOpen] = useState(false);
  const [rolesDraft, setRolesDraft] = useState<Role[]>(['User']);
  const [rolesError, setRolesError] = useState<string | null>(null);

  const [activateSubscriptionOpen, setActivateSubscriptionOpen] = useState(false);

  const query = useQuery({
    queryKey: ['admin', 'users', id],
    queryFn: () => adminApi.users.get(id),
    enabled: Boolean(id),
  });

  const subscriptionsQuery = useQuery({
    queryKey: ['admin', 'subscriptions', 'user', id],
    queryFn: () => adminApi.subscriptions.getForUser(id),
    enabled: Boolean(id),
  });

  usePageTitle(
    query.data ? `${query.data.user.firstName} ${query.data.user.lastName}` : ru.pages.users.detailTitle,
  );

  const statusMutation = useMutation({
    mutationFn: (payload: UpdateUserStatusRequest) => adminApi.users.updateStatus(id, payload),
    onSuccess: async () => {
      toast.success(ru.pages.users.statusSaved);
      setStatusOpen(false);
      setStatusReason('');
      setStatusError(null);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'users'] });
    },
    onError: (error) => {
      setStatusError(getErrorMessage(error, ru.errors.unknown));
    },
  });

  const rolesMutation = useMutation({
    mutationFn: (payload: UpdateUserRolesRequest) => adminApi.users.updateRoles(id, payload),
    onSuccess: async () => {
      toast.success(ru.pages.users.rolesSaved);
      setRolesOpen(false);
      setRolesError(null);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'users'] });
    },
    onError: (error) => {
      setRolesError(getErrorMessage(error, ru.errors.unknown));
    },
  });

  const confirmEmailMutation = useMutation({
    mutationFn: () => adminApi.users.confirmEmail(id),
    onSuccess: async () => {
      toast.success(ru.pages.users.emailConfirmed);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'users'] });
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error, ru.errors.unknown)),
  });

  const confirmPhoneMutation = useMutation({
    mutationFn: () => adminApi.users.confirmPhone(id),
    onSuccess: async () => {
      toast.success(ru.pages.users.phoneConfirmed);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'users'] });
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error, ru.errors.unknown)),
  });

  if (query.isLoading) {
    return (
      <div className="stack">
        <PageSkeleton />
      </div>
    );
  }

  if (query.error || !query.data) {
    return (
      <div className="stack">
        <BackLink to="/admin/users">{ru.pages.users.backToList}</BackLink>
        <Card>
          <CardBody>
            <ErrorState
              error={query.error}
              title={ru.pages.users.loadError}
              onRetry={() => query.refetch()}
            />
            <div className="row" style={{ justifyContent: 'center', marginTop: 12 }}>
              <Link to="/admin/users" className="btn btn--secondary">
                {ru.pages.users.backToList}
              </Link>
            </div>
          </CardBody>
        </Card>
      </div>
    );
  }

  const details = query.data;
  const user = details.user;
  const displayName = `${user.firstName} ${user.lastName}`.trim() || user.email;

  const openStatusModal = () => {
    setStatusValue(user.accountStatus);
    setStatusReason('');
    setStatusError(null);
    setStatusOpen(true);
  };

  const openRolesModal = () => {
    setRolesDraft([...user.roles]);
    setRolesError(null);
    setRolesOpen(true);
  };

  const submitStatus = () => {
    if (!statusReason.trim()) {
      setStatusError(ru.pages.users.statusReasonRequired);
      return;
    }
    statusMutation.mutate({ status: statusValue, reason: statusReason.trim() });
  };

  const submitRoles = () => {
    const next = rolesDraft.includes('User') ? rolesDraft : (['User', ...rolesDraft] as Role[]);
    if (next.length === 0) {
      setRolesError(ru.common.required);
      return;
    }
    rolesMutation.mutate({ roles: next });
  };

  const sessionColumns: Column<UserSessionDto>[] = [
    {
      key: 'device',
      header: ru.pages.users.sessionDevice,
      render: (session) => (
        <div>
          <div className="table__cell-main">{session.deviceName ?? ru.common.notSpecified}</div>
          {session.isCurrent ? (
            <Badge tone="success" dot>
              {ru.pages.users.currentSession}
            </Badge>
          ) : null}
        </div>
      ),
    },
    {
      key: 'ip',
      header: ru.pages.users.sessionIp,
      render: (session) => <span className="mono">{session.ipAddress ?? '—'}</span>,
    },
    {
      key: 'created',
      header: ru.pages.users.sessionCreated,
      render: (session) => formatDateTime(session.createdAt),
    },
    {
      key: 'lastSeen',
      header: ru.pages.users.sessionLastSeen,
      render: (session) => formatDateTime(session.lastSeenAt),
    },
    {
      key: 'expires',
      header: ru.pages.users.sessionExpires,
      render: (session) => formatDate(session.expiresAt),
    },
  ];

  return (
    <div className="stack">
      <BackLink to="/admin/users">{ru.pages.users.backToList}</BackLink>

      <PageHeader
        eyebrow={
          <span className="row" style={{ gap: 6 }}>
            {ru.pages.users.detailTitle}
          </span>
        }
        title={
          <span className="row" style={{ gap: 12 }}>
            <Avatar firstName={user.firstName} lastName={user.lastName} photoUrl={user.photoUrl} size="lg" />
            {displayName}
            <Badge tone={accountStatusTone(user.accountStatus)} dot>
              {ru.statuses.account[user.accountStatus]}
            </Badge>
          </span>
        }
        subtitle={user.email}
        actions={
          <>
            {isAdministrator ? (
              <Link
                to={`/admin/analytics?userId=${id}`}
                className={buttonClassName({ variant: 'secondary' })}
              >
                <BarChart3 size={16} />
                {ru.player.analytics.title}
              </Link>
            ) : null}
            <Button variant="secondary" icon={<UserCog size={16} />} onClick={openStatusModal}>
              {ru.pages.users.changeStatus}
            </Button>
            {isAdministrator ? (
              <Button variant="primary" icon={<ShieldCheck size={16} />} onClick={openRolesModal}>
                {ru.pages.users.changeRoles}
              </Button>
            ) : null}
          </>
        }
      />

      <div className="split-grid">
        <div className="stack">
          <Card>
            <CardHeader
              title={ru.pages.users.contactTitle}
              actions={
                !user.emailConfirmed ? (
                  <Button
                    size="sm"
                    variant="secondary"
                    loading={confirmEmailMutation.isPending}
                    onClick={() => confirmEmailMutation.mutate()}
                  >
                    {ru.pages.users.confirmEmail}
                  </Button>
                ) : null
              }
            />
            <CardBody>
              <div className="detail-grid">
                <div className="detail-item">
                  <div className="detail-item__label">Email</div>
                  <div className="detail-item__value row" style={{ gap: 8 }}>
                    {user.email}
                    <Badge tone={user.emailConfirmed ? 'success' : 'warning'}>
                      {user.emailConfirmed ? ru.pages.users.emailConfirmed : ru.pages.users.emailNotConfirmed}
                    </Badge>
                  </div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.users.phone}</div>
                  <div className="detail-item__value row" style={{ gap: 8 }}>
                    {user.phoneNumber ?? ru.common.notSpecified}
                    {user.phoneNumber ? (
                      <Badge tone={user.phoneConfirmed ? 'success' : 'warning'}>
                        {user.phoneConfirmed ? ru.pages.users.phoneConfirmed : ru.pages.users.phoneNotConfirmed}
                      </Badge>
                    ) : null}
                    {user.phoneNumber && !user.phoneConfirmed ? (
                      <Button
                        size="sm"
                        variant="secondary"
                        loading={confirmPhoneMutation.isPending}
                        onClick={() => confirmPhoneMutation.mutate()}
                      >
                        {ru.pages.users.confirmPhone}
                      </Button>
                    ) : null}
                  </div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.users.columnCity}</div>
                  <div className="detail-item__value">{user.cityName ?? ru.common.notSpecified}</div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.users.registered}</div>
                  <div className="detail-item__value">{formatDateTime(user.createdAt)}</div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.nav.roleLabel}</div>
                  <div className="detail-item__value row" style={{ gap: 4 }}>
                    {user.roles.map((role) => (
                      <Badge key={role} tone={roleTone(role)}>
                        {ru.statuses.role[role]}
                      </Badge>
                    ))}
                  </div>
                </div>
              </div>
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.pages.users.activityTitle} />
            <CardBody>
              <div className="detail-grid">
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.users.attended}</div>
                  <div className="detail-item__value" style={{ fontSize: 26, fontWeight: 700 }}>
                    {formatPercent(details.stats.attendanceRate)}
                  </div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.users.columnGames}</div>
                  <div className="detail-item__value" style={{ fontSize: 26, fontWeight: 700 }}>
                    {details.stats.gamesPlayed}
                  </div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.users.organized}</div>
                  <div className="detail-item__value" style={{ fontSize: 26, fontWeight: 700 }}>
                    {details.stats.gamesOrganized}
                  </div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.users.noShow}</div>
                  <div className="detail-item__value" style={{ fontSize: 26, fontWeight: 700 }}>
                    {details.stats.noShowCount}
                  </div>
                </div>
              </div>
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.pages.users.sessionsTitle} />
            <CardBody flush>
              {details.sessions.length === 0 ? (
                <EmptyState compact title={ru.pages.users.noSessions} text="" icon={<ShieldCheck size={22} />} />
              ) : (
                <DataTable
                  columns={sessionColumns}
                  rows={details.sessions}
                  rowKey={(session) => session.id}
                  caption={ru.pages.users.sessionsTitle}
                />
              )}
            </CardBody>
          </Card>
        </div>

        <div className="stack">
          <Card>
            <CardHeader
              title={ru.pages.subscriptions.userSubscriptionsTitle}
              subtitle={ru.pages.subscriptions.userSubscriptionsHint}
              actions={
                isAdministrator ? (
                  <Button
                    size="sm"
                    variant="secondary"
                    icon={<Plus size={14} />}
                    onClick={() => setActivateSubscriptionOpen(true)}
                  >
                    {ru.pages.subscriptions.activateManually}
                  </Button>
                ) : null
              }
            />
            <CardBody>
              {subscriptionsQuery.isLoading ? (
                <div className="stack">
                  <span className="skeleton skeleton--text" style={{ height: 52, width: '100%' }} />
                  <span className="skeleton skeleton--text" style={{ height: 52, width: '100%' }} />
                </div>
              ) : subscriptionsQuery.error ? (
                <ErrorState
                  error={subscriptionsQuery.error}
                  title={ru.pages.subscriptions.userSubscriptionsLoadError}
                  onRetry={() => subscriptionsQuery.refetch()}
                  compact
                />
              ) : (subscriptionsQuery.data ?? []).length === 0 ? (
                <EmptyState
                  compact
                  icon={<CreditCard size={22} />}
                  title={ru.pages.subscriptions.noUserSubscriptions}
                  text={ru.pages.subscriptions.activateSubtitle}
                />
              ) : (
                <div className="stack stack--sm">
                  {(subscriptionsQuery.data ?? []).map((subscription) => (
                    <div
                      key={subscription.id}
                      style={{
                        border: '1px solid var(--line)',
                        borderRadius: 12,
                        padding: 14,
                      }}
                    >
                      <div className="row row--between" style={{ gap: 8 }}>
                        <span className="row" style={{ gap: 8, minWidth: 0 }}>
                          <strong>{subscription.planName}</strong>
                          <Badge tone={subscriptionStatusTone(subscription.status)} dot>
                            {ru.statuses.subscription[subscription.status]}
                          </Badge>
                        </span>
                        <AdminSubscriptionActions subscription={subscription} />
                      </div>
                      <div className="detail-grid" style={{ marginTop: 10 }}>
                        <div className="detail-item">
                          <div className="detail-item__label">{ru.pages.subscriptions.currentPeriod}</div>
                          <div className="detail-item__value">
                            {formatDate(subscription.currentPeriodStart || subscription.startedAt)} —{' '}
                            {formatDate(subscription.currentPeriodEnd)}
                          </div>
                        </div>
                        <div className="detail-item">
                          <div className="detail-item__label">{ru.pages.subscriptions.columnProvider}</div>
                          <div className="detail-item__value row" style={{ gap: 6 }}>
                            <Badge tone={subscription.provider === 'Simulated' ? 'info' : 'neutral'}>
                              {ru.statuses.paymentProvider[subscription.provider]}
                            </Badge>
                            {subscription.autoRenew ? (
                              <span className="text-sm muted">
                                {ru.pages.subscriptions.columnAutoRenew}: {ru.common.on}
                              </span>
                            ) : null}
                          </div>
                        </div>
                        {subscription.paidAt ? (
                          <div className="detail-item">
                            <div className="detail-item__label">{ru.pages.subscriptions.paidAt}</div>
                            <div className="detail-item__value">{formatDate(subscription.paidAt)}</div>
                          </div>
                        ) : null}
                        {subscription.confirmedAt ? (
                          <div className="detail-item">
                            <div className="detail-item__label">{ru.pages.subscriptions.confirmedAt}</div>
                            <div className="detail-item__value">{formatDate(subscription.confirmedAt)}</div>
                          </div>
                        ) : null}
                        {subscription.status === 'Pending' ? (
                          <div className="detail-item detail-item--full">
                            <div className="alert alert--info">{ru.pages.subscriptions.pendingPaymentHint}</div>
                          </div>
                        ) : null}
                        {subscription.status === 'PendingApproval' ? (
                          <div className="detail-item detail-item--full">
                            <div className="alert alert--warning">{ru.pages.subscriptions.pendingApprovalHint}</div>
                          </div>
                        ) : null}
                        {subscription.status === 'Suspended' ? (
                          <div className="detail-item detail-item--full">
                            <div className="alert alert--warning">{ru.pages.subscriptions.suspendedHint}</div>
                          </div>
                        ) : null}
                        {subscription.cancelledAt ? (
                          <div className="detail-item">
                            <div className="detail-item__label">{ru.pages.subscriptions.cancelledAt}</div>
                            <div className="detail-item__value">{formatDate(subscription.cancelledAt)}</div>
                          </div>
                        ) : null}
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.pages.users.gamesTitle} />
            <CardBody flush>
              {details.games.length === 0 ? (
                <EmptyState
                  compact
                  title={ru.pages.users.noGames}
                  text=""
                  icon={<CalendarClock size={22} />}
                />
              ) : (
                <div className="stack stack--sm" style={{ padding: '4px 0' }}>
                  {details.games.slice(0, 6).map((game) => (
                    <Link
                      key={game.id}
                      to={`/admin/games/${game.id}`}
                      className="dropdown__item"
                      style={{ padding: '10px 12px' }}
                    >
                      <span style={{ minWidth: 0, flex: 1 }}>
                        <span style={{ display: 'block', fontWeight: 600 }}>{game.name}</span>
                        <span className="text-sm muted" style={{ display: 'block' }}>
                          {formatDateTime(game.startDateTimeUtc, game.timeZoneId)}
                        </span>
                      </span>
                      <Badge tone={gameStatusTone(game.status)}>{ru.statuses.game[game.status]}</Badge>
                    </Link>
                  ))}
                </div>
              )}
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.pages.users.complaintsTitle} />
            <CardBody flush>
              {details.complaints.length === 0 ? (
                <EmptyState compact title={ru.pages.users.noComplaints} text="" icon={<Flag size={22} />} />
              ) : (
                <div className="stack stack--sm" style={{ padding: '4px 0' }}>
                  {details.complaints.slice(0, 5).map((complaint) => (
                    <div key={complaint.id} className="row row--between" style={{ padding: '10px 12px' }}>
                      <span>
                        <span style={{ display: 'block', fontSize: 13 }}>
                          {ru.statuses.complaintCategory[complaint.category]}
                        </span>
                        <span className="text-sm muted">{formatDate(complaint.createdAt)}</span>
                      </span>
                      <Badge tone={complaintStatusTone(complaint.status)}>
                        {ru.statuses.complaint[complaint.status]}
                      </Badge>
                    </div>
                  ))}
                </div>
              )}
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.pages.users.blacklistTitle} />
            <CardBody flush>
              {details.blacklist.length === 0 ? (
                <EmptyState compact title={ru.pages.users.noBlacklist} text="" icon={<ShieldCheck size={22} />} />
              ) : (
                <div className="stack stack--sm" style={{ padding: '4px 0' }}>
                  {details.blacklist.map((entry) => (
                    <div key={entry.id} className="row row--between" style={{ padding: '10px 12px' }}>
                      <span>
                        <span style={{ display: 'block', fontSize: 13 }}>{entry.reason ?? ru.common.notSpecified}</span>
                        <span className="text-sm muted">
                          {entry.organizerName ?? '—'} · {formatDate(entry.createdAt)}
                        </span>
                      </span>
                      <Badge tone={entry.isActive ? 'danger' : 'neutral'}>
                        {entry.isActive ? ru.common.active : ru.common.inactive}
                      </Badge>
                    </div>
                  ))}
                </div>
              )}
            </CardBody>
          </Card>
        </div>
      </div>

      <Modal
        open={statusOpen}
        onClose={() => setStatusOpen(false)}
        title={ru.pages.users.statusModalTitle}
        subtitle={displayName}
        footer={
          <>
            <Button variant="secondary" onClick={() => setStatusOpen(false)} disabled={statusMutation.isPending}>
              {ru.common.cancel}
            </Button>
            <Button variant="primary" onClick={submitStatus} loading={statusMutation.isPending}>
              {ru.pages.users.statusSave}
            </Button>
          </>
        }
      >
        <div className="stack">
          {statusError ? <div className="alert alert--danger">{statusError}</div> : null}
          <SelectField
            label={ru.pages.users.statusTitle}
            value={statusValue}
            onChange={(event) => setStatusValue(event.target.value as AccountStatus)}
            options={STATUS_VALUES.map((value) => ({
              value,
              label: ru.statuses.account[value],
            }))}
          />
          <TextAreaField
            label={ru.pages.users.statusReason}
            placeholder={ru.pages.users.statusReasonPlaceholder}
            value={statusReason}
            onChange={(event) => setStatusReason(event.target.value)}
            hint={ru.pages.users.statusHint}
          />
        </div>
      </Modal>

      <Modal
        open={rolesOpen}
        onClose={() => setRolesOpen(false)}
        title={ru.pages.users.rolesModalTitle}
        subtitle={displayName}
        footer={
          <>
            <Button variant="secondary" onClick={() => setRolesOpen(false)} disabled={rolesMutation.isPending}>
              {ru.common.cancel}
            </Button>
            <Button variant="primary" onClick={submitRoles} loading={rolesMutation.isPending}>
              {ru.pages.users.rolesSave}
            </Button>
          </>
        }
      >
        <div className="stack">
          {rolesError ? <div className="alert alert--danger">{rolesError}</div> : null}
          <p className="text-sm muted">{ru.pages.users.rolesHint}</p>
          {(['User', 'Moderator', 'Administrator'] as Role[]).map((role) => (
            <CheckboxField
              key={role}
              label={ru.statuses.role[role]}
              checked={rolesDraft.includes(role)}
              disabled={role === 'User'}
              onChange={(event) => {
                if (role === 'User') return;
                setRolesDraft((current) =>
                  event.target.checked ? [...current, role] : current.filter((item) => item !== role),
                );
              }}
              hint={role === 'User' ? ru.pages.users.rolesUserRequired : undefined}
            />
          ))}
          <div className="alert alert--warning">
            <ShieldCheck size={18} aria-hidden="true" className="alert__icon" />
            {ru.pages.users.rolesHint}
          </div>
        </div>
      </Modal>

      <ActivateSubscriptionModal
        open={activateSubscriptionOpen}
        onClose={() => setActivateSubscriptionOpen(false)}
        presetUser={{ id: user.id, displayName, email: user.email }}
      />

      <p className="text-sm muted row" style={{ gap: 6 }}>
        <MailCheck size={14} aria-hidden="true" />
        {ru.pages.users.detailSubtitle} · ID: <span className="mono">{user.id}</span>
      </p>
    </div>
  );
}
