import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CalendarClock, Pause, Play, RefreshCw, Search, Trash2 } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi, referenceApi } from '@/api/endpoints';
import type { GameTemplateDto, TemplateStatus } from '@/api/types';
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
import { formatDateTime } from '@/lib/format';
import { templateStatusTone } from '@/lib/status';
import type { SortState } from '@/lib/table';

const TEMPLATE_STATUSES: TemplateStatus[] = ['Active', 'Paused', 'Archived'];

function scheduleLabel(template: GameTemplateDto): string {
  const time = template.startTimeLocal.slice(0, 5);
  if (template.recurrence === 'Daily') return `${ru.statuses.recurrence.Daily} · ${time}`;
  if (template.recurrence === 'Weekly') {
    const days = template.daysOfWeek.map((day) => ru.statuses.weekdays[day] ?? '').filter(Boolean);
    return `${ru.statuses.recurrence.Weekly} · ${days.join(', ') || '—'} · ${time}`;
  }
  const days = template.daysOfWeek.map((day) => ru.statuses.weekdays[day] ?? '').filter(Boolean);
  return `${days.join(', ') || ru.statuses.recurrence.SelectedDays} · ${time}`;
}

export function TemplatesPage() {
  usePageTitle(ru.pages.templates.title);
  const toast = useToast();
  const queryClient = useQueryClient();

  const [searchInput, setSearchInput] = usePersistentState('admin.templates.search', '');
  const debouncedSearch = useDebouncedValue(searchInput, 350);
  const [status, setStatus] = usePersistentState<TemplateStatus | ''>('admin.templates.status', '');
  const [sportId, setSportId] = usePersistentState('admin.templates.sportId', '');
  const [page, setPage] = usePersistentState('admin.templates.page', 1);
  const [pageSize, setPageSize] = usePersistentState('admin.templates.pageSize', 20);
  const [sort, setSort] = usePersistentState<SortState | null>('admin.templates.sort', {
    key: 'next',
    direction: 'asc',
  });

  const [pauseTarget, setPauseTarget] = useState<GameTemplateDto | null>(null);
  const [removeTarget, setRemoveTarget] = useState<GameTemplateDto | null>(null);

  const sportsQuery = useQuery({ queryKey: ['reference', 'sports'], queryFn: referenceApi.sports });

  const query = useQuery({
    queryKey: ['admin', 'templates', { search: debouncedSearch, status, sportId, page, pageSize }],
    queryFn: () =>
      adminApi.templates.list({
        search: debouncedSearch,
        status: status || undefined,
        sportId: sportId || undefined,
        page,
        pageSize,
      }),
  });

  const pauseMutation = useMutation({
    mutationFn: (target: GameTemplateDto) =>
      adminApi.templates.pause(target.id, target.status !== 'Paused'),
    onSuccess: async (result) => {
      toast.success(result.status === 'Paused' ? ru.pages.templates.pauseDone : ru.pages.templates.resumeDone);
      setPauseTarget(null);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'templates'] });
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const removeMutation = useMutation({
    mutationFn: (id: string) => adminApi.templates.remove(id),
    onSuccess: async () => {
      toast.success(ru.pages.templates.removeDone);
      setRemoveTarget(null);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'templates'] });
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const resetFilters = () => {
    setSearchInput('');
    setStatus('');
    setSportId('');
    setPage(1);
  };

  const filtersActive = Boolean(searchInput || status || sportId);

  const columns: Column<GameTemplateDto>[] = [
    {
      key: 'template',
      header: ru.pages.templates.columnTemplate,
      sortValue: (template) => template.name,
      render: (template) => (
        <div>
          <div className="table__cell-main">{template.name}</div>
          <div className="table__cell-sub">
            {template.sportName ?? template.sportId}
            {template.levelName ? ` · ${template.levelName}` : ''}
          </div>
        </div>
      ),
    },
    {
      key: 'schedule',
      header: ru.pages.templates.columnSchedule,
      sortValue: (template) => template.startTimeLocal,
      render: (template) => (
        <div className="schedule-list">
          <span className="table__cell-main">{scheduleLabel(template)}</span>
          <span className="schedule-list__days">
            {template.daysOfWeek.map((day) => (
              <span key={day} className="weekday weekday--active">
                {ru.statuses.weekdays[day]}
              </span>
            ))}
          </span>
        </div>
      ),
    },
    {
      key: 'venue',
      header: ru.pages.templates.columnVenue,
      sortValue: (template) => template.venueName ?? '',
      render: (template) => (
        <div>
          <div>{template.venueName ?? ru.common.notSpecified}</div>
          <div className="table__cell-sub">{template.timeZoneId}</div>
        </div>
      ),
    },
    {
      key: 'organizer',
      header: ru.pages.templates.columnOrganizer,
      sortValue: (template) => template.organizerName ?? '',
      render: (template) => template.organizerName ?? ru.common.notSpecified,
    },
    {
      key: 'generated',
      header: ru.pages.templates.columnGenerated,
      sortValue: (template) => template.generatedCount,
      align: 'right',
      render: (template) => template.generatedCount,
    },
    {
      key: 'next',
      header: ru.pages.templates.columnNext,
      sortValue: (template) => template.nextOccurrenceUtc ?? '',
      render: (template) =>
        template.nextOccurrenceUtc ? (
          formatDateTime(template.nextOccurrenceUtc, template.timeZoneId)
        ) : (
          <span className="muted">{ru.pages.templates.nextNone}</span>
        ),
    },
    {
      key: 'status',
      header: ru.pages.templates.columnStatus,
      sortValue: (template) => template.status,
      render: (template) => (
        <Badge tone={templateStatusTone(template.status)} dot>
          {ru.statuses.template[template.status]}
        </Badge>
      ),
    },
    {
      key: 'actions',
      header: '',
      align: 'right',
      render: (template) => (
        <div className="row" style={{ justifyContent: 'flex-end', gap: 6, flexWrap: 'nowrap' }}>
          <Button
            size="sm"
            variant="secondary"
            icon={template.status === 'Paused' ? <Play size={14} /> : <Pause size={14} />}
            onClick={() => setPauseTarget(template)}
            aria-label={template.status === 'Paused' ? ru.pages.templates.resume : ru.pages.templates.pause}
          >
            {template.status === 'Paused' ? ru.pages.templates.resume : ru.pages.templates.pause}
          </Button>
          <Button
            size="sm"
            variant="ghost"
            icon={<Trash2 size={14} />}
            onClick={() => setRemoveTarget(template)}
            aria-label={ru.pages.templates.remove}
          >
            {ru.common.delete}
          </Button>
        </div>
      ),
    },
  ];

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.templates.title}
        subtitle={ru.pages.templates.subtitle}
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
          <label className="field__label" htmlFor="templates-search">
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
              id="templates-search"
              className="input"
              style={{ paddingLeft: 38 }}
              value={searchInput}
              onChange={(event) => {
                setSearchInput(event.target.value);
                setPage(1);
              }}
              placeholder={ru.pages.templates.searchPlaceholder}
            />
          </div>
        </div>
        <SelectField
          className="filters__field"
          label={ru.pages.templates.filterStatus}
          value={status}
          onChange={(event) => {
            setStatus(event.target.value as TemplateStatus | '');
            setPage(1);
          }}
          options={TEMPLATE_STATUSES.map((value) => ({ value, label: ru.statuses.template[value] }))}
          placeholder={ru.common.all}
        />
        <SelectField
          className="filters__field"
          label={ru.pages.templates.filterSport}
          value={sportId}
          onChange={(event) => {
            setSportId(event.target.value);
            setPage(1);
          }}
          options={(sportsQuery.data ?? []).map((sport) => ({ value: sport.id, label: sport.name }))}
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
          title={ru.pages.templates.title}
          subtitle={query.data ? `${ru.common.total}: ${query.data.totalCount}` : ru.common.loading}
        />
        <CardBody flush>
          {query.isLoading ? (
            <TableSkeleton rows={7} columns={7} />
          ) : query.error ? (
            <ErrorState error={query.error} onRetry={() => query.refetch()} />
          ) : query.data && query.data.items.length === 0 ? (
            <EmptyState
              icon={<CalendarClock size={24} />}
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
                rowKey={(template) => template.id}
                sort={sort}
                onSortChange={setSort}
                caption={ru.pages.templates.title}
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
        open={Boolean(pauseTarget)}
        title={pauseTarget?.status === 'Paused' ? ru.pages.templates.resumeTitle : ru.pages.templates.pauseTitle}
        description={
          pauseTarget?.status === 'Paused' ? ru.pages.templates.resumeText : ru.pages.templates.pauseText
        }
        confirmLabel={
          pauseTarget?.status === 'Paused' ? ru.pages.templates.resume : ru.pages.templates.pause
        }
        tone="primary"
        loading={pauseMutation.isPending}
        onConfirm={() => pauseTarget && pauseMutation.mutate(pauseTarget)}
        onClose={() => setPauseTarget(null)}
      />

      <ConfirmDialog
        open={Boolean(removeTarget)}
        title={ru.pages.templates.removeTitle}
        description={ru.pages.templates.removeText}
        confirmLabel={ru.common.delete}
        loading={removeMutation.isPending}
        onConfirm={() => removeTarget && removeMutation.mutate(removeTarget.id)}
        onClose={() => setRemoveTarget(null)}
      />
    </div>
  );
}
