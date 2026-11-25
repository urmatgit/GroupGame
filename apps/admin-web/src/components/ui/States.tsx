import type { ReactNode } from 'react';
import { AlertCircle, Inbox, RefreshCw } from 'lucide-react';
import { getErrorMessage, isApiError } from '@/api/errors';
import { ru } from '@/i18n';
import { Button } from './Button';
import { cx } from './Card';
import { TableSkeleton } from './Skeleton';

export interface EmptyStateProps {
  title?: string;
  text?: string;
  icon?: ReactNode;
  action?: ReactNode;
  compact?: boolean;
}

export function EmptyState({ title, text, icon, action, compact }: EmptyStateProps) {
  return (
    <div className={cx('state-block', compact && 'state-block--compact')}>
      <div className="state-block__icon state-block__icon--primary" aria-hidden="true">
        {icon ?? <Inbox size={24} />}
      </div>
      <div className="state-block__title">{title ?? ru.table.emptyTitle}</div>
      <p className="state-block__text">{text ?? ru.table.emptyText}</p>
      {action ? <div className="state-block__actions">{action}</div> : null}
    </div>
  );
}

export interface ErrorStateProps {
  error?: unknown;
  title?: string;
  text?: string;
  onRetry?: () => void;
  compact?: boolean;
}

export function ErrorState({ error, title, text, onRetry, compact }: ErrorStateProps) {
  const apiError = isApiError(error) ? error : null;
  const message =
    text ??
    (error
      ? getErrorMessage(error, ru.common.loadErrorText)
      : ru.common.loadErrorText);
  return (
    <div className={cx('state-block', compact && 'state-block--compact')} role="alert">
      <div className="state-block__icon state-block__icon--danger" aria-hidden="true">
        <AlertCircle size={24} />
      </div>
      <div className="state-block__title">{title ?? ru.common.loadError}</div>
      <p className="state-block__text">{message}</p>
      {apiError?.traceId ? <p className="state-block__text mono">traceId: {apiError.traceId}</p> : null}
      {onRetry ? (
        <div className="state-block__actions">
          <Button variant="primary" icon={<RefreshCw size={16} />} onClick={onRetry}>
            {ru.common.retry}
          </Button>
        </div>
      ) : null}
    </div>
  );
}

export interface ErrorBannerProps {
  error: unknown;
  onRetry?: () => void;
}

export function ErrorBanner({ error, onRetry }: ErrorBannerProps) {
  const apiError = isApiError(error) ? error : null;
  return (
    <div className="error-banner" role="alert">
      <AlertCircle size={20} aria-hidden="true" style={{ flexShrink: 0, marginTop: 1 }} />
      <div className="error-banner__content">
        <div className="error-banner__title">{ru.common.loadError}</div>
        <div className="error-banner__text">{getErrorMessage(error, ru.common.loadErrorText)}</div>
        {apiError?.traceId ? <div className="error-banner__trace">traceId: {apiError.traceId}</div> : null}
      </div>
      {onRetry ? (
        <Button size="sm" icon={<RefreshCw size={14} />} onClick={onRetry}>
          {ru.common.retry}
        </Button>
      ) : null}
    </div>
  );
}

export interface QueryStateProps {
  isLoading: boolean;
  error?: unknown;
  isEmpty?: boolean;
  onRetry?: () => void;
  skeleton?: ReactNode;
  empty?: ReactNode;
  children: ReactNode;
}

/** Универсальный контейнер состояний экрана: skeleton → error → empty → content. */
export function QueryState({ isLoading, error, isEmpty, onRetry, skeleton, empty, children }: QueryStateProps) {
  if (isLoading) return <>{skeleton ?? <TableSkeleton />}</>;
  if (error) return <ErrorState error={error} onRetry={onRetry} />;
  if (isEmpty) return <>{empty ?? <EmptyState />}</>;
  return <>{children}</>;
}
