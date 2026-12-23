import { useEffect, useMemo, useState } from 'react';
import { Link, useLocation, useNavigate, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ArrowLeft, CalendarClock, MapPin, PencilLine, Share2, Star, Users } from 'lucide-react';
import type { ApiError } from '@/api/errors';
import { playerApi } from '@/api/endpoints';
import type { AttendanceMarkPayload, GameRatingDto, GameDto } from '@/api/types';
import { useAuth } from '@/auth/AuthContext';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Avatar } from '@/components/ui/Avatar';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { TournamentTeamsPanel } from '@/pages/player/TournamentTeamsPanel';
import { ConfirmDialog } from '@/components/ui/ConfirmDialog';
import { TextAreaField, SelectField } from '@/components/ui/Field';
import { Modal } from '@/components/ui/Modal';
import { PageHeader, BackLink } from '@/components/ui/PageHeader';
import { RichText } from '@/components/ui/RichText';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { useToast } from '@/components/ui/Toast';
import { MapModal } from '@/components/map/MapModals';
import { formatDateTime, formatDuration, formatMoney } from '@/lib/format';
import { resolveMediaUrl } from '@/lib/media';
import {
  canJoinGame,
  canLeaveGame,
  formatGamePrice,
  gameStatusLabel,
  gameStatusTone,
  isOrganizerOf,
  joinButtonLabel,
  participationLabel,
  ratingStars,
} from './playerUtils';

const FORMAT_LABEL: Record<string, string> = {
  Game: ru.player.catalog.formatGame,
  Training: ru.player.catalog.formatTraining,
  Leisure: ru.player.catalog.formatLeisure,
  Meetup: ru.player.catalog.formatMeetup,
  Tournament: ru.player.catalog.formatTournament,
};

export function PlayerGamePage() {
  const { id = '' } = useParams<{ id: string }>();
  const location = useLocation();
  const { user } = useAuth();
  const navigate = useNavigate();
  const toast = useToast();
  const queryClient = useQueryClient();

  const [leaveOpen, setLeaveOpen] = useState(false);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [cancelReason, setCancelReason] = useState('');
  const [mapOpen, setMapOpen] = useState(false);
  const [attendanceOpen, setAttendanceOpen] = useState(false);
  const [attendanceMarks, setAttendanceMarks] = useState<Record<string, AttendanceMarkPayload['status']>>({});
  const [attendancePaid, setAttendancePaid] = useState<Record<string, boolean>>({});
  const [ratingsOpen, setRatingsOpen] = useState(false);
  const [photoPreviewIndex, setPhotoPreviewIndex] = useState<number | null>(null);
  const [joinOpen, setJoinOpen] = useState(false);
  const [joinSize, setJoinSize] = useState(1);
  const [scores, setScores] = useState<Record<string, number>>({});
  const [ratingComment, setRatingComment] = useState('');

  usePageTitle(ru.player.game.detailsTitle);

  const gameQuery = useQuery({
    queryKey: ['player', 'game', id],
    queryFn: () => playerApi.game(id),
    enabled: Boolean(id),
  });
  const game = gameQuery.data;

  const participantsQuery = useQuery({
    queryKey: ['player', 'participants', id],
    queryFn: () => playerApi.participants(id),
    enabled: Boolean(id),
  });

  const isOrganizer = Boolean(game) && isOrganizerOf(game as GameDto, user?.id);

  const attendanceQuery = useQuery({
    queryKey: ['player', 'attendance', id],
    queryFn: () => playerApi.attendance(id),
    enabled: Boolean(user) && Boolean(game) && game?.status === 'Completed',
    retry: false,
  });

  const ratingsQuery = useQuery({
    queryKey: ['player', 'ratings', id],
    queryFn: () => playerApi.ratings(id),
    enabled: Boolean(user) && Boolean(game) && game?.status === 'Completed',
    retry: false,
  });

  const photos = game?.photos ?? [];
  const previewPhoto = photoPreviewIndex === null ? null : photos[photoPreviewIndex] ?? null;

  useEffect(() => {
    if (photoPreviewIndex === null) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setPhotoPreviewIndex(null);
      if (event.key === 'ArrowLeft' && photos.length > 1) {
        setPhotoPreviewIndex((current) => (current === null ? null : (current - 1 + photos.length) % photos.length));
      }
      if (event.key === 'ArrowRight' && photos.length > 1) {
        setPhotoPreviewIndex((current) => (current === null ? null : (current + 1) % photos.length));
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [photoPreviewIndex, photos.length]);

  const uploadPhotoMutation = useMutation({
    mutationFn: async (files: File[]) => {
      for (const file of files) await playerApi.uploadGamePhoto(id, file);
    },
    onSuccess: async () => {
      toast.success(ru.toast.saved);
      await invalidateGame();
    },
    onError: (error) =>
      toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });
  const coverMutation = useMutation({
    mutationFn: (photoId: string) => playerApi.setGameCover(id, photoId),
    onSuccess: async () => {
      toast.success(ru.toast.saved);
      await invalidateGame();
    },
    onError: (error) =>
      toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });
  const deletePhotoMutation = useMutation({
    mutationFn: (photoId: string) => playerApi.deleteGamePhoto(id, photoId),
    onSuccess: async () => {
      toast.success(ru.toast.saved);
      await invalidateGame();
    },
    onError: (error) =>
      toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });

  const invalidateGame = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['player', 'game', id] }),
      queryClient.invalidateQueries({ queryKey: ['player', 'participants', id] }),
      queryClient.invalidateQueries({ queryKey: ['player', 'attendance', id] }),
      queryClient.invalidateQueries({ queryKey: ['player', 'analytics'] }),
      queryClient.invalidateQueries({ queryKey: ['player', 'catalog'] }),
      queryClient.invalidateQueries({ queryKey: ['player', 'my-games'] }),
      queryClient.invalidateQueries({ queryKey: ['notifications'] }),
    ]);
  };

  const joinMutation = useMutation({
    mutationFn: (guests: number) => playerApi.join(id, guests),
    onSuccess: async (result) => {
      toast.success(result.status === 'Waitlist' ? ru.player.game.waitlistSuccess : ru.player.game.joinSuccess);
      setJoinOpen(false);
      await invalidateGame();
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  const leaveMutation = useMutation({
    mutationFn: () => playerApi.leave(id),
    onSuccess: async () => {
      toast.success(ru.player.game.leaveSuccess);
      setLeaveOpen(false);
      await invalidateGame();
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  const cancelMutation = useMutation({
    mutationFn: () => playerApi.cancelGame(id, cancelReason.trim()),
    onSuccess: async () => {
      toast.success(ru.toast.saved);
      setCancelOpen(false);
      await invalidateGame();
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  const attendanceMutation = useMutation({
    mutationFn: (marks: AttendanceMarkPayload[]) => playerApi.markAttendance(id, marks),
    onSuccess: async () => {
      toast.success(ru.player.game.attendanceSaved);
      setAttendanceOpen(false);
      await invalidateGame();
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  const ratingsMutation = useMutation({
    mutationFn: () =>
      playerApi.submitRatings(id, {
        ratings: Object.entries(scores).map(([toUserId, score]) => ({
          toUserId,
          score,
          comment: ratingComment.trim() || null,
        })),
      }),
    onSuccess: async () => {
      toast.success(ru.player.game.ratingSaved);
      setRatingsOpen(false);
      await queryClient.invalidateQueries({ queryKey: ['player', 'ratings', id] });
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message),
  });

  const ratingTargets = useMemo(() => {
    if (!game || !user) return [];
    const groups = [participantsQuery.data?.main ?? []];
    const all = groups.flat();
    const organizerEntry = all.find((participant) => participant.isOrganizer);
    const targets = all
      .filter((participant) => participant.userId !== user.id)
      .map((participant) => ({
        userId: participant.userId,
        displayName: participant.displayName,
        isOrganizer: Boolean(participant.isOrganizer ?? participant.userId === organizerEntry?.userId),
      }));
    return targets;
  }, [game, user, participantsQuery.data]);

  if (gameQuery.isLoading) return <PageSkeleton />;
  if (gameQuery.isError) return <ErrorState error={gameQuery.error} onRetry={() => void gameQuery.refetch()} />;
  if (!game) return <EmptyState title={ru.errors.notFound} />;

  const guest = !user;
  const contactConfirmed = guest || user?.emailConfirmed !== false || user?.phoneConfirmed === true;
  const myStatus = game.myParticipation?.status;
  const joined = myStatus === 'Main' || myStatus === 'Waitlist';
  const joinable = canJoinGame(game, user?.id) && (guest || contactConfirmed);
  const needsContactConfirmation = Boolean(user) && !contactConfirmed &&
    (game.status === 'Open' || game.status === 'Full');
  const leavable = canLeaveGame(game);
  const participants = participantsQuery.data;

  const openAttendance = async () => {
    // Загружаем уже сохранённые отметки (статус и признак оплаты), чтобы не перезаписать их значениями по умолчанию.
    const result = await attendanceQuery.refetch();
    const existing = result.data?.marks ?? attendanceQuery.data?.marks ?? [];
    const byUser = new Map(existing.map((mark) => [mark.userId, mark]));
    const marks: Record<string, AttendanceMarkPayload['status']> = {};
    const paid: Record<string, boolean> = {};
    for (const participant of participants?.main ?? []) {
      const mark = byUser.get(participant.userId);
      marks[participant.userId] = mark?.status ?? 'Attended';
      paid[participant.userId] = mark?.paid !== false;
    }
    setAttendanceMarks(marks);
    setAttendancePaid(paid);
    setAttendanceOpen(true);
  };

  const openRatings = () => {
    const next: Record<string, number> = {};
    for (const target of ratingTargets) next[target.userId] = 5;
    setScores(next);
    setRatingsOpen(true);
  };

  const myRatingTargetNames = new Set((ratingsQuery.data ?? []).filter((r) => r.fromUserId === user?.id).map((r) => r.toUserId));
  const shareGame = async (): Promise<void> => {
    const url = `${window.location.origin}/play/games/${id}`;
    const data = { title: game.name, text: `${game.name} — ${ru.player.game.shareText}`, url };
    if (navigator.share) {
      try {
        await navigator.share(data);
        return;
      } catch (error) {
        if (error instanceof DOMException && error.name === 'AbortError') return;
      }
    }
    try {
      await navigator.clipboard.writeText(`${data.text} ${url}`);
      toast.success(ru.player.game.shareCopied);
    } catch {
      toast.error(ru.toast.error, ru.player.game.shareFailed);
    }
  };

  const canRate =
    game.status === 'Completed' &&
    Boolean(myStatus === 'Main') &&
    user?.emailConfirmed !== false &&
    ratingTargets.some((target) => !myRatingTargetNames.has(target.userId));
  const emailRatingWarning = game.status === 'Completed' && myStatus === 'Main' && user?.emailConfirmed === false;

  return (
    <>
      <BackLink to={`${guest ? '/' : '/play'}${location.search}`}>{ru.player.game.back}</BackLink>
      <PageHeader
        title={game.name}
        eyebrow={
          <span className="row-gap">
            <Badge tone={gameStatusTone(game.status)} dot>
              {gameStatusLabel(game.status)}
            </Badge>
            {isOrganizer ? <Badge tone="info">{ru.player.myGames.organizerBadge}</Badge> : null}
            {joined ? (
              <Badge tone={myStatus === 'Main' ? 'success' : 'warning'}>
                {participationLabel(myStatus)}
                {myStatus === 'Waitlist' && game.myParticipation?.queuePosition
                  ? ` · №${game.myParticipation.queuePosition}`
                  : ''}
              </Badge>
            ) : null}
          </span>
        }
        subtitle={
          <span className="row-gap">
            <Badge tone="info">{FORMAT_LABEL[game.format ?? 'Game'] ?? game.format}</Badge>
            <span>{game.sportName}</span>
            {game.levelName ? <span>· {game.levelName}</span> : null}
            <span>· {formatGamePrice(game)}</span>
          </span>
        }
        actions={
          <div className="row-gap">
            <Button variant="secondary" icon={<Share2 size={16} />} onClick={() => void shareGame()}>
              {ru.player.game.share}
            </Button>
            {guest && joinable ? (
              <Button
                variant="primary"
                onClick={() => navigate('/login', { state: { from: `/play/games/${id}` } })}
              >
                {ru.player.game.loginToJoin}
              </Button>
            ) : null}
            {!guest && joinable ? (
              <Button
                variant="primary"
                loading={joinMutation.isPending}
                onClick={() => {
                  const maxGroup = game.maxPlayersPerBooking ?? 1;
                  if (maxGroup > 1) {
                    setJoinSize(1);
                    setJoinOpen(true);
                  } else {
                    joinMutation.mutate(0);
                  }
                }}
              >
                {joinButtonLabel(game)}
              </Button>
            ) : null}
            {needsContactConfirmation ? (
              <Button variant="secondary" onClick={() => navigate('/play/profile')}>
                {ru.player.game.confirmContact}
              </Button>
            ) : null}
            {leavable ? (
              <Button variant="secondary" onClick={() => setLeaveOpen(true)}>
                {ru.player.game.leave}
              </Button>
            ) : null}
            {joined && !leavable && game.status !== 'Cancelled' && game.status !== 'Completed' ? (
              <span className="text-sm muted">{ru.player.game.leaveAfterDeadline}</span>
            ) : null}
            {isOrganizer && game.status !== 'Cancelled' && game.status !== 'Completed' ? (
              <>
                <Button
                  variant="primary"
                  onClick={() => navigate(`/play/games/${game.id}/edit`)}
                  icon={<PencilLine size={16} />}
                >
                  {ru.player.game.edit}
                </Button>
                <Button variant="danger-soft" onClick={() => setCancelOpen(true)}>
                  {ru.player.game.cancelGame}
                </Button>
              </>
            ) : null}
          </div>
        }
      />

      {game.coverImageUrl ? (
        <img className="player-game__cover" src={resolveMediaUrl(game.coverImageUrl) ?? undefined} alt={game.venueName ?? game.name} />
      ) : null}
      {isOrganizer ? (
        <label className="photo-upload">
          <span>{game.coverImageUrl ? ru.player.game.uploadPhoto : ru.player.game.coverPhoto}</span>
          <input
            type="file"
            multiple
            accept="image/jpeg,image/png,image/webp,image/gif"
            onChange={(event) => {
              const files = Array.from(event.target.files ?? []);
              if (files.length) uploadPhotoMutation.mutate(files);
              event.target.value = '';
            }}
            disabled={uploadPhotoMutation.isPending}
          />
          {uploadPhotoMutation.isPending ? <span className="text-sm muted">{ru.player.game.uploadingPhoto}</span> : null}
          <span className="field__hint">{ru.player.game.coverPhotoHint}</span>
        </label>
      ) : null}

      {(game.photos ?? []).length > 0 ? (
        <div className="game-gallery" aria-label={ru.player.game.coverPhoto}>
          {(game.photos ?? []).map((photo, index) => (
            <div key={photo.id} className={`game-gallery__item${photo.isCover ? ' game-gallery__item--cover' : ''}`}>
              <button
                type="button"
                className="game-gallery__image-button"
                onClick={() => setPhotoPreviewIndex(index)}
                aria-label={ru.player.game.openPhoto}
              >
                <img src={resolveMediaUrl(photo.url) ?? undefined} alt={game.venueName ?? game.name} loading="lazy" />
              </button>
              {photo.isCover ? <span className="game-gallery__cover-label">{ru.player.game.coverLabel}</span> : null}
              {isOrganizer ? (
                <div className="game-gallery__actions">
                  {!photo.isCover ? (
                    <button type="button" className="link-button" onClick={() => coverMutation.mutate(photo.id)}>
                      {ru.player.game.makeCover}
                    </button>
                  ) : null}
                  <button type="button" className="link-button link-button--danger" onClick={() => deletePhotoMutation.mutate(photo.id)}>
                    {ru.common.delete}
                  </button>
                </div>
              ) : null}
            </div>
          ))}
        </div>
      ) : null}

      {previewPhoto ? (
        <div className="image-fullscreen" role="dialog" aria-modal="true" onClick={() => setPhotoPreviewIndex(null)}>
          <button type="button" className="image-fullscreen__close" onClick={() => setPhotoPreviewIndex(null)} aria-label={ru.common.close}>
            ×
          </button>
          {photos.length > 1 ? (
            <>
              <button
                type="button"
                className="image-fullscreen__nav image-fullscreen__nav--prev"
                aria-label={ru.player.game.previousPhoto}
                onClick={(event) => {
                  event.stopPropagation();
                  setPhotoPreviewIndex((current) =>
                    current === null ? null : (current - 1 + photos.length) % photos.length,
                  );
                }}
              >
                ‹
              </button>
              <button
                type="button"
                className="image-fullscreen__nav image-fullscreen__nav--next"
                aria-label={ru.player.game.nextPhoto}
                onClick={(event) => {
                  event.stopPropagation();
                  setPhotoPreviewIndex((current) =>
                    current === null ? null : (current + 1) % photos.length,
                  );
                }}
              >
                ›
              </button>
            </>
          ) : null}
          <img
            src={resolveMediaUrl(previewPhoto.url) ?? undefined}
            alt={game.venueName ?? game.name}
            onClick={(event) => event.stopPropagation()}
          />
          <span className="image-fullscreen__counter">
            {(photoPreviewIndex ?? 0) + 1} / {photos.length}
          </span>
        </div>
      ) : null}

      {game.status === 'Cancelled' ? (
        <div className="alert alert--warning" role="status">{ru.player.game.cancelledBanner}</div>
      ) : null}
      {needsContactConfirmation ? (
        <div className="alert alert--warning" role="status">{ru.player.game.contactNotConfirmed}</div>
      ) : null}

      <div className="player-game">
        <div className="player-game__main">
          <Card>
            <CardHeader title={ru.player.game.detailsTitle} />
            <CardBody>
              <div className="info-grid">
                <div className="info-row">
                  <span className="info-row__label">
                    <CalendarClock size={15} aria-hidden="true" /> {ru.player.game.when}
                  </span>
                  <span className="info-row__value">
                    {formatDateTime(game.startDateTimeUtc, game.timeZoneId)}
                  </span>
                </div>
                <div className="info-row">
                  <span className="info-row__label">{ru.player.game.duration}</span>
                  <span className="info-row__value">{formatDuration(game.durationMinutes)}</span>
                </div>
                <div className="info-row">
                  <span className="info-row__label">
                    <MapPin size={15} aria-hidden="true" /> {ru.player.game.venue}
                  </span>
                  <span className="info-row__value">
                    {game.venueName ? <div>{game.venueName}</div> : null}
                    {game.address ? <div className="text-sm muted">{game.address}</div> : null}
                    {!game.venueName && !game.address ? ru.common.notSpecified : null}
                    {game.cityName ? <div className="text-sm muted">{game.cityName}</div> : null}
                    {(game.latitude != null && game.longitude != null) || game.address ? (
                      <div>
                        <Button size="sm" variant="ghost" onClick={() => setMapOpen(true)} icon={<MapPin size={14} />}>
                          {ru.map.showOnMap}
                        </Button>
                      </div>
                    ) : null}
                  </span>
                </div>
                <div className="info-row">
                  <span className="info-row__label">
                    <Users size={15} aria-hidden="true" /> {ru.player.game.places}
                  </span>
                  <span className="info-row__value">
                    {game.occupiedPlaces} / {game.maxPlayers}
                    <span className="text-sm muted">
                      {' '}
                      · {ru.player.game.freePlaces}: {game.freePlaces}
                      {game.waitlistCount > 0 ? ` · ${ru.player.game.waitlist}: ${game.waitlistCount}` : ''}
                    </span>
                  </span>
                </div>
                <div className="info-row">
                  <span className="info-row__label">{ru.player.game.price}</span>
                  <span className="info-row__value">
                    {game.priceAmount > 0 ? formatMoney(game.priceAmount, game.currency) : ru.player.game.free}
                  </span>
                </div>
                <div className="info-row">
                  <span className="info-row__label">{ru.player.game.cancellationDeadline}</span>
                  <span className="info-row__value">
                    {game.cancellationDeadline
                      ? formatDateTime(game.cancellationDeadline, game.timeZoneId)
                      : `${game.cancellationDeadlineHours} ч`}
                  </span>
                </div>
                <div className="info-row">
                  <span className="info-row__label">{ru.player.game.organizer}</span>
                  <span className="info-row__value">
                    <Link to={`/play/users/${game.organizer.id}`} className="link">
                      {game.organizer.displayName}
                    </Link>
                    {game.organizer.ratingCount > 0 ? (
                      <span className="text-sm muted">
                        {' '}
                        · {ratingStars(game.organizer.rating)} {game.organizer.rating.toFixed(1)}
                      </span>
                    ) : null}
                  </span>
                </div>
              </div>
            </CardBody>
          </Card>

          {game.description ? (
            <Card>
              <CardHeader title={ru.player.game.description} />
              <CardBody>
                <RichText text={game.description} />
              </CardBody>
            </Card>
          ) : null}

          {game.rules ? (
            <Card>
              <CardHeader title={ru.player.game.rules} />
              <CardBody>
                <p className="text-pre">{game.rules}</p>
              </CardBody>
            </Card>
          ) : null}

          <TournamentTeamsPanel
            game={game}
            participants={participantsQuery.data}
            user={user}
            onChanged={invalidateGame}
          />

          <Card>
            <CardHeader
              title={ru.player.game.ratings}
              subtitle={game.status === 'Completed' ? undefined : ru.player.game.ratingsHidden}
              actions={
                canRate ? (
                  <Button size="sm" variant="secondary" onClick={openRatings}>
                    {ru.player.game.submitRatings}
                  </Button>
                ) : null
              }
            />
            <CardBody>
              {emailRatingWarning ? (
                <p className="text-sm muted">{ru.player.profile.emailRatingRequired}</p>
              ) : null}
              {ratingsQuery.isError ? (
                <p className="text-sm muted">{ru.player.game.ratingsHidden}</p>
              ) : (ratingsQuery.data ?? []).length === 0 ? (
                <p className="text-sm muted">{ru.player.game.noRatings}</p>
              ) : (
                <ul className="rating-list">
                  {(ratingsQuery.data ?? []).map((rating: GameRatingDto) => (
                    <li key={rating.id} className="rating-list__item">
                      <div className="rating-list__head">
                        <span className="rating-list__names">
                          <strong>{rating.fromDisplayName}</strong> → {rating.toDisplayName}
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

        <aside className="player-game__side">
          <Card>
            <CardHeader
              title={ru.player.game.participants}
              subtitle={`${game.occupiedPlaces} / ${game.maxPlayers}`}
              actions={
                isOrganizer ? (
                  <div className="row-gap">
                    {game.status === 'Completed' || game.status === 'InProgress' ? (
                      <Button size="sm" variant="secondary" onClick={() => void openAttendance()}>
                        {ru.player.game.attendance}
                      </Button>
                    ) : null}
                  </div>
                ) : null
              }
            />
            <CardBody>
              <h4 className="subheading">{ru.player.game.participantsMain}</h4>
              {participantsQuery.isLoading ? (
                <p className="text-sm muted">{ru.player.common.loading}</p>
              ) : participantsQuery.isError ? (
                <ErrorState compact error={participantsQuery.error} onRetry={() => void participantsQuery.refetch()} />
              ) : (participants?.main ?? []).length === 0 ? (
                <p className="text-sm muted">{ru.player.game.noParticipants}</p>
              ) : (
                <ul className="participant-list">
                  {(participants?.main ?? []).map((participant) => (
                    <li key={participant.userId} className="participant-list__item">
                      <span className="participant-list__name">
                        <Avatar size="sm" name={participant.displayName} photoUrl={participant.photoUrl} />
                        <span className="participant-list__person">
                          <span>
                            {participant.displayName}
                            {participant.userId === user?.id ? <span className="text-sm muted"> (вы)</span> : null}
                            {participant.guestCount ? <span className="text-sm muted"> +{participant.guestCount} вместе</span> : null}
                            {participant.isOrganizer ? (
                              <Badge tone="info" className="ml-6">
                                {ru.player.myGames.organizerBadge}
                              </Badge>
                            ) : null}
                          </span>
                          <span className="participant-list__meta text-sm muted">
                            {participant.levelName ? `${ru.player.game.participantLevel}: ${participant.levelName}` : null}
                            {participant.levelName && participant.reliability != null ? ' · ' : null}
                            {participant.reliability != null
                              ? `${ru.player.game.participantReliability}: ${participant.reliability}`
                              : null}
                            {!participant.levelName && participant.reliability == null
                              ? ru.player.game.noReliability
                              : null}
                          </span>
                        </span>
                      </span>
                      {isOrganizer && participant.userId !== user?.id ? (
                        <span className="participant-list__actions">
                          <button
                            type="button"
                            className="link-button"
                            onClick={async () => {
                              await playerApi.removeParticipant(id, participant.userId, ru.player.game.removeParticipant);
                              toast.success(ru.toast.saved);
                              await invalidateGame();
                            }}
                          >
                            {ru.player.game.removeParticipant}
                          </button>
                        </span>
                      ) : null}
                    </li>
                  ))}
                </ul>
              )}

              {(participants?.waitlist ?? []).length > 0 ? (
                <>
                  <h4 className="subheading">{ru.player.game.participantsWait}</h4>
                  <ul className="participant-list">
                    {(participants?.waitlist ?? []).map((participant) => (
                      <li key={participant.userId} className="participant-list__item">
                        <span className="participant-list__name">
                          <span className="participant-list__queue">{participant.queuePosition ?? '—'}</span>
                          <Avatar size="sm" name={participant.displayName} photoUrl={participant.photoUrl} />
                          <span className="participant-list__person">
                            <span>{participant.displayName}</span>
                            <span className="participant-list__meta text-sm muted">
                              {participant.levelName ? `${ru.player.game.participantLevel}: ${participant.levelName}` : null}
                              {participant.levelName && participant.reliability != null ? ' · ' : null}
                              {participant.reliability != null
                                ? `${ru.player.game.participantReliability}: ${participant.reliability}`
                                : null}
                            </span>
                          </span>
                        </span>
                        {isOrganizer ? (
                          <button
                            type="button"
                            className="link-button"
                            onClick={async () => {
                              await playerApi.promoteParticipant(id, participant.userId);
                              toast.success(ru.toast.saved);
                              await invalidateGame();
                            }}
                          >
                            {ru.player.game.promoteParticipant}
                          </button>
                        ) : null}
                      </li>
                    ))}
                  </ul>
                </>
              ) : null}
            </CardBody>
          </Card>
        </aside>
      </div>

      <Modal
        open={joinOpen}
        onClose={() => setJoinOpen(false)}
        title={ru.player.game.joinGroupTitle}
        subtitle={ru.player.game.joinGroupHint}
        footer={
          <div className="row-gap row-gap--end">
            <Button variant="ghost" onClick={() => setJoinOpen(false)}>{ru.common.cancel}</Button>
            <Button
              variant="primary"
              loading={joinMutation.isPending}
              onClick={() => joinMutation.mutate(joinSize - 1)}
            >
              {ru.player.game.joinGroupConfirm}
            </Button>
          </div>
        }
      >
        <SelectField
          label={ru.player.game.joinGroupTitle}
          value={String(joinSize)}
          onChange={(event) => setJoinSize(Number(event.target.value))}
          options={Array.from({ length: game.maxPlayersPerBooking ?? 1 }, (_, index) => ({
            value: String(index + 1),
            label: String(index + 1),
          }))}
        />
      </Modal>

      <ConfirmDialog
        open={leaveOpen}
        title={ru.player.game.leaveConfirmTitle}
        description={ru.player.game.leaveConfirmText}
        confirmLabel={ru.player.game.leave}
        tone="danger"
        loading={leaveMutation.isPending}
        onConfirm={() => leaveMutation.mutate()}
        onClose={() => setLeaveOpen(false)}
      />

      <ConfirmDialog
        open={cancelOpen}
        title={ru.player.game.cancelGame}
        description={ru.player.game.cancelGameConfirm}
        confirmLabel={ru.player.game.cancelGame}
        tone="danger"
        loading={cancelMutation.isPending}
        onConfirm={() => cancelMutation.mutate()}
        onClose={() => setCancelOpen(false)}
      >
        <TextAreaField
          label={ru.player.game.cancelReason}
          value={cancelReason}
          onChange={(event) => setCancelReason(event.target.value)}
          rows={3}
        />
      </ConfirmDialog>

      <Modal
        open={attendanceOpen}
        onClose={() => setAttendanceOpen(false)}
        title={ru.player.game.attendanceTitle}
        subtitle={ru.player.game.attendanceHint}
        footer={
          <div className="row-gap row-gap--end">
            <Button variant="ghost" onClick={() => setAttendanceOpen(false)}>
              {ru.common.cancel}
            </Button>
            <Button
              variant="primary"
              loading={attendanceMutation.isPending}
              onClick={() =>
                attendanceMutation.mutate(
                  Object.entries(attendanceMarks).map(([userId, status]) => ({
                    userId,
                    status,
                    paid: attendancePaid[userId] !== false,
                  })),
                )
              }
            >
              {ru.common.save}
            </Button>
          </div>
        }
      >
        <ul className="attendance-list">
          {(participants?.main ?? []).map((participant) => (
            <li key={participant.userId} className="attendance-list__item">
              <span>{participant.displayName}</span>
              <SelectField
                value={attendanceMarks[participant.userId] ?? 'Attended'}
                onChange={(event) =>
                  setAttendanceMarks((current) => ({
                    ...current,
                    [participant.userId]: event.target.value as AttendanceMarkPayload['status'],
                  }))
                }
                options={[
                  { value: 'Attended', label: ru.player.game.markAttended },
                  { value: 'NoShow', label: ru.player.game.markNoShow },
                  { value: 'Excused', label: ru.player.game.markExcused },
                ]}
              />
              <label className="attendance-paid">
                <input
                  type="checkbox"
                  checked={attendancePaid[participant.userId] !== false}
                  onChange={(event) =>
                    setAttendancePaid((current) => ({
                      ...current,
                      [participant.userId]: event.target.checked,
                    }))
                  }
                />
                {ru.player.game.paid}
              </label>
            </li>
          ))}
        </ul>
      </Modal>

      <Modal
        open={ratingsOpen}
        onClose={() => setRatingsOpen(false)}
        title={ru.player.game.submitRatings}
        footer={
          <div className="row-gap row-gap--end">
            <Button variant="ghost" onClick={() => setRatingsOpen(false)}>
              {ru.common.cancel}
            </Button>
            <Button
              variant="primary"
              loading={ratingsMutation.isPending}
              disabled={Object.keys(scores).length === 0}
              onClick={() => ratingsMutation.mutate()}
            >
              {ru.common.save}
            </Button>
          </div>
        }
      >
        <ul className="rating-form">
          {ratingTargets.map((target) => (
            <li key={target.userId} className="rating-form__row">
              <span>{target.displayName}</span>
              <span className="rating-form__stars" role="group" aria-label={ru.player.game.submitRatings}>
                {[1, 2, 3, 4, 5].map((score) => (
                  <button
                    key={score}
                    type="button"
                    className={`star-button${(scores[target.userId] ?? 0) >= score ? ' star-button--active' : ''}`}
                    onClick={() => setScores((current) => ({ ...current, [target.userId]: score }))}
                    aria-label={`${score}`}
                  >
                    <Star size={18} aria-hidden="true" />
                  </button>
                ))}
              </span>
            </li>
          ))}
        </ul>
        <TextAreaField
          label={ru.player.game.ratingComment}
          value={ratingComment}
          onChange={(event) => setRatingComment(event.target.value)}
          rows={3}
        />
      </Modal>

      {(game.latitude != null && game.longitude != null) || game.address ? (
        <MapModal
          open={mapOpen}
          onClose={() => setMapOpen(false)}
          title={game.venueName ?? ru.map.showOnMap}
          subtitle={[game.address, game.cityName].filter(Boolean).join(', ') || null}
          point={
            game.latitude != null && game.longitude != null
              ? { lat: game.latitude, lng: game.longitude }
              : null
          }
          address={game.address}
          cityName={game.cityName}
        />
      ) : null}

      <div className="row-gap player-game__back">
        <Button variant="ghost" onClick={() => navigate('/play')} icon={<ArrowLeft size={16} />}>
          {ru.player.game.back}
        </Button>
      </div>
    </>
  );
}
