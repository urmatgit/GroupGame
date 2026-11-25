import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useMutation, useQuery } from '@tanstack/react-query';
import type { ApiError } from '@/api/errors';
import { playerApi, referenceApi } from '@/api/endpoints';
import { useAuth } from '@/auth/AuthContext';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Button, buttonClassName } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { PageHeader } from '@/components/ui/PageHeader';
import { ErrorBanner } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { useToast } from '@/components/ui/Toast';
import { formatDateTime, formatDuration } from '@/lib/format';
import { GameFormFields } from './GameFormFields';
import {
  durationMinutesFromForm,
  emptyGameForm,
  startUtcFromForm,
  toCreatePayload,
  type GameFormState,
} from './gameForm';
import { useVenueAvailability } from './useVenueAvailability';

/** Создание игры организатором (требует entitlement CREATE_GAME — Free-пользователю показываем апгрейд). */
export function CreateGamePage() {
  usePageTitle(ru.player.create.title);
  const { user } = useAuth();
  const navigate = useNavigate();
  const toast = useToast();
  const [form, setForm] = useState<GameFormState>(emptyGameForm);

  const subscriptionQuery = useQuery({
    queryKey: ['player', 'subscription'],
    queryFn: playerApi.subscriptions.me,
  });
  const sportsQuery = useQuery({ queryKey: ['reference', 'sports'], queryFn: referenceApi.sports });
  const citiesQuery = useQuery({ queryKey: ['reference', 'cities'], queryFn: referenceApi.cities });
  const levelsQuery = useQuery({
    queryKey: ['reference', 'levels', form.sportId],
    queryFn: () => referenceApi.sportLevels(form.sportId),
    enabled: Boolean(form.sportId),
  });
  const venuesQuery = useQuery({
    queryKey: ['reference', 'venues', form.cityId],
    queryFn: () => referenceApi.venues({ cityId: form.cityId || undefined }),
  });

  const startUtc = startUtcFromForm(form);
  const duration = durationMinutesFromForm(form);
  const availability = useVenueAvailability(form.venueId, startUtc, duration);
  const venueBusy = Boolean(form.venueId && availability.data && !availability.data.isAvailable);

  const setField = <K extends keyof GameFormState>(key: K, value: GameFormState[K]) =>
    setForm((current) => ({ ...current, [key]: value }));

  const hasCreateGame = (subscriptionQuery.data?.entitlements ?? []).some(
    (item) => item.code === 'CREATE_GAME',
  );

  const createMutation = useMutation({
    mutationFn: () => {
      const payload = toCreatePayload(form);
      if (!payload) throw new Error(ru.errors.validation);
      return playerApi.createGame(payload);
    },
    onSuccess: (game) => {
      toast.success(ru.player.create.created);
      navigate(`/play/games/${game.id}`);
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });

  if (subscriptionQuery.isLoading) return <PageSkeleton />;

  if (!hasCreateGame) {
    return (
      <>
        <PageHeader title={ru.player.create.title} subtitle={ru.player.create.subtitle} />
        <Card>
          <CardHeader title={ru.player.create.requiresPremium} />
          <CardBody>
            <p className="text-sm muted">{ru.player.create.requiresPremiumText}</p>
            <Link to="/play/subscription" className={buttonClassName({ variant: 'primary' })}>
              {ru.player.create.goToSubscription}
            </Link>
          </CardBody>
        </Card>
      </>
    );
  }

  const canSubmit =
    Boolean(form.sportId && form.name.trim() && form.date && form.time) &&
    Boolean(form.venueId || form.customAddress.trim()) &&
    !venueBusy &&
    !createMutation.isPending;

  return (
    <>
      <PageHeader title={ru.player.create.title} subtitle={ru.player.create.subtitle} />

      {createMutation.isError ? <ErrorBanner error={createMutation.error} /> : null}

      <Card>
        <CardHeader title={ru.player.create.title} />
        <CardBody>
          <GameFormFields
            state={form}
            onChange={setField}
            sports={sportsQuery.data ?? []}
            levels={levelsQuery.data ?? []}
            cities={citiesQuery.data ?? []}
            venues={venuesQuery.data ?? []}
            currentUserId={user?.id}
          />

          {form.venueId && startUtc ? (
            <div className={`venue-check${venueBusy ? ' venue-check--busy' : ''}`}>
              {availability.isFetching ? (
                <span className="text-sm muted">{ru.player.common.loading}</span>
              ) : availability.isError ? (
                <span className="text-sm muted">{ru.player.game.venueCheckFailed}</span>
              ) : venueBusy ? (
                <div className="venue-check__conflict">
                  <strong>{ru.player.game.venueBusy}</strong>
                  <span className="text-sm">{ru.player.game.venueBusyHint}</span>
                  {availability.data?.conflicts.map((conflict) => (
                    <span key={conflict.gameId} className="text-sm">
                      «{conflict.gameName}»: {formatDateTime(conflict.startUtc)} —{' '}
                      {formatDuration(Math.round((new Date(conflict.endUtc).getTime() - new Date(conflict.startUtc).getTime()) / 60000))}
                    </span>
                  ))}
                </div>
              ) : (
                <span className="text-sm muted">Площадка свободна на выбранное время</span>
              )}
            </div>
          ) : null}

          {!form.venueId && !form.customAddress.trim() ? (
            <p className="text-sm muted">{ru.player.create.venueRequired}</p>
          ) : null}

          <div className="row-gap row-gap--end">
            <Button variant="ghost" onClick={() => setForm(emptyGameForm)}>
              {ru.common.reset}
            </Button>
            <Button
              variant="primary"
              disabled={!canSubmit}
              loading={createMutation.isPending}
              onClick={() => createMutation.mutate()}
            >
              {ru.player.create.submit}
            </Button>
          </div>
        </CardBody>
      </Card>
    </>
  );
}
