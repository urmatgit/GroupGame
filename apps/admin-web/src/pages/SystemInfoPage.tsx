import { useQuery } from '@tanstack/react-query';
import { RefreshCw } from 'lucide-react';
import { adminApi } from '@/api/endpoints';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { PageHeader } from '@/components/ui/PageHeader';
import { Skeleton } from '@/components/ui/Skeleton';
import { ErrorState } from '@/components/ui/States';
import { ru } from '@/i18n';
import { usePageTitle } from '@/hooks/useUi';

export function SystemInfoPage() {
  usePageTitle(ru.pages.systemInfo.title);

  const query = useQuery({ queryKey: ['admin', 'system-info'], queryFn: adminApi.systemInfo });

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.systemInfo.title}
        subtitle={ru.pages.systemInfo.subtitle}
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

      <Card>
        <CardHeader
          title={ru.pages.systemInfo.cardTitle}
          actions={
            query.data ? (
              <Badge tone="info" dot>
                {query.data.environment}
              </Badge>
            ) : null
          }
        />
        <CardBody>
          {query.isLoading ? (
            <div className="stack">
              {Array.from({ length: 4 }, (_, index) => (
                <Skeleton key={index} height={48} />
              ))}
            </div>
          ) : query.error ? (
            <ErrorState
              error={query.error}
              title={ru.pages.systemInfo.loadError}
              onRetry={() => query.refetch()}
            />
          ) : query.data ? (
            <div className="system-info-list">
              <div className="system-info-row">
                <div className="system-info-row__label">{ru.pages.systemInfo.environment}</div>
                <div className="system-info-row__value">{query.data.environment}</div>
              </div>
              <div className="system-info-row">
                <div className="system-info-row__label">{ru.pages.systemInfo.connectionString}</div>
                <div>
                  <div className="system-info-row__value mono">{query.data.connectionString}</div>
                  <div className="system-info-row__hint">{ru.pages.systemInfo.passwordHidden}</div>
                </div>
              </div>
              <div className="system-info-row">
                <div className="system-info-row__label">{ru.pages.systemInfo.serverIps}</div>
                <div className="system-info-row__value mono">
                  {query.data.serverIps.length > 0 ? query.data.serverIps.join(', ') : '—'}
                </div>
              </div>
              <div className="system-info-row">
                <div className="system-info-row__label">{ru.pages.systemInfo.clientIp}</div>
                <div className="system-info-row__value mono">{query.data.clientIp ?? '—'}</div>
              </div>
            </div>
          ) : (
            <ErrorState title={ru.pages.systemInfo.loadError} onRetry={() => query.refetch()} />
          )}
        </CardBody>
      </Card>
    </div>
  );
}
