import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { ApiError } from '@/api/errors';
import { playerApi, referenceApi } from '@/api/endpoints';
import type { MySportDto } from '@/api/types';
import { useAuth } from '@/auth/AuthContext';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Avatar } from '@/components/ui/Avatar';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { SelectField, TextField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { EmailConfirmationCard } from '@/pages/player/EmailConfirmationCard';
import { useToast } from '@/components/ui/Toast';
import { formatDate, formatDateTime, formatPercent } from '@/lib/format';
import { ratingStars } from './playerUtils';

/** Профиль игрока: личные данные, виды спорта, статистика и полученные оценки. */
export function ProfilePage() {
  usePageTitle(ru.player.profile.title);
  const { user } = useAuth();
  const toast = useToast();
  const queryClient = useQueryClient();

  const profileQuery = useQuery({ queryKey: ['player', 'profile'], queryFn: playerApi.me });
  const summaryQuery = useQuery({
    queryKey: ['player', 'attendance'],
    queryFn: playerApi.attendanceSummary,
  });
  const ratingsQuery = useQuery({
    queryKey: ['player', 'profile-ratings', user?.id],
    queryFn: () => playerApi.userRatings(user!.id),
    enabled: Boolean(user?.id),
    retry: false,
  });

  const sportsQuery = useQuery({ queryKey: ['reference', 'sports'], queryFn: referenceApi.sports });
  const citiesQuery = useQuery({ queryKey: ['reference', 'cities'], queryFn: referenceApi.cities });

  const [firstName, setFirstName] = useState('');
  const [lastName, setLastName] = useState('');
  const [phone, setPhone] = useState('');
  const [cityId, setCityId] = useState('');
  const [sports, setSports] = useState<MySportDto[]>([]);
  const [levelsBySport, setLevelsBySport] = useState<Record<string, { id: string; name: string }[]>>({});

  useEffect(() => {
    const profile = profileQuery.data;
    if (!profile) return;
    setFirstName(profile.firstName ?? '');
    setLastName(profile.lastName ?? '');
    setPhone(profile.phoneNumber ?? '');
    setCityId(profile.cityId ?? '');
    setSports(profile.sports ?? []);
  }, [profileQuery.data]);

  const uploadPhoto = useMutation({
    mutationFn: (file: File) => playerApi.uploadMyPhoto(file),
    onSuccess: async () => {
      toast.success(ru.toast.saved);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['player', 'profile'] }),
        queryClient.invalidateQueries({ queryKey: ['auth'] }),
      ]);
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });

  const saveProfile = useMutation({
    mutationFn: () =>
      playerApi.updateMe({
        firstName: firstName.trim(),
        lastName: lastName.trim(),
        phoneNumber: phone.trim() || null,
        cityId: cityId || null,
        preferredLanguage: 'ru',
      }),
    onSuccess: async (profile) => {
      toast.success(ru.player.profile.saved);
      queryClient.setQueryData(['player', 'profile'], profile);
      await queryClient.invalidateQueries({ queryKey: ['player', 'profile'] });
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  const saveSports = useMutation({
    mutationFn: () =>
      playerApi.updateSports(
        sports.map((item) => ({ sportId: item.sportId, levelId: item.levelId })),
      ),
    onSuccess: async () => {
      toast.success(ru.player.profile.sportsSaved);
      await queryClient.invalidateQueries({ queryKey: ['player', 'profile'] });
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  const loadLevels = async (sportId: string) => {
    if (levelsBySport[sportId]) return;
    const levels = await referenceApi.sportLevels(sportId);
    setLevelsBySport((current) => ({
      ...current,
      [sportId]: levels.map((level) => ({ id: level.id, name: level.name })),
    }));
  };

  if (profileQuery.isLoading) return <PageSkeleton />;
  if (profileQuery.isError) {
    return <ErrorState error={profileQuery.error} onRetry={() => void profileQuery.refetch()} />;
  }

  const profile = profileQuery.data;
  if (!profile) return <PageSkeleton />;
  const summary = summaryQuery.data;
  const ratings = ratingsQuery.data ?? [];
  const sportsOptions = sportsQuery.data ?? [];
  const availableSports = sportsOptions.filter(
    (sport) => !sports.some((item) => item.sportId === sport.id),
  );

  return (
    <>
      <PageHeader
        title={ru.player.profile.title}
        subtitle={ru.player.profile.subtitle}
        actions={
          <Button variant="primary" loading={saveProfile.isPending} onClick={() => saveProfile.mutate()}>
            {ru.player.profile.save}
          </Button>
        }
      />

      <EmailConfirmationCard
        email={profile.email}
        emailConfirmed={profile.emailConfirmed}
        userId={user?.id}
      />

      <div className="player-profile">
        <div className="player-profile__main">
          <Card>
            <CardHeader title={ru.player.profile.personal} />
            <CardBody>
              <div className="profile-identity">
                <div className="profile-identity__avatar">
                  <Avatar firstName={profile.firstName} lastName={profile.lastName} photoUrl={profile.photoUrl} size="lg" />
                  <label className="photo-upload photo-upload--small">
                    {uploadPhoto.isPending ? ru.player.game.uploadingPhoto : ru.player.profile.changePhoto}
                    <input
                      type="file"
                      accept="image/jpeg,image/png,image/webp,image/gif"
                      onChange={(event) => {
                        const file = event.target.files?.[0];
                        if (file) uploadPhoto.mutate(file);
                        event.target.value = '';
                      }}
                      disabled={uploadPhoto.isPending}
                    />
                  </label>
                </div>
                <div>
                  <div className="profile-identity__name">
                    {profile.firstName} {profile.lastName}
                  </div>
                  <div className="text-sm muted">{profile.email}</div>
                  <div className="row-gap" style={{ marginTop: 6 }}>
                    <Badge tone={profile.accountStatus === 'Active' ? 'success' : 'danger'} dot>
                      {ru.statuses.account[profile.accountStatus]}
                    </Badge>
                    {profile.roles.map((role) => (
                      <Badge key={role} tone="neutral">
                        {ru.statuses.role[role]}
                      </Badge>
                    ))}
                  </div>
                </div>
              </div>

              <div className="form-grid">
                <TextField label={ru.player.profile.firstName} value={firstName} onChange={(event) => setFirstName(event.target.value)} />
                <TextField label={ru.player.profile.lastName} value={lastName} onChange={(event) => setLastName(event.target.value)} />
                <TextField label={ru.player.profile.phone} value={phone} onChange={(event) => setPhone(event.target.value)} />
                <SelectField
                  label={ru.player.profile.city}
                  value={cityId}
                  onChange={(event) => setCityId(event.target.value)}
                  options={[
                    { value: '', label: ru.common.notSpecified },
                    ...(citiesQuery.data ?? []).map((city) => ({ value: city.id, label: city.name })),
                  ]}
                />
                <TextField label={ru.player.profile.email} value={profile.email} readOnly disabled />
                <TextField label={ru.player.profile.registeredAt} value={formatDate(profile.createdAt)} readOnly disabled />
              </div>
            </CardBody>
          </Card>

          <Card>
            <CardHeader
              title={ru.player.profile.sports}
              subtitle={ru.player.profile.sportsHint}
              actions={
                <Button variant="secondary" size="sm" loading={saveSports.isPending} onClick={() => saveSports.mutate()}>
                  {ru.common.save}
                </Button>
              }
            />
            <CardBody>
              <div className="sports-editor">
                {sports.length === 0 ? <p className="text-sm muted">{ru.player.common.noData}</p> : null}
                {sports.map((item) => (
                  <div key={item.sportId} className="sports-editor__row">
                    <span className="sports-editor__name">{item.sportName}</span>
                    <SelectField
                      value={item.levelId ?? ''}
                      options={[
                        { value: '', label: ru.player.profile.levelNotSet },
                        ...(levelsBySport[item.sportId] ?? []).map((level) => ({
                          value: level.id,
                          label: level.name,
                        })),
                      ]}
                      onChange={(event) =>
                        setSports((current) =>
                          current.map((sport) =>
                            sport.sportId === item.sportId
                              ? { ...sport, levelId: event.target.value || null }
                              : sport,
                          ),
                        )
                      }
                      onFocus={() => void loadLevels(item.sportId)}
                    />
                    <Button
                      variant="ghost"
                      size="sm"
                      onClick={() => setSports((current) => current.filter((sport) => sport.sportId !== item.sportId))}
                    >
                      {ru.common.delete}
                    </Button>
                  </div>
                ))}
                {availableSports.length > 0 ? (
                  <SelectField
                    label={ru.player.profile.sports}
                    value=""
                    options={[
                      { value: '', label: ru.common.add },
                      ...availableSports.map((sport) => ({ value: sport.id, label: sport.name })),
                    ]}
                    onChange={(event) => {
                      const sport = availableSports.find((item) => item.id === event.target.value);
                      if (!sport) return;
                      void loadLevels(sport.id);
                      setSports((current) => [
                        ...current,
                        {
                          sportId: sport.id,
                          sportCode: sport.code,
                          sportName: sport.name,
                          levelId: null,
                          levelName: null,
                        },
                      ]);
                    }}
                  />
                ) : null}
              </div>
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.player.profile.ratingsReceived} />
            <CardBody>
              {ratings.length === 0 ? (
                <p className="text-sm muted">{ru.player.profile.noRatings}</p>
              ) : (
                <ul className="rating-list">
                  {ratings.map((rating) => (
                    <li key={rating.id} className="rating-list__item">
                      <div className="rating-list__head">
                        <span className="rating-list__names">
                          <strong>{rating.fromDisplayName}</strong>
                          <span className="text-sm muted"> · {formatDateTime(rating.createdAt)}</span>
                        </span>
                        <span className="rating-list__score">
                          {ratingStars(rating.score)} <span className="text-sm muted">{rating.score}/5</span>
                        </span>
                      </div>
                      {rating.comment ? <p className="text-sm">{rating.comment}</p> : null}
                    </li>
                  ))}
                </ul>
              )}
            </CardBody>
          </Card>
        </div>

        <aside className="player-profile__side">
          <Card>
            <CardHeader title={ru.player.profile.stats} />
            <CardBody>
              <div className="stat-list">
                <div className="stat-list__row">
                  <span>{ru.player.profile.played}</span>
                  <strong>{summary?.played ?? profile.gamesPlayed ?? 0}</strong>
                </div>
                <div className="stat-list__row">
                  <span>{ru.player.profile.attended}</span>
                  <strong>{summary?.attended ?? 0}</strong>
                </div>
                <div className="stat-list__row">
                  <span>{ru.player.profile.noShow}</span>
                  <strong>{summary?.noShow ?? 0}</strong>
                </div>
                <div className="stat-list__row">
                  <span>{ru.player.profile.attendanceRate}</span>
                  <strong>{formatPercent(summary?.attendanceRate ?? profile.attendanceRate ?? 0)}</strong>
                </div>
                <div className="stat-list__row">
                  <span>{ru.player.profile.reliability}</span>
                  <strong>{profile.reliability ?? 100}</strong>
                </div>
              </div>
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.player.profile.account} />
            <CardBody>
              <div className="stat-list">
                <div className="stat-list__row">
                  <span>{ru.player.profile.status}</span>
                  <Badge tone={profile.accountStatus === 'Active' ? 'success' : 'danger'}>
                    {ru.statuses.account[profile.accountStatus]}
                  </Badge>
                </div>
                <div className="stat-list__row">
                  <span>{ru.player.profile.registeredAt}</span>
                  <strong>{formatDate(profile.createdAt)}</strong>
                </div>
                <div className="stat-list__row">
                  <span>{ru.player.profile.reputation}</span>
                  <strong>
                    {profile.ratingCount && profile.ratingCount > 0
                      ? `${ratingStars(profile.rating ?? 0)} ${(profile.rating ?? 0).toFixed(1)}`
                      : '—'}
                  </strong>
                </div>
              </div>
            </CardBody>
          </Card>
        </aside>
      </div>
    </>
  );
}
