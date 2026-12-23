import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Flag, RefreshCw, Search, ShieldCheck } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi } from '@/api/endpoints';
import type {
  ComplaintCategory,
  ComplaintResolution,
  ComplaintStatus,
  ResolveComplaintRequest,
} from '@/api/types';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { SelectField, TextAreaField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { useToast } from '@/components/ui/Toast';
import { ru } from '@/i18n';
import { useDebouncedValue, usePageTitle, usePersistentState } from '@/hooks/useUi';
import { formatDate, formatDateTime } from '@/lib/format';
import { complaintStatusTone } from '@/lib/status';

const COMPLAINT_STATUSES: ComplaintStatus[] = ['New', 'InReview', 'Resolved', 'Rejected'];
const COMPLAINT_CATEGORIES: ComplaintCategory[] = [
  'NoShow',
  'Insult',
  'AggressiveBehavior',
  'Fraud',
  'InappropriateContent',
  'Other',
];
const DECISION_STATUSES: Array<Exclude<ComplaintStatus, 'New'>> = ['InReview', 'Resolved', 'Rejected'];
const RESOLUTIONS: ComplaintResolution[] = [
  'Warning',
  'Restriction',
  'TemporaryBlock',
  'PermanentBlock',
  'GameCancelled',
  'None',
];

export function ComplaintsPage() {
  usePageTitle(ru.pages.complaints.title);
  const toast = useToast();
  const queryClient = useQueryClient();

  const [searchInput, setSearchInput] = usePersistentState('admin.complaints.search', '');
  const debouncedSearch = useDebouncedValue(searchInput, 350);
  const [status, setStatus] = usePersistentState<ComplaintStatus | ''>('admin.complaints.status', 'New');
  const [category, setCategory] = usePersistentState<ComplaintCategory | ''>('admin.complaints.category', '');
  const [page, setPage] = usePersistentState('admin.complaints.page', 1);
  const [pageSize, setPageSize] = usePersistentState('admin.complaints.pageSize', 20);
  const [selectedId, setSelectedId] = useState<string | null>(null);

  const [decisionStatus, setDecisionStatus] = useState<Exclude<ComplaintStatus, 'New'>>('Resolved');
  const [resolution, setResolution] = useState<ComplaintResolution>('Warning');
  const [note, setNote] = useState('');
  const [decisionError, setDecisionError] = useState<string | null>(null);

  const query = useQuery({
    queryKey: ['admin', 'complaints', { search: debouncedSearch, status, category, page, pageSize }],
    queryFn: () =>
      adminApi.complaints.list({
        search: debouncedSearch,
        status: status || undefined,
        category: category || undefined,
        page,
        pageSize,
      }),
  });

  const detailQuery = useQuery({
    queryKey: ['admin', 'complaints', selectedId],
    queryFn: () => adminApi.complaints.get(selectedId ?? ''),
    enabled: Boolean(selectedId),
  });

  useEffect(() => {
    if (!selectedId && query.data && query.data.items.length > 0) {
      setSelectedId(query.data.items[0].id);
    }
  }, [query.data, selectedId]);

  useEffect(() => {
    const detail = detailQuery.data;
    if (!detail) return;
    setDecisionStatus(detail.status === 'New' || detail.status === 'InReview' ? 'Resolved' : detail.status);
    setResolution(detail.resolution ?? 'Warning');
    setNote(detail.resolutionNote ?? '');
    setDecisionError(null);
  }, [detailQuery.data?.id, detailQuery.data?.updatedAt]);

  const mutation = useMutation({
    mutationFn: (payload: ResolveComplaintRequest) =>
      adminApi.complaints.resolve(selectedId ?? '', payload),
    onSuccess: async () => {
      toast.success(ru.pages.complaints.decisionSaved);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'complaints'] });
    },
    onError: (error) => {
      setDecisionError(getErrorMessage(error, ru.errors.unknown));
    },
  });

  const resetFilters = () => {
    setSearchInput('');
    setStatus('');
    setCategory('');
    setPage(1);
    setSelectedId(null);
  };

  const submitDecision = () => {
    if (!selectedId) return;
    if (!note.trim()) {
      setDecisionError(ru.pages.complaints.resolutionNoteLabel);
      return;
    }
    mutation.mutate({
      status: decisionStatus,
      resolution,
      resolutionNote: note.trim(),
    });
  };

  const selectedComplaint = detailQuery.data;
  const filtersActive = Boolean(searchInput || status || category);

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.complaints.title}
        subtitle={ru.pages.complaints.subtitle}
        actions={
          <Button
            variant="secondary"
            icon={<RefreshCw size={16} />}
            onClick={() => {
              void query.refetch();
              if (selectedId) void detailQuery.refetch();
            }}
            loading={query.isFetching}
          >
            {ru.common.refresh}
          </Button>
        }
      />

      <div className="filters">
        <div className="field filters__field filters__field--wide">
          <label className="field__label" htmlFor="complaints-search">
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
              id="complaints-search"
              className="input"
              style={{ paddingLeft: 38 }}
              value={searchInput}
              onChange={(event) => {
                setSearchInput(event.target.value);
                setPage(1);
              }}
              placeholder={ru.pages.complaints.searchPlaceholder}
            />
          </div>
        </div>
        <SelectField
          className="filters__field"
          label={ru.pages.complaints.filterStatus}
          value={status}
          onChange={(event) => {
            setStatus(event.target.value as ComplaintStatus | '');
            setPage(1);
          }}
          options={COMPLAINT_STATUSES.map((value) => ({ value, label: ru.statuses.complaint[value] }))}
          placeholder={ru.common.all}
        />
        <SelectField
          className="filters__field"
          label={ru.pages.complaints.filterCategory}
          value={category}
          onChange={(event) => {
            setCategory(event.target.value as ComplaintCategory | '');
            setPage(1);
          }}
          options={COMPLAINT_CATEGORIES.map((value) => ({
            value,
            label: ru.statuses.complaintCategory[value],
          }))}
          placeholder={ru.common.all}
        />
        <div className="filters__actions">
          <Button variant="ghost" onClick={resetFilters} disabled={!filtersActive}>
            {ru.common.resetFilters}
          </Button>
        </div>
      </div>

      <div className="complaint-queue">
        <Card>
          <CardHeader
            title={ru.pages.complaints.queueTitle}
            subtitle={query.data ? `${ru.common.total}: ${query.data.totalCount}` : ru.common.loading}
          />
          <CardBody flush>
            {query.isLoading ? (
              <div className="stack stack--sm" style={{ padding: 20 }}>
                {Array.from({ length: 5 }, (_, index) => (
                  <span key={index} className="skeleton skeleton--text" style={{ height: 54, width: '100%' }} />
                ))}
              </div>
            ) : query.error ? (
              <ErrorState error={query.error} onRetry={() => query.refetch()} />
            ) : query.data && query.data.items.length === 0 ? (
              <EmptyState
                icon={<Flag size={24} />}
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
                <div className="complaint-list">
                  {query.data.items.map((complaint) => (
                    <button
                      key={complaint.id}
                      type="button"
                      className={`complaint-list__item${
                        complaint.id === selectedId ? ' complaint-list__item--active' : ''
                      }`}
                      onClick={() => setSelectedId(complaint.id)}
                      aria-pressed={complaint.id === selectedId}
                    >
                      <div className="complaint-list__head">
                        <span className="complaint-list__title">
                          {ru.statuses.complaintCategory[complaint.category]}
                        </span>
                        <Badge tone={complaintStatusTone(complaint.status)} dot>
                          {ru.statuses.complaint[complaint.status]}
                        </Badge>
                      </div>
                      <div className="complaint-list__text">{complaint.description}</div>
                      <div className="complaint-list__meta">
                        <span>{formatDate(complaint.createdAt)}</span>
                        <span>
                          {complaint.targetType === 'Game'
                            ? complaint.targetGameName
                            : complaint.targetUserName}
                        </span>
                        <span>
                          {ru.pages.complaints.reporterTitle}: {complaint.reporterUserName}
                        </span>
                      </div>
                    </button>
                  ))}
                </div>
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

        <Card>
          <CardHeader title={ru.pages.complaints.decisionTitle} subtitle={ru.pages.complaints.decisionText} />
          <CardBody>
            {!selectedId ? (
              <EmptyState
                icon={<ShieldCheck size={24} />}
                title={ru.pages.complaints.selectComplaint}
                text=""
              />
            ) : detailQuery.isLoading ? (
              <p className="text-sm muted">{ru.common.loading}</p>
            ) : detailQuery.error ? (
              <ErrorState error={detailQuery.error} onRetry={() => detailQuery.refetch()} compact />
            ) : selectedComplaint ? (
              <div className="stack">
                <div className="row row--between">
                  <strong style={{ fontSize: 15 }}>
                    {ru.statuses.complaintCategory[selectedComplaint.category]}
                  </strong>
                  <Badge tone={complaintStatusTone(selectedComplaint.status)} dot>
                    {ru.statuses.complaint[selectedComplaint.status]}
                  </Badge>
                </div>

                <div className="alert alert--info">
                  <Flag size={18} className="alert__icon" aria-hidden="true" />
                  <span>{selectedComplaint.description}</span>
                </div>

                <div className="info-list">
                  <div className="info-row">
                    <span className="info-row__label">{ru.pages.complaints.targetTitle}</span>
                    <span className="info-row__value">
                      {selectedComplaint.targetType === 'Game'
                        ? selectedComplaint.targetGameName
                        : selectedComplaint.targetUserName}
                      <span className="text-sm muted">
                        {' '}
                        · {selectedComplaint.targetType === 'Game' ? ru.common.game : ru.common.user}
                      </span>
                    </span>
                  </div>
                  <div className="info-row">
                    <span className="info-row__label">{ru.pages.complaints.reporterTitle}</span>
                    <span className="info-row__value">{selectedComplaint.reporterUserName}</span>
                  </div>
                  <div className="info-row">
                    <span className="info-row__label">{ru.common.createdAt}</span>
                    <span className="info-row__value">{formatDateTime(selectedComplaint.createdAt)}</span>
                  </div>
                  {selectedComplaint.resolution ? (
                    <div className="info-row">
                      <span className="info-row__label">{ru.pages.complaints.resolutionLabel}</span>
                      <span className="info-row__value">
                        {ru.statuses.resolution[selectedComplaint.resolution]}
                      </span>
                    </div>
                  ) : null}
                </div>

                {selectedComplaint.status === 'Resolved' || selectedComplaint.status === 'Rejected' ? (
                  <div className="alert alert--success">
                    <ShieldCheck size={18} className="alert__icon" aria-hidden="true" />
                    <span>
                      <strong>{ru.pages.complaints.resolvedInfo}.</strong>{' '}
                      {ru.pages.complaints.resolvedBy}: {selectedComplaint.moderatorName ?? '—'}
                      {selectedComplaint.resolvedAt
                        ? ` · ${ru.pages.complaints.resolvedAt}: ${formatDateTime(selectedComplaint.resolvedAt)}`
                        : ''}
                    </span>
                  </div>
                ) : null}

                {decisionError ? <div className="alert alert--danger">{decisionError}</div> : null}

                <SelectField
                  label={ru.pages.complaints.statusLabel}
                  value={decisionStatus}
                  onChange={(event) =>
                    setDecisionStatus(event.target.value as Exclude<ComplaintStatus, 'New'>)
                  }
                  options={DECISION_STATUSES.map((value) => ({
                    value,
                    label: ru.statuses.complaint[value],
                  }))}
                />
                <SelectField
                  label={ru.pages.complaints.resolutionLabel}
                  value={resolution}
                  onChange={(event) => setResolution(event.target.value as ComplaintResolution)}
                  options={RESOLUTIONS.map((value) => ({
                    value,
                    label: ru.statuses.resolution[value],
                  }))}
                />
                <TextAreaField
                  label={ru.pages.complaints.resolutionNoteLabel}
                  placeholder={ru.pages.complaints.resolutionNotePlaceholder}
                  value={note}
                  onChange={(event) => setNote(event.target.value)}
                  required
                />
                <div className="form-actions">
                  <Button
                    variant="primary"
                    onClick={submitDecision}
                    loading={mutation.isPending}
                    icon={<ShieldCheck size={16} />}
                  >
                    {ru.pages.complaints.submitDecision}
                  </Button>
                </div>
              </div>
            ) : null}
          </CardBody>
        </Card>
      </div>
    </div>
  );
}
