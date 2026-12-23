import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { BellRing, RefreshCw, Search, Send } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi } from '@/api/endpoints';
import type { BroadcastRequest, NotificationDto, NotificationType, Role } from '@/api/types';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { ConfirmDialog } from '@/components/ui/ConfirmDialog';
import { DataTable, type Column } from '@/components/ui/DataTable';
import { SelectField, TextAreaField, TextField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { TableSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { Tabs } from '@/components/ui/Tabs';
import { useToast } from '@/components/ui/Toast';
import { ru } from '@/i18n';
import { useDebouncedValue, usePageTitle, usePersistentState } from '@/hooks/useUi';
import { formatDateTime } from '@/lib/format';

type TabId = 'journal' | 'broadcast';

const NOTIFICATION_TYPES: NotificationType[] = [
  'JoinConfirmed',
  'WaitlistJoined',
  'PromotedFromWaitlist',
  'GameCancelled',
  'GameChanged',
  'Reminder24h',
  'Reminder12h',
  'Reminder3h',
  'RatingsOpen',
  'NewRating',
  'SubscriptionChanged',
  'ModerationAction',
  'ComplaintResolved',
  'GameFull',
  'Broadcast',
];

const ROLES: Role[] = ['User', 'Moderator', 'Administrator'];

export function NotificationsPage() {
  usePageTitle(ru.pages.notifications.title);
  const toast = useToast();
  const queryClient = useQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();

  const initialTab: TabId = searchParams.get('tab') === 'broadcast' ? 'broadcast' : 'journal';
  const [tab, setTab] = useState<TabId>(initialTab);

  const [searchInput, setSearchInput] = usePersistentState('admin.notifications.search', '');
  const debouncedSearch = useDebouncedValue(searchInput, 350);
  const [typeFilter, setTypeFilter] = usePersistentState<NotificationType | ''>('admin.notifications.type', '');
  const [page, setPage] = usePersistentState('admin.notifications.page', 1);
  const [pageSize, setPageSize] = usePersistentState('admin.notifications.pageSize', 20);

  const [audience, setAudience] = useState<'all' | 'role'>('all');
  const [audienceRole, setAudienceRole] = useState<Role>('User');
  const [broadcastType, setBroadcastType] = useState<NotificationType>('Broadcast');
  const [title, setTitle] = useState('');
  const [message, setMessage] = useState('');
  const [formError, setFormError] = useState<string | null>(null);
  const [confirmOpen, setConfirmOpen] = useState(false);

  const journalQuery = useQuery({
    queryKey: ['admin', 'notifications', { search: debouncedSearch, typeFilter, page, pageSize }],
    queryFn: () =>
      adminApi.notifications.list({
        search: debouncedSearch,
        type: typeFilter || undefined,
        page,
        pageSize,
      }),
    enabled: tab === 'journal',
  });

  useEffect(() => {
    const current = searchParams.get('tab');
    if (tab === 'broadcast' && current !== 'broadcast') {
      const next = new URLSearchParams(searchParams);
      next.set('tab', 'broadcast');
      setSearchParams(next, { replace: true });
    } else if (tab === 'journal' && current) {
      const next = new URLSearchParams(searchParams);
      next.delete('tab');
      setSearchParams(next, { replace: true });
    }
  }, [tab]);

  const broadcastMutation = useMutation({
    mutationFn: (payload: BroadcastRequest) => adminApi.notifications.broadcast(payload),
    onSuccess: async (result) => {
      toast.success(ru.pages.notifications.sent.replace('{count}', String(result.sentCount)));
      setConfirmOpen(false);
      setTitle('');
      setMessage('');
      setBroadcastType('Broadcast');
      setFormError(null);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'notifications'] });
      await queryClient.invalidateQueries({ queryKey: ['notifications'] });
    },
    onError: (error) => {
      setConfirmOpen(false);
      setFormError(getErrorMessage(error, ru.errors.unknown));
    },
  });

  const validate = (): boolean => {
    if (!title.trim() || !message.trim()) {
      setFormError(ru.pages.notifications.validationTitle);
      return false;
    }
    setFormError(null);
    return true;
  };

  const submit = () => {
    if (!validate()) return;
    setConfirmOpen(true);
  };

  const send = () => {
    const payload: BroadcastRequest = {
      type: broadcastType,
      title: title.trim(),
      message: message.trim(),
      role: audience === 'role' ? audienceRole : null,
      userIds: null,
    };
    broadcastMutation.mutate(payload);
  };

  const columns: Column<NotificationDto>[] = [
    {
      key: 'type',
      header: ru.pages.notifications.columnType,
      sortValue: (item) => item.type,
      render: (item) => <Badge tone="info">{ru.statuses.notification[item.type]}</Badge>,
    },
    {
      key: 'title',
      header: ru.pages.notifications.columnTitle,
      sortValue: (item) => item.title,
      render: (item) => (
        <div style={{ maxWidth: 460 }}>
          <div className="table__cell-main">{item.title}</div>
          <div className="table__cell-sub">{item.message}</div>
        </div>
      ),
    },
    {
      key: 'recipient',
      header: ru.pages.notifications.columnRecipient,
      sortValue: (item) => item.userName ?? '',
      render: (item) => item.userName ?? ru.pages.notifications.allRecipients,
    },
    {
      key: 'created',
      header: ru.pages.notifications.columnCreated,
      sortValue: (item) => item.createdAt,
      render: (item) => formatDateTime(item.createdAt),
    },
    {
      key: 'read',
      header: ru.pages.notifications.columnRead,
      sortValue: (item) => (item.isRead ? 1 : 0),
      render: (item) => (
        <Badge tone={item.isRead ? 'success' : 'warning'}>
          {item.isRead ? ru.pages.notifications.read : ru.pages.notifications.unread}
        </Badge>
      ),
    },
  ];

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.notifications.title}
        subtitle={ru.pages.notifications.subtitle}
        actions={
          <Button
            variant="secondary"
            icon={<RefreshCw size={16} />}
            onClick={() => (tab === 'journal' ? void journalQuery.refetch() : undefined)}
            loading={tab === 'journal' && journalQuery.isFetching}
          >
            {ru.common.refresh}
          </Button>
        }
      />

      <Tabs
        label={ru.pages.notifications.title}
        value={tab}
        onChange={(value) => setTab(value as TabId)}
        items={[
          { id: 'journal', label: ru.pages.notifications.tabJournal },
          { id: 'broadcast', label: ru.pages.notifications.tabBroadcast },
        ]}
      />

      {tab === 'journal' ? (
        <>
          <div className="filters">
            <div className="field filters__field filters__field--wide">
              <label className="field__label" htmlFor="notifications-search">
                {ru.common.search}
              </label>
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
                  id="notifications-search"
                  className="input"
                  style={{ paddingLeft: 38 }}
                  value={searchInput}
                  onChange={(event) => {
                    setSearchInput(event.target.value);
                    setPage(1);
                  }}
                  placeholder={ru.pages.notifications.searchPlaceholder}
                />
              </div>
            </div>
            <SelectField
              className="filters__field"
              label={ru.pages.notifications.filterType}
              value={typeFilter}
              onChange={(event) => {
                setTypeFilter(event.target.value as NotificationType | '');
                setPage(1);
              }}
              options={NOTIFICATION_TYPES.map((value) => ({
                value,
                label: ru.statuses.notification[value],
              }))}
              placeholder={ru.common.all}
            />
            <div className="filters__actions">
              <Button
                variant="ghost"
                onClick={() => {
                  setSearchInput('');
                  setTypeFilter('');
                  setPage(1);
                }}
                disabled={!searchInput && !typeFilter}
              >
                {ru.common.resetFilters}
              </Button>
            </div>
          </div>

          <Card>
            <CardHeader
              title={ru.pages.notifications.tabJournal}
              subtitle={journalQuery.data ? `${ru.common.total}: ${journalQuery.data.totalCount}` : ru.common.loading}
            />
            <CardBody flush>
              {journalQuery.isLoading ? (
                <TableSkeleton rows={7} columns={5} />
              ) : journalQuery.error ? (
                <ErrorState
                  error={journalQuery.error}
                  title={ru.pages.notifications.loadError}
                  onRetry={() => journalQuery.refetch()}
                />
              ) : journalQuery.data && journalQuery.data.items.length === 0 ? (
                <EmptyState
                  icon={<BellRing size={24} />}
                  title={ru.pages.notifications.journalEmpty}
                  text={ru.common.emptyText}
                />
              ) : journalQuery.data ? (
                <>
                  <DataTable
                    columns={columns}
                    rows={journalQuery.data.items}
                    rowKey={(item) => item.id}
                    caption={ru.pages.notifications.tabJournal}
                  />
                  <Pagination
                    page={journalQuery.data.page}
                    pageSize={journalQuery.data.pageSize}
                    totalCount={journalQuery.data.totalCount}
                    totalPages={journalQuery.data.totalPages}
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
      ) : (
        <Card>
          <CardHeader
            title={ru.pages.notifications.broadcastTitle}
            subtitle={ru.pages.notifications.broadcastHint}
          />
          <CardBody>
            <div className="form-grid">
              <SelectField
                label={ru.pages.notifications.audienceLabel}
                value={audience}
                onChange={(event) => setAudience(event.target.value as 'all' | 'role')}
                options={[
                  { value: 'all', label: ru.pages.notifications.audienceAll },
                  { value: 'role', label: ru.pages.notifications.audienceRole },
                ]}
              />
              {audience === 'role' ? (
                <SelectField
                  label={ru.pages.notifications.roleLabel}
                  value={audienceRole}
                  onChange={(event) => setAudienceRole(event.target.value as Role)}
                  options={ROLES.map((role) => ({ value: role, label: ru.statuses.role[role] }))}
                />
              ) : null}
              <SelectField
                className="form-grid--full"
                label={ru.pages.notifications.typeLabel}
                value={broadcastType}
                onChange={(event) => setBroadcastType(event.target.value as NotificationType)}
                options={NOTIFICATION_TYPES.map((value) => ({
                  value,
                  label: ru.statuses.notification[value],
                }))}
              />
              <TextField
                className="form-grid--full"
                label={ru.pages.notifications.titleLabel}
                placeholder={ru.pages.notifications.titlePlaceholder}
                value={title}
                onChange={(event) => setTitle(event.target.value)}
                required
              />
              <TextAreaField
                className="form-grid--full"
                label={ru.pages.notifications.messageLabel}
                placeholder={ru.pages.notifications.messagePlaceholder}
                value={message}
                onChange={(event) => setMessage(event.target.value)}
                required
              />
            </div>
            {formError ? (
              <div className="alert alert--danger" style={{ marginTop: 16 }}>
                {formError}
              </div>
            ) : null}
            <div className="form-actions" style={{ marginTop: 20 }}>
              <Button variant="primary" icon={<Send size={16} />} onClick={submit} loading={broadcastMutation.isPending}>
                {ru.pages.notifications.send}
              </Button>
            </div>
          </CardBody>
        </Card>
      )}

      <ConfirmDialog
        open={confirmOpen}
        title={ru.pages.notifications.sendConfirmTitle}
        description={ru.pages.notifications.sendConfirmText}
        confirmLabel={ru.pages.notifications.send}
        tone="primary"
        loading={broadcastMutation.isPending}
        onConfirm={send}
        onClose={() => setConfirmOpen(false)}
      />
    </div>
  );
}
