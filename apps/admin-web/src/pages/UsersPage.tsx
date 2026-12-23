import { useEffect, useRef } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { RefreshCw, Search, Users } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi } from '@/api/endpoints';
import type { AccountStatus, Role, UserDto } from '@/api/types';
import { Avatar } from '@/components/ui/Avatar';
import { Badge } from '@/components/ui/Badge';
import { Button, buttonClassName } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { DataTable, type Column } from '@/components/ui/DataTable';
import { SelectField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { TableSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { ru } from '@/i18n';
import { useDebouncedValue, usePageTitle, usePersistentState } from '@/hooks/useUi';
import { formatDate, formatPercent } from '@/lib/format';
import { roleTone, accountStatusTone } from '@/lib/status';
import type { SortState } from '@/lib/table';

const ROLE_OPTIONS = [
  { value: 'Moderator', label: ru.statuses.role.Moderator },
  { value: 'Administrator', label: ru.statuses.role.Administrator },
  { value: 'User', label: ru.statuses.role.User },
];

const STATUS_OPTIONS = [
  { value: 'Active', label: ru.statuses.account.Active },
  { value: 'Suspended', label: ru.statuses.account.Suspended },
  { value: 'Blocked', label: ru.statuses.account.Blocked },
];

export function UsersPage() {
  usePageTitle(ru.pages.users.title);
  const [searchParams] = useSearchParams();
  const initialSearch = searchParams.get('search') ?? '';
  const [searchInput, setSearchInput] = usePersistentState('admin.users.search', initialSearch, {
    preferInitial: Boolean(initialSearch),
  });
  const debouncedSearch = useDebouncedValue(searchInput, 350);
  const [role, setRole] = usePersistentState<Role | ''>('admin.users.role', '');
  const [status, setStatus] = usePersistentState<AccountStatus | ''>('admin.users.status', '');
  const [page, setPage] = usePersistentState('admin.users.page', 1);
  const [pageSize, setPageSize] = usePersistentState('admin.users.pageSize', 20);
  const [sort, setSort] = usePersistentState<SortState | null>('admin.users.sort', {
    key: 'createdAt',
    direction: 'desc',
  });

  // Поиск из topbar приходит как ?search=… — синхронизируем поле, если параметр изменился.
  const searchParam = searchParams.get('search') ?? '';
  const lastParam = useRef(searchParam);
  useEffect(() => {
    if (searchParam !== lastParam.current) {
      lastParam.current = searchParam;
      setSearchInput(searchParam);
      setPage(1);
    }
  }, [searchParam]);

  const query = useQuery({
    queryKey: ['admin', 'users', { search: debouncedSearch, role, status, page, pageSize }],
    queryFn: () =>
      adminApi.users.list({
        search: debouncedSearch,
        role: role || undefined,
        status: status || undefined,
        page,
        pageSize,
      }),
  });

  const resetFilters = () => {
    setSearchInput('');
    setRole('');
    setStatus('');
    setPage(1);
  };

  const filtersActive = Boolean(searchInput || role || status);

  const columns: Column<UserDto>[] = [
    {
      key: 'user',
      header: ru.pages.users.columnUser,
      sortValue: (user) => `${user.lastName} ${user.firstName}`,
      render: (user) => (
        <div className="user-cell">
          <Avatar firstName={user.firstName} lastName={user.lastName} photoUrl={user.photoUrl} />
          <div className="user-cell__text">
            <div className="user-cell__name">
              {user.firstName} {user.lastName}
            </div>
            <div className="user-cell__meta">{user.email}</div>
          </div>
        </div>
      ),
    },
    {
      key: 'roles',
      header: ru.pages.users.columnRoles,
      render: (user) => (
        <div className="row" style={{ gap: 4 }}>
          {user.roles.map((item) => (
            <Badge key={item} tone={roleTone(item)}>
              {ru.statuses.role[item]}
            </Badge>
          ))}
        </div>
      ),
    },
    {
      key: 'status',
      header: ru.pages.users.columnStatus,
      sortValue: (user) => user.accountStatus,
      render: (user) => (
        <Badge tone={accountStatusTone(user.accountStatus)} dot>
          {ru.statuses.account[user.accountStatus]}
        </Badge>
      ),
    },
    {
      key: 'subscription',
      header: ru.pages.users.columnSubscription,
      sortValue: (user) => user.subscription?.planName ?? '',
      render: (user) =>
        user.subscription ? (
          <div className="stack" style={{ gap: 2 }}>
            <span>{user.subscription.planName}</span>
            <span className="text-xs muted">
              {ru.statuses.subscription[user.subscription.status]}
            </span>
          </div>
        ) : (
          <span className="muted">{ru.pages.users.noSubscription}</span>
        ),
    },
    {
      key: 'subscriptionUntil',
      header: ru.pages.users.columnSubscriptionUntil,
      sortValue: (user) => user.subscription?.currentPeriodEnd ?? '',
      render: (user) =>
        user.subscription?.currentPeriodEnd
          ? formatDate(user.subscription.currentPeriodEnd)
          : '—',
    },
    {
      key: 'city',
      header: ru.pages.users.columnCity,
      sortValue: (user) => user.cityName,
      render: (user) => user.cityName ?? ru.common.notSpecified,
    },
    {
      key: 'gamesPlayed',
      header: ru.pages.users.columnGames,
      sortValue: (user) => user.gamesPlayed,
      align: 'right',
      render: (user) => user.gamesPlayed,
    },
    {
      key: 'attendanceRate',
      header: ru.pages.users.columnAttendance,
      sortValue: (user) => user.attendanceRate,
      align: 'right',
      render: (user) => formatPercent(user.attendanceRate),
    },
    {
      key: 'createdAt',
      header: ru.pages.users.columnCreated,
      sortValue: (user) => user.createdAt,
      render: (user) => formatDate(user.createdAt),
    },
    {
      key: 'actions',
      header: '',
      align: 'right',
      render: (user) => (
        <Link
          to={`/admin/users/${user.id}`}
          className={buttonClassName({ size: 'sm', variant: 'secondary' })}
          aria-label={`${ru.pages.users.openCard}: ${user.firstName} ${user.lastName}`}
        >
          {ru.common.showDetails}
        </Link>
      ),
    },
  ];

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.users.title}
        subtitle={ru.pages.users.subtitle}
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
          <label className="field__label" htmlFor="users-search">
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
              id="users-search"
              className="input"
              style={{ paddingLeft: 38 }}
              value={searchInput}
              onChange={(event) => {
                setSearchInput(event.target.value);
                setPage(1);
              }}
              placeholder={ru.pages.users.searchPlaceholder}
            />
          </div>
        </div>
        <SelectField
          className="filters__field"
          label={ru.pages.users.filterRole}
          value={role}
          onChange={(event) => {
            setRole(event.target.value as Role | '');
            setPage(1);
          }}
          options={ROLE_OPTIONS}
          placeholder={ru.common.all}
        />
        <SelectField
          className="filters__field"
          label={ru.pages.users.filterStatus}
          value={status}
          onChange={(event) => {
            setStatus(event.target.value as AccountStatus | '');
            setPage(1);
          }}
          options={STATUS_OPTIONS}
          placeholder={ru.common.all}
        />
        <div className="filters__actions">
          <Button variant="ghost" onClick={resetFilters} disabled={!filtersActive}>
            {ru.common.resetFilters}
          </Button>
        </div>
      </div>

      <Card className="users-card">
        <CardHeader
          title={ru.pages.users.title}
          subtitle={
            query.data ? `${ru.common.total}: ${query.data.totalCount}` : ru.common.loading
          }
        />
        <CardBody flush>
          {query.isLoading ? (
            <TableSkeleton rows={8} columns={7} />
          ) : query.error ? (
            <ErrorState error={query.error} onRetry={() => query.refetch()} />
          ) : query.data && query.data.items.length === 0 ? (
            <EmptyState
              icon={<Users size={24} />}
              title={filtersActive ? ru.common.noResults : ru.common.empty}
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
                rowKey={(user) => user.id}
                sort={sort}
                onSortChange={setSort}
                caption={ru.pages.users.title}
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

      {query.isError ? (
        <p className="text-sm muted">{getErrorMessage(query.error, ru.common.loadError)}</p>
      ) : null}
    </div>
  );
}
