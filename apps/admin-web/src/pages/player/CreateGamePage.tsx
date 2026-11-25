import { useMemo, useState } from 'react';
import type { ChangeEvent } from 'react';
import { useNavigate, Link } from 'react-router-dom';
import { useMutation, useQuery } from '@tanstack/react-query';
import type { ApiError } from '@/api/errors';
import { playerApi, referenceApi } from '@/api/endpoints';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Button, buttonClassName } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { SelectField, TextAreaField, TextField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { ErrorBanner } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { useToast } from '@/components/ui/Toast';

interface FormState {
  sportId: string;
  name: string;
  levelId: string;
  cityId: string;
  venueId: string;
  customAddress: string;
  date: string;
  time: string;
  durationMinutes: string;
  maxPlayers: string;
  priceAmount: string;
  description: string;
  rules: string;
  cancellationDeadlineHours: string;
}

const initialState: FormState = {
  sportId: '',
  name: '',
  levelId: '',
  cityId: '',
  venueId: '',
  customAddress: '',
  date: '',
  time: '18:00',
  durationMinutes: '120',
  maxPlayers: '12',
  priceAmount: '0',
  description: '',
  rules: '',
  cancellationDeadlineHours: '3',
};

/** Создание игры организатором (требует entitlement CREATE_GAME — Free-пользователю показываем апгрейд). */
export function CreateGamePage() {
  usePageTitle(ru.player.create.title);
  const navigate = useNavigate();
  const toast = useToast();
  const [form, setForm] = useState<FormState>(initialState);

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
    enabled: Boolean(form.cityId),
  });

  const hasCreateGame = useMemo(
    () => (subscriptionQuery.data?.entitlements ?? []).some((item) => item.code === 'CREATE_GAME'),
    [subscriptionQuery.data],
  );

  const set =
    (key: keyof FormState) =>
    (event: ChangeEvent<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>) =>
    setForm((current) => ({ ...current, [key]: event.target.value }));

  const createMutation = useMutation({
    mutationFn: () => {
      const startLocal = new Date(`${form.date}T${form.time}:00`);
      if (Number.isNaN(startLocal.getTime())) throw new Error(ru.errors.validation);
      return playerApi.createGame({
        sportId: form.sportId,
        name: form.name.trim(),
        levelId: form.levelId || null,
        venueId: form.venueId || null,
        cityId: form.cityId || null,
        customAddress: form.customAddress.trim() || null,
        startDateTimeUtc: startLocal.toISOString(),
        durationMinutes: Number(form.durationMinutes) || 120,
        timeZoneId: Intl.DateTimeFormat().resolvedOptions().timeZone,
        maxPlayers: Number(form.maxPlayers) || 12,
        priceAmount: Number(form.priceAmount) || 0,
        currency: 'RUB',
        description: form.description.trim() || null,
        rules: form.rules.trim() || null,
        visibility: 'Public',
        cancellationDeadlineHours: Number(form.cancellationDeadlineHours) || 3,
      });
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
    !createMutation.isPending;

  return (
    <>
      <PageHeader title={ru.player.create.title} subtitle={ru.player.create.subtitle} />

      {createMutation.isError ? <ErrorBanner error={createMutation.error} /> : null}

      <Card>
        <CardHeader title={ru.player.create.title} />
        <CardBody>
          <div className="form-grid">
            <SelectField
              label={ru.player.create.sport}
              value={form.sportId}
              onChange={(event) => setForm((current) => ({ ...current, sportId: event.target.value, levelId: '' }))}
              options={[
                { value: '', label: ru.player.common.allSports },
                ...(sportsQuery.data ?? []).map((sport) => ({ value: sport.id, label: sport.name })),
              ]}
            />
            <TextField label={ru.player.create.name} value={form.name} onChange={set('name')} required />
            <SelectField
              label={ru.player.create.level}
              value={form.levelId}
              onChange={set('levelId')}
              options={[
                { value: '', label: ru.player.common.allLevels },
                ...(levelsQuery.data ?? []).map((level) => ({ value: level.id, label: level.name })),
              ]}
            />
            <SelectField
              label={ru.player.create.city}
              value={form.cityId}
              onChange={(event) => setForm((current) => ({ ...current, cityId: event.target.value, venueId: '' }))}
              options={[
                { value: '', label: ru.player.common.allCities },
                ...(citiesQuery.data ?? []).map((city) => ({ value: city.id, label: city.name })),
              ]}
            />
            <SelectField
              label={ru.player.create.venue}
              value={form.venueId}
              onChange={set('venueId')}
              options={[
                { value: '', label: ru.common.notSpecified },
                ...(venuesQuery.data ?? []).map((venue) => ({ value: venue.id, label: `${venue.name} — ${venue.address}` })),
              ]}
            />
            <TextField
              label={ru.player.create.address}
              value={form.customAddress}
              onChange={set('customAddress')}
            />
            <TextField type="date" label={ru.player.create.date} value={form.date} onChange={set('date')} required />
            <TextField type="time" label={ru.player.create.time} value={form.time} onChange={set('time')} required />
            <TextField
              type="number"
              min={15}
              label={ru.player.create.duration}
              value={form.durationMinutes}
              onChange={set('durationMinutes')}
            />
            <TextField
              type="number"
              min={2}
              max={100}
              label={ru.player.create.maxPlayers}
              value={form.maxPlayers}
              onChange={set('maxPlayers')}
            />
            <TextField
              type="number"
              min={0}
              label={ru.player.create.price}
              value={form.priceAmount}
              onChange={set('priceAmount')}
            />
            <TextField
              type="number"
              min={1}
              max={168}
              label={ru.player.create.cancellationDeadline}
              value={form.cancellationDeadlineHours}
              onChange={set('cancellationDeadlineHours')}
            />
          </div>

          <div className="form-grid form-grid--wide">
            <TextAreaField
              label={ru.player.create.description}
              value={form.description}
              onChange={set('description')}
              rows={3}
            />
            <TextAreaField label={ru.player.create.rules} value={form.rules} onChange={set('rules')} rows={3} />
          </div>

          {!form.venueId && !form.customAddress.trim() ? (
            <p className="text-sm muted">{ru.player.create.venueRequired}</p>
          ) : null}

          <div className="row-gap row-gap--end">
            <Button variant="ghost" onClick={() => setForm(initialState)}>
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
