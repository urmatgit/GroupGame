import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Ban, Info, RefreshCw, Search, ShieldOff } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi } from '@/api/endpoints';
import type { BlacklistEntryDto } from '@/api/types';
import { Avatar } from '@/components/ui/Avatar';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { ConfirmDialog } from '@/components/ui/ConfirmDialog';
import { DataTable, type Column } from '@/components/ui/DataTable';
import { SelectField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { TableSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { useToast } from '@/components/ui/Toast';
import { ru } from '@/i18n';
import { useDebouncedValue, usePageTitle, usePersistentState } from '@/hooks/useUi';
import { formatDate } from '@/lib/format';

type StateFilter = '' | 'active' | 'expired';

export function BlacklistPage() {
  usePageTitle(ru.pages.blacklist.title);
  const toast = useToast();
  const queryClient = useQueryClient();

  const [searchInput, setSearchInput] = usePersistentState('admin.blacklist.search', '');
  const debouncedSearch = useDebouncedValue(searchInput, 350);
  const [stateFilter, setStateFilter] = usePersistentState<StateFilter>('admin.blacklist.state', '');
  const [page, setPage] = usePersistentState('admin.blacklist.page', 1);
  const [pageSize, setPageSize] = usePersistentState('admin.blacklist.pageSize', 20);
  const [removeTarget, setRemoveTarget] = useState<BlacklistEntryDto | null>(null);

  const query = useQuery({
    queryKey: ['admin', 'blacklist', { search: debouncedSearch, stateFilter, page, pageSize }],
    queryFn: () =>
      adminApi.blacklist.list({
        search: debouncedSearch,
        active: stateFilter === 'active' ? 'true' : stateFilter === 'expired' ? 'false' : undefined,
        page,
        pageSize,
      }),
  });

  const removeMutation = useMutation({
    mutationFn: (id: string) => adminApi.blacklist.remove(id),
    onSuccess: async () => {
      toast.success(ru.pages.blacklist.removeDone);
      setRemoveTarget(null);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'blacklist'] });
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const resetFilters = () => {
    setSearchInput('');
    setStateFilter('');
    setPage(1);
  };

  const filtersActive = Boolean(searchInput || stateFilter);

  const columns: Column<BlacklistEntryDto>[] = [
    {
      key: 'user',
      header: ru.pages.blacklist.columnUser,
      sortValue: (entry) => entry.blockedUserName,
      render: (entry) => (
        <div className="user-cell">
          <Avatar
            firstName={entry.blockedUserName.split(' ')[0]}
            lastName={entry.blockedUserName.split(' ')[1]}
            size="sm"
          />
          <div className="user-cell__text">
            <div className="user-cell__name">{entry.blockedUserName}</div>
            <div className="user-cell__meta">{entry.blockedUserEmail}</div>
          </div>
        </div>
      ),
    },
    {
      key: 'reason',
      header: ru.pages.blacklist.columnReason,
      render: (entry) => <span style={{ maxWidth: 340, display: 'inline-block' }}>{entry.reason ?? '—'}</span>,
    },
    {
      key: 'organizer',
      header: ru.pages.blacklist.columnOrganizer,
      sortValue: (entry) => entry.organizerName ?? '',
      render: (entry) => entry.organizerName ?? ru.common.notSpecified,
    },
    {
      key: 'created',
      header: ru.pages.blacklist.columnCreated,
      sortValue: (entry) => entry.createdAt,
      render: (entry) => formatDate(entry.createdAt),
    },
    {
      key: 'until',
      header: ru.pages.blacklist.columnUntil,
      sortValue: (entry) => entry.endsAt ?? '',
      render: (entry) =>
        entry.endsAt ? formatDate(entry.endsAt) : <span className="muted">{ru.pages.blacklist.permanent}</span>,
    },
    {
      key: 'status',
      header: ru.pages.blacklist.columnStatus,
      sortValue: (entry) => (entry.isActive ? 1 : 0),
      render: (entry) => (
        <Badge tone={entry.isActive ? 'danger' : 'neutral'} dot>
          {entry.isActive ? ru.common.active : ru.common.inactive}
        </Badge>
      ),
    },
    {
      key: 'actions',
      header: '',
      align: 'right',
      render: (entry) =>
        entry.isActive ? (
          <Button
            size="sm"
            variant="danger-soft"
            icon={<ShieldOff size={14} />}
            onClick={() => setRemoveTarget(entry)}
          >
            {ru.pages.blacklist.remove}
          </Button>
        ) : (
          <span className="muted text-sm">—</span>
        ),
    },
  ];

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.blacklist.title}
        subtitle={ru.pages.blacklist.subtitle}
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

      <div className="alert alert--info">
        <Info size={18} className="alert__icon" aria-hidden="true" />
        <div>
          <strong>{ru.pages.blacklist.infoTitle}.</strong> {ru.pages.blacklist.infoText}
        </div>
      </div>

      <div className="filters">
        <div className="field filters__field filters__field--wide">
          <label className="field__label" htmlFor="blacklist-search">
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
              id="blacklist-search"
              className="input"
              style={{ paddingLeft: 38 }}
              value={searchInput}
              onChange={(event) => {
                setSearchInput(event.target.value);
                setPage(1);
              }}
              placeholder={ru.pages.blacklist.searchPlaceholder}
            />
          </div>
        </div>
        <SelectField
          className="filters__field"
          label={ru.pages.blacklist.filterState}
          value={stateFilter}
          onChange={(event) => {
            setStateFilter(event.target.value as StateFilter);
            setPage(1);
          }}
          options={[
            { value: 'active', label: ru.pages.blacklist.stateActive },
            { value: 'expired', label: ru.pages.blacklist.stateExpired },
          ]}
          placeholder={ru.common.all}
        />
        <div className="filters__actions">
          <Button variant="ghost" onClick={resetFilters} disabled={!filtersActive}>
            {ru.common.resetFilters}
          </Button>
        </div>
      </div>

      <Card>
        <CardHeader
          title={ru.pages.blacklist.title}
          subtitle={query.data ? `${ru.common.total}: ${query.data.totalCount}` : ru.common.loading}
        />
        <CardBody flush>
          {query.isLoading ? (
            <TableSkeleton rows={6} columns={6} />
          ) : query.error ? (
            <ErrorState error={query.error} onRetry={() => query.refetch()} />
          ) : query.data && query.data.items.length === 0 ? (
            <EmptyState
              icon={<Ban size={24} />}
              title={filtersActive ? ru.common.noResults : ru.pages.blacklist.noEntries}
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
                caption={ru.pages.blacklist.title}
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

      <ConfirmDialog
        open={Boolean(removeTarget)}
        title={ru.pages.blacklist.removeTitle}
        description={`${ru.pages.blacklist.removeText} (${removeTarget?.blockedUserName ?? ''})`}
        confirmLabel={ru.pages.blacklist.remove}
        loading={removeMutation.isPending}
        onConfirm={() => removeTarget && removeMutation.mutate(removeTarget.id)}
        onClose={() => setRemoveTarget(null)}
      />
    </div>
  );
}
