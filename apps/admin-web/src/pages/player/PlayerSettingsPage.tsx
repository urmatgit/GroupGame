import { useEffect, useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { ApiError } from '@/api/errors';
import { playerApi } from '@/api/endpoints';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { ToggleField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { useToast } from '@/components/ui/Toast';

interface ChannelDraft {
  push: boolean;
  email: boolean;
  inApp: boolean;
}

/** Настройки уведомлений (ТЗ §16): глобальные переключатели + матрица по типам событий. */
export function PlayerSettingsPage() {
  usePageTitle(ru.player.settings.title);
  const toast = useToast();
  const queryClient = useQueryClient();

  const query = useQuery({ queryKey: ['player', 'preferences'], queryFn: playerApi.preferences.get });

  const [pushEnabled, setPushEnabled] = useState(true);
  const [emailEnabled, setEmailEnabled] = useState(true);
  const [perType, setPerType] = useState<Record<string, ChannelDraft>>({});

  useEffect(() => {
    const data = query.data;
    if (!data) return;
    setPushEnabled(data.pushEnabled);
    setEmailEnabled(data.emailEnabled);
    setPerType(data.perType);
  }, [query.data]);

  const save = useMutation({
    mutationFn: () =>
      playerApi.preferences.update({
        pushEnabled,
        emailEnabled,
        perType: Object.fromEntries(
          Object.entries(perType).map(([type, channels]) => [
            type,
            { push: channels.push, email: channels.email, inApp: channels.inApp },
          ]),
        ),
      }),
    onSuccess: async () => {
      toast.success(ru.player.settings.saved);
      await queryClient.invalidateQueries({ queryKey: ['player', 'preferences'] });
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  const types = useMemo(() => Object.keys(perType), [perType]);

  if (query.isLoading) return <PageSkeleton />;
  if (query.isError) return <ErrorState error={query.error} onRetry={() => void query.refetch()} />;

  const updateChannel = (type: string, channel: keyof ChannelDraft, value: boolean) =>
    setPerType((current) => ({
      ...current,
      [type]: { ...current[type], [channel]: value },
    }));

  const typeLabel = (type: string): string => {
    const labels = ru.statuses.notification as unknown as Record<string, string>;
    return labels[type] ?? type;
  };

  return (
    <>
      <PageHeader
        title={ru.player.settings.title}
        subtitle={ru.player.settings.subtitle}
        actions={
          <Button variant="primary" loading={save.isPending} onClick={() => save.mutate()}>
            {ru.common.save}
          </Button>
        }
      />

      <Card>
        <CardHeader title={ru.player.settings.master} />
        <CardBody>
          <div className="settings-toggles">
            <ToggleField
              label={ru.player.settings.push}
              hint={ru.player.settings.hint}
              checked={pushEnabled}
              onChange={setPushEnabled}
            />
            <ToggleField
              label={ru.player.settings.email}
              hint={ru.player.settings.hint}
              checked={emailEnabled}
              onChange={setEmailEnabled}
            />
          </div>
        </CardBody>
      </Card>

      <Card>
        <CardHeader title={ru.player.settings.type} subtitle={ru.player.settings.hint} />
        <CardBody className="card__body--flush">
          <div className="preferences-table">
            <div className="preferences-table__head">
              <span>{ru.player.settings.type}</span>
              <span>{ru.player.settings.push}</span>
              <span>{ru.player.settings.email}</span>
              <span>{ru.player.settings.inApp}</span>
            </div>
            {types.map((type) => (
              <div key={type} className="preferences-table__row">
                <span className="preferences-table__type">{typeLabel(type)}</span>
                <input
                  type="checkbox"
                  aria-label={`${typeLabel(type)} — ${ru.player.settings.push}`}
                  checked={perType[type]?.push ?? true}
                  onChange={(event) => updateChannel(type, 'push', event.target.checked)}
                />
                <input
                  type="checkbox"
                  aria-label={`${typeLabel(type)} — ${ru.player.settings.email}`}
                  checked={perType[type]?.email ?? true}
                  onChange={(event) => updateChannel(type, 'email', event.target.checked)}
                />
                <input
                  type="checkbox"
                  aria-label={`${typeLabel(type)} — ${ru.player.settings.inApp}`}
                  checked={perType[type]?.inApp ?? true}
                  onChange={(event) => updateChannel(type, 'inApp', event.target.checked)}
                />
              </div>
            ))}
          </div>
        </CardBody>
      </Card>
    </>
  );
}
