import { useQuery } from '@tanstack/react-query';
import { RefreshCw, ScrollText, Search } from 'lucide-react';
import { adminApi } from '@/api/endpoints';
import type { AuditLogDto } from '@/api/types';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { DataTable, type Column } from '@/components/ui/DataTable';
import { SelectField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { TableSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { ru } from '@/i18n';
import { useDebouncedValue, usePageTitle, usePersistentState } from '@/hooks/useUi';
import { formatDateTime } from '@/lib/format';

const ACTIONS = [
  'users.status.updated',
  'users.roles.updated',
  'games.cancelled',
  'complaints.resolved',
  'plans.created',
  'plans.updated',
  'plans.deleted',
  'plans.entitlements.updated',
  'settings.updated',
  'templates.paused',
  'templates.resumed',
  'templates.deleted',
  'sports.created',
  'sports.updated',
  'sports.deleted',
  'sportLevels.created',
  'sportLevels.updated',
  'sportLevels.deleted',
  'cities.created',
  'cities.updated',
  'cities.deleted',
  'venues.created',
  'venues.updated',
  'venues.deleted',
  'blacklist.removed',
  'notifications.broadcast',
];

const ENTITY_TYPES = [
  'User',
  'Game',
  'Complaint',
  'SubscriptionPlan',
  'SystemSetting',
  'GameTemplate',
  'Sport',
  'SportLevel',
  'City',
  'Venue',
  'Notification',
  'BlacklistEntry',
];

const ENTITY_LABELS: Record<string, string> = {
  User: ru.pages.audit.entityUser,
  Game: ru.pages.audit.entityGame,
  Complaint: ru.pages.audit.entityComplaint,
  SubscriptionPlan: ru.pages.audit.entityPlan,
  SystemSetting: ru.pages.audit.entitySetting,
  GameTemplate: ru.pages.audit.entityTemplate,
  Sport: ru.pages.audit.entitySport,
  SportLevel: ru.pages.audit.entitySport,
  City: ru.pages.audit.entityCity,
  Venue: ru.pages.audit.entityVenue,
  Notification: ru.pages.audit.entityNotification,
  BlacklistEntry: ru.pages.audit.entityUser,
};

export function AuditPage() {
  usePageTitle(ru.pages.audit.title);

  const [searchInput, setSearchInput] = usePersistentState('admin.audit.search', '');
  const debouncedSearch = useDebouncedValue(searchInput, 350);
  const [action, setAction] = usePersistentState('admin.audit.action', '');
  const [entityType, setEntityType] = usePersistentState('admin.audit.entityType', '');
  const [page, setPage] = usePersistentState('admin.audit.page', 1);
  const [pageSize, setPageSize] = usePersistentState('admin.audit.pageSize', 20);

  const query = useQuery({
    queryKey: ['admin', 'audit', { search: debouncedSearch, action, entityType, page, pageSize }],
    queryFn: () =>
      adminApi.audit.list({
        search: debouncedSearch,
        action: action || undefined,
        entityType: entityType || undefined,
        page,
        pageSize,
      }),
  });

  const resetFilters = () => {
    setSearchInput('');
    setAction('');
    setEntityType('');
    setPage(1);
  };

  const filtersActive = Boolean(searchInput || action || entityType);

  const columns: Column<AuditLogDto>[] = [
    {
      key: 'created',
      header: ru.pages.audit.columnDate,
      sortValue: (entry) => entry.createdAt,
      render: (entry) => <span className="text-sm">{formatDateTime(entry.createdAt)}</span>,
    },
    {
      key: 'actor',
      header: ru.pages.audit.columnActor,
      sortValue: (entry) => entry.actorEmail ?? '',
      render: (entry) => (
        <div>
          <div className="table__cell-main">{entry.actorEmail ?? ru.common.notSpecified}</div>
          <div className="table__cell-sub mono">{entry.actorUserId ?? ''}</div>
        </div>
      ),
    },
    {
      key: 'action',
      header: ru.pages.audit.columnAction,
      sortValue: (entry) => entry.action,
      render: (entry) => (
        <Badge tone="info" outline>
          <span className="mono">{entry.action}</span>
        </Badge>
      ),
    },
    {
      key: 'entity',
      header: ru.pages.audit.columnEntity,
      sortValue: (entry) => entry.entityType,
      render: (entry) => (
        <div>
          <div>{ENTITY_LABELS[entry.entityType] ?? entry.entityType}</div>
          <div className="table__cell-sub mono">{entry.entityId ?? '—'}</div>
        </div>
      ),
    },
    {
      key: 'details',
      header: ru.pages.audit.columnDetails,
      render: (entry) => (
        <span style={{ maxWidth: 420, display: 'inline-block' }}>{entry.details ?? '—'}</span>
      ),
    },
    {
      key: 'ip',
      header: ru.pages.audit.columnIp,
      render: (entry) => <span className="mono text-sm">{entry.ipAddress ?? '—'}</span>,
    },
  ];

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.audit.title}
        subtitle={ru.pages.audit.subtitle}
        actions={
          <Button
            variant="secondary"
            icon={<RefreshCw size={16} />}
            onClick={() => query.refetch()}
            loading={query.isFetching}
          >
            {ru.common.refresh}
          </Button>
        }
      />

      <div className="filters">
        <div className="field filters__field filters__field--wide">
          <label className="field__label" htmlFor="audit-search">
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
              id="audit-search"
              className="input"
              style={{ paddingLeft: 38 }}
              value={searchInput}
              onChange={(event) => {
                setSearchInput(event.target.value);
                setPage(1);
              }}
              placeholder={ru.pages.audit.searchPlaceholder}
            />
          </div>
        </div>
        <SelectField
          className="filters__field"
          label={ru.pages.audit.filterAction}
          value={action}
          onChange={(event) => {
            setAction(event.target.value);
            setPage(1);
          }}
          options={ACTIONS.map((value) => ({ value, label: value }))}
          placeholder={ru.pages.audit.actionAll}
        />
        <SelectField
          className="filters__field"
          label={ru.pages.audit.filterEntity}
          value={entityType}
          onChange={(event) => {
            setEntityType(event.target.value);
            setPage(1);
          }}
          options={ENTITY_TYPES.map((value) => ({ value, label: ENTITY_LABELS[value] ?? value }))}
          placeholder={ru.pages.audit.entityAll}
        />
        <div className="filters__actions">
          <Button variant="ghost" onClick={resetFilters} disabled={!filtersActive}>
            {ru.common.resetFilters}
          </Button>
        </div>
      </div>

      <Card>
        <CardHeader
          title={ru.pages.audit.title}
          subtitle={query.data ? `${ru.common.total}: ${query.data.totalCount}` : ru.common.loading}
        />
        <CardBody flush>
          {query.isLoading ? (
            <TableSkeleton rows={8} columns={6} />
          ) : query.error ? (
            <ErrorState
              error={query.error}
              title={ru.pages.audit.loadError}
              onRetry={() => query.refetch()}
            />
          ) : query.data && query.data.items.length === 0 ? (
            <EmptyState
              icon={<ScrollText size={24} />}
              title={filtersActive ? ru.common.noResults : ru.pages.audit.empty}
              text={filtersActive ? ru.common.noResultsText : ru.common.emptyText}
              action={
                filtersActive ? (
                  <Button variant="secondary" onClick={resetFilters}>
                    {ru.common.resetFilters}
                  </Button>
                ) : undefined
              }
            />
          ) : query.data ? (
            <>
              <DataTable
                columns={columns}
                rows={query.data.items}
                rowKey={(entry) => entry.id}
                caption={ru.pages.audit.title}
              />
              <Pagination
                page={query.data.page}
                pageSize={query.data.pageSize}
                totalCount={query.data.totalCount}
                totalPages={query.data.totalPages}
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
    </div>
  );
}
