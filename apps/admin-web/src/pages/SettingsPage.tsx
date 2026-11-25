import { useEffect, useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { RefreshCw, RotateCcw, Save, Settings2, ShieldCheck } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi } from '@/api/endpoints';
import type { SystemSettingDto } from '@/api/types';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { PageHeader } from '@/components/ui/PageHeader';
import { Skeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { useToast } from '@/components/ui/Toast';
import { ru } from '@/i18n';
import { usePageTitle } from '@/hooks/useUi';
import { formatDateTime } from '@/lib/format';

function toDraft(settings: SystemSettingDto[]): Record<string, string> {
  return Object.fromEntries(settings.map((setting) => [setting.key, setting.value]));
}

export function SettingsPage() {
  usePageTitle(ru.pages.settings.title);
  const toast = useToast();
  const queryClient = useQueryClient();

  const [draft, setDraft] = useState<Record<string, string>>({});

  const query = useQuery({ queryKey: ['admin', 'settings'], queryFn: adminApi.settings.get });

  useEffect(() => {
    if (query.data) setDraft(toDraft(query.data));
  }, [query.data]);

  const isDirty = useMemo(
    () => (query.data ?? []).some((setting) => (draft[setting.key] ?? setting.value) !== setting.value),
    [query.data, draft],
  );

  const saveMutation = useMutation({
    // Backend ожидает массив {key,value}; в драфте хранится карта key -> value.
    mutationFn: () =>
      adminApi.settings.update({
        settings: Object.entries(draft).map(([key, value]) => ({ key, value })),
      }),
    onSuccess: async () => {
      toast.success(ru.pages.settings.saved);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'settings'] });
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const reset = () => {
    if (query.data) setDraft(toDraft(query.data));
  };

  const save = () => {
    if (query.data) {
      // Отправляем все известные настройки — контракт PUT /admin/settings принимает объект key→value.
      saveMutation.mutate();
    }
  };

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.settings.title}
        subtitle={ru.pages.settings.subtitle}
        actions={
          <>
            <Button
              variant="secondary"
              icon={<RefreshCw size={16} />}
              onClick={() => query.refetch()}
              loading={query.isFetching}
            >
              {ru.common.refresh}
            </Button>
            <Button
              variant="secondary"
              icon={<RotateCcw size={16} />}
              onClick={reset}
              disabled={!isDirty || saveMutation.isPending}
            >
              {ru.pages.settings.reset}
            </Button>
            <Button
              variant="primary"
              icon={<Save size={16} />}
              onClick={save}
              disabled={!isDirty}
              loading={saveMutation.isPending}
            >
              {ru.pages.settings.save}
            </Button>
          </>
        }
      />

      <div className="alert alert--warning">
        <ShieldCheck size={18} className="alert__icon" aria-hidden="true" />
        <div>
          <strong>{ru.pages.settings.securityHint}</strong>
        </div>
      </div>

      {isDirty ? (
        <div className="alert alert--info">{ru.pages.settings.dirty}</div>
      ) : null}

      <Card>
        <CardHeader
          title={ru.pages.settings.title}
          subtitle={
            query.data
              ? `${ru.common.total}: ${query.data.length}`
              : ru.common.loading
          }
          actions={
            query.data ? (
              <Badge tone={isDirty ? 'warning' : 'success'} dot>
                {isDirty ? ru.pages.settings.dirty : ru.pages.settings.noChanges}
              </Badge>
            ) : null
          }
        />
        <CardBody>
          {query.isLoading ? (
            <div className="stack">
              {Array.from({ length: 5 }, (_, index) => (
                <Skeleton key={index} height={54} />
              ))}
            </div>
          ) : query.error ? (
            <ErrorState
              error={query.error}
              title={ru.pages.settings.loadError}
              onRetry={() => query.refetch()}
            />
          ) : (query.data ?? []).length === 0 ? (
            <EmptyState
              icon={<Settings2 size={24} />}
              title={ru.pages.settings.empty}
              text={ru.common.emptyText}
            />
          ) : (
            <div className="settings-list">
              {(query.data ?? []).map((setting) => (
                <div className="settings-row" key={setting.key}>
                  <div>
                    <div className="settings-row__key">{setting.key}</div>
                    {setting.description ? (
                      <div className="settings-row__description">{setting.description}</div>
                    ) : null}
                    {setting.updatedAt ? (
                      <div className="settings-row__meta">
                        {ru.pages.settings.updatedAt}: {formatDateTime(setting.updatedAt)}
                      </div>
                    ) : null}
                  </div>
                  <div className="field">
                    <label className="sr-only" htmlFor={`setting-${setting.key}`}>
                      {setting.key}
                    </label>
                    <input
                      id={`setting-${setting.key}`}
                      className="input"
                      value={draft[setting.key] ?? setting.value}
                      onChange={(event) =>
                        setDraft((current) => ({ ...current, [setting.key]: event.target.value }))
                      }
                    />
                  </div>
                  <div className="field__hint">{setting.description ?? '—'}</div>
                </div>
              ))}
            </div>
          )}
        </CardBody>
      </Card>
    </div>
  );
}
