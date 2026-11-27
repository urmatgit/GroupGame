import { useQuery } from '@tanstack/react-query';
import { useParams } from 'react-router-dom';
import { CalendarDays, MapPin, Star, Users } from 'lucide-react';
import { playerApi } from '@/api/endpoints';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Avatar } from '@/components/ui/Avatar';
import { Badge } from '@/components/ui/Badge';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { PageHeader, BackLink } from '@/components/ui/PageHeader';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { formatDate, formatPercent } from '@/lib/format';
import { ratingStars } from './playerUtils';

/** Публичный профиль пользователя (организатора) в режиме просмотра — без редактирования. */
export function PublicProfilePage() {
  const { id = '' } = useParams<{ id: string }>();
  const profileQuery = useQuery({
    queryKey: ['player', 'public-profile', id],
    queryFn: () => playerApi.publicProfile(id),
    enabled: Boolean(id),
  });
  const profile = profileQuery.data;

  usePageTitle(profile?.displayName ?? ru.player.publicProfile.title);

  if (profileQuery.isLoading) return <PageSkeleton />;
  if (profileQuery.isError) {
    return <ErrorState error={profileQuery.error} onRetry={() => void profileQuery.refetch()} />;
  }
  if (!profile) return <EmptyState title={ru.errors.notFound} />;

  return (
    <>
      <BackLink to="/play">{ru.player.publicProfile.back}</BackLink>
      <PageHeader
        title={profile.displayName}
        subtitle={ru.player.publicProfile.subtitle}
        eyebrow={<Badge tone="info">{ru.player.publicProfile.organizerProfile}</Badge>}
      />

      <div className="player-profile">
        <div className="player-profile__main">
          <Card>
            <CardBody>
              <div className="profile-identity">
                <Avatar name={profile.displayName} photoUrl={profile.photoUrl} size="lg" />
                <div>
                  <div className="profile-identity__name">{profile.displayName}</div>
                  <div className="row-gap" style={{ marginTop: 6 }}>
                    {profile.cityName ? (
                      <span className="text-sm muted">
                        <MapPin size={14} aria-hidden="true" /> {profile.cityName}
                      </span>
                    ) : null}
                    <span className="text-sm muted">
                      <CalendarDays size={14} aria-hidden="true" />{' '}
                      {ru.player.publicProfile.memberSince} {formatDate(profile.createdAt)}
                    </span>
                  </div>
                  <div className="row-gap" style={{ marginTop: 8 }}>
                    {profile.rating != null && profile.rating > 0 ? (
                      <span className="text-sm">
                        <Star size={14} aria-hidden="true" /> {ratingStars(profile.rating)}{' '}
                        {profile.rating.toFixed(1)} ({profile.ratingCount})
                      </span>
                    ) : (
                      <span className="text-sm muted">{ru.player.publicProfile.noRatings}</span>
                    )}
                  </div>
                </div>
              </div>
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.player.publicProfile.statsTitle} />
            <CardBody>
              <div className="info-grid">
                <div className="info-row">
                  <span className="info-row__label">{ru.player.profile.played}</span>
                  <span className="info-row__value">{profile.attendance.played}</span>
                </div>
                <div className="info-row">
                  <span className="info-row__label">{ru.player.profile.attended}</span>
                  <span className="info-row__value">{profile.attendance.attended}</span>
                </div>
                <div className="info-row">
                  <span className="info-row__label">{ru.player.profile.noShow}</span>
                  <span className="info-row__value">{profile.attendance.noShow}</span>
                </div>
                <div className="info-row">
                  <span className="info-row__label">{ru.player.profile.attendanceRate}</span>
                  <span className="info-row__value">{formatPercent(profile.attendance.attendanceRate)}</span>
                </div>
              </div>
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.player.publicProfile.sportsTitle} />
            <CardBody>
              {profile.sports.length === 0 ? (
                <p className="text-sm muted">{ru.player.publicProfile.noSports}</p>
              ) : (
                <div className="row-gap" style={{ flexWrap: 'wrap' }}>
                  {profile.sports.map((sport) => (
                    <Badge key={sport.sportId} tone="neutral">
                      <Users size={13} aria-hidden="true" /> {sport.sportName}
                      {sport.levelName ? ` · ${sport.levelName}` : ''}
                    </Badge>
                  ))}
                </div>
              )}
            </CardBody>
          </Card>
        </div>
      </div>
    </>
  );
}
