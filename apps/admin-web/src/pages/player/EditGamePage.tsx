import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { ApiError } from '@/api/errors';
import { playerApi, referenceApi } from '@/api/endpoints';
import type { GameDto } from '@/api/types';
import { useAuth } from '@/auth/AuthContext';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { PageHeader, BackLink } from '@/components/ui/PageHeader';
import { ErrorState, EmptyState, ErrorBanner } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { useToast } from '@/components/ui/Toast';
import { formatDateTime, formatDuration } from '@/lib/format';
import { GameFormFields } from './GameFormFields';
import {
  durationMinutesFromForm,
  formFromGame,
  hasUpdateChanges,
  startUtcFromForm,
  toUpdatePayload,
  type GameFormState,
} from './gameForm';
import { isOrganizerOf } from './playerUtils';
import { useVenueAvailability } from './useVenueAvailability';

/** Редактирование игры организатором: изменения получают все участники (уведомление на сервере). */
export function EditGamePage() {
  usePageTitle(ru.player.game.editTitle);
  const { id = '' } = useParams<{ id: string }>();
  const { user } = useAuth();
  const navigate = useNavigate();
  const toast = useToast();
  const queryClient = useQueryClient();

  const [form, setForm] = useState<GameFormState | null>(null);

  const gameQuery = useQuery({
    queryKey: ['player', 'game', id],
    queryFn: () => playerApi.game(id),
    enabled: Boolean(id),
  });
  const game = gameQuery.data;

  const sportsQuery = useQuery({ queryKey: ['reference', 'sports'], queryFn: referenceApi.sports });
  const citiesQuery = useQuery({ queryKey: ['reference', 'cities'], queryFn: referenceApi.cities });
  const levelsQuery = useQuery({
    queryKey: ['reference', 'levels', form?.sportId],
    queryFn: () => referenceApi.sportLevels(form?.sportId ?? ''),
    enabled: Boolean(form?.sportId),
  });
  const venuesQuery = useQuery({
    queryKey: ['reference', 'venues', form?.cityId],
    queryFn: () => referenceApi.venues({ cityId: form?.cityId || undefined }),
    enabled: Boolean(form),
  });

  const startUtc = form ? startUtcFromForm(form) : null;
  const duration = form ? durationMinutesFromForm(form) : 120;
  const availability = useVenueAvailability(form?.venueId, startUtc, duration, id);
  const venueBusy = Boolean(form?.venueId && availability.data && !availability.data.isAvailable);

  useEffect(() => {
    if (game && form === null) setForm(formFromGame(game));
  }, [game, form]);

  const setField = <K extends keyof GameFormState>(key: K, value: GameFormState[K]) =>
    setForm((current) => (current ? { ...current, [key]: value } : current));

  const saveMutation = useMutation({
    mutationFn: () => {
      if (!game || !form) throw new Error(ru.errors.validation);
      const payload = toUpdatePayload(game, form);
      if (Object.keys(payload).length === 0) return Promise.resolve(game);
      return playerApi.updateGame(game.id, payload);
    },
    onSuccess: async (updated: GameDto) => {
      toast.success(ru.player.game.editSaved);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['player', 'game', updated.id] }),
        queryClient.invalidateQueries({ queryKey: ['player', 'catalog'] }),
        queryClient.invalidateQueries({ queryKey: ['player', 'my-games'] }),
      ]);
      navigate(`/play/games/${updated.id}`);
    },
    onError: (error) => {
      const apiError = error as ApiError;
      toast.error(
        apiError.code === 'VENUE_TIME_CONFLICT' ? ru.player.game.venueBusy : ru.toast.error,
        apiError.message,
      );
    },
  });

  if (gameQuery.isLoading) return <PageSkeleton />;
  if (gameQuery.isError) return <ErrorState error={gameQuery.error} onRetry={() => void gameQuery.refetch()} />;
  if (!game) return <EmptyState title={ru.errors.notFound} />;

  const canEdit =
    isOrganizerOf(game, user?.id) &&
    game.status !== 'Cancelled' &&
    game.status !== 'Completed' &&
    game.status !== 'InProgress';

  if (!canEdit) {
    return (
      <>
        <BackLink to={`/play/games/${game.id}`}>{ru.player.game.back}</BackLink>
        <EmptyState title={ru.player.game.editForbidden} />
      </>
    );
  }

  if (!form) return <PageSkeleton />;

  const canSubmit = Boolean(form.name.trim() && form.date && form.time) && !venueBusy && !saveMutation.isPending;

  return (
    <>
      <BackLink to={`/play/games/${game.id}`}>{ru.player.game.back}</BackLink>
      <PageHeader
        title={ru.player.game.editTitle}
        subtitle={ru.player.game.editSubtitle}
        eyebrow={
          <span className="row-gap">
            <span>{game.sportName}</span>
            <span>
              · {formatDateTime(game.startDateTimeUtc, game.timeZoneId)} ·{' '}
              {formatDuration(game.durationMinutes)}
            </span>
          </span>
        }
      />

      {saveMutation.isError ? <ErrorBanner error={saveMutation.error} /> : null}

      <Card>
        <CardHeader title={ru.player.game.editTitle} />
        <CardBody>
          <GameFormFields
            state={form}
            onChange={setField}
            sports={sportsQuery.data ?? []}
            levels={levelsQuery.data ?? []}
            cities={citiesQuery.data ?? []}
            venues={venuesQuery.data ?? []}
            selectedVenue={(venuesQuery.data ?? []).find((venue) => venue.id === form.venueId) ?? null}
            currentUserId={user?.id}
            lockSport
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
                      {formatDuration(
                        Math.round(
                          (new Date(conflict.endUtc).getTime() - new Date(conflict.startUtc).getTime()) / 60000,
                        ),
                      )}
                    </span>
                  ))}
                </div>
              ) : null}
            </div>
          ) : null}

          <div className="row-gap row-gap--end">
            <Button variant="ghost" onClick={() => navigate(`/play/games/${game.id}`)}>
              {ru.common.cancel}
            </Button>
            <Button
              variant="primary"
              disabled={!canSubmit || !hasUpdateChanges(game, form)}
              loading={saveMutation.isPending}
              onClick={() => saveMutation.mutate()}
            >
              {ru.common.save}
            </Button>
          </div>
        </CardBody>
      </Card>
    </>
  );
}
