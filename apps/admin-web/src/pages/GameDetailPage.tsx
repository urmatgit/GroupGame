import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Ban, CalendarClock, MapPin, ScrollText, Users } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi } from '@/api/endpoints';
import type { GameParticipantDto } from '@/api/types';
import { Avatar } from '@/components/ui/Avatar';
import { Badge } from '@/components/ui/Badge';
import { Button, buttonClassName } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { DataTable, type Column } from '@/components/ui/DataTable';
import { TextAreaField } from '@/components/ui/Field';
import { Modal } from '@/components/ui/Modal';
import { BackLink, PageHeader } from '@/components/ui/PageHeader';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { useToast } from '@/components/ui/Toast';
import { MapModal } from '@/components/map/MapModals';
import { ru } from '@/i18n';
import { usePageTitle } from '@/hooks/useUi';
import { formatDateTime, formatDuration, formatMoney, formatNumber } from '@/lib/format';
import { gameStatusTone } from '@/lib/status';
import type { GameHistoryEntryDto } from '@/api/types';

export function GameDetailPage() {
  const { id = '' } = useParams();
  const toast = useToast();
  const queryClient = useQueryClient();

  const [cancelOpen, setCancelOpen] = useState(false);
  const [mapOpen, setMapOpen] = useState(false);
  const [cancelReason, setCancelReason] = useState('');
  const [cancelError, setCancelError] = useState<string | null>(null);

  const gameQuery = useQuery({
    queryKey: ['admin', 'games', id],
    queryFn: () => adminApi.games.get(id),
    enabled: Boolean(id),
  });

  const participantsQuery = useQuery({
    queryKey: ['admin', 'games', id, 'participants'],
    queryFn: () => adminApi.games.participants(id),
    enabled: Boolean(id) && Boolean(gameQuery.data),
    retry: false,
  });

  const historyQuery = useQuery({
    queryKey: ['admin', 'games', id, 'history'],
    queryFn: () => adminApi.games.history(id),
    enabled: Boolean(id) && Boolean(gameQuery.data),
    retry: false,
  });

  usePageTitle(gameQuery.data?.name ?? ru.pages.games.detailTitle);

  const cancelMutation = useMutation({
    mutationFn: (reason: string) => adminApi.games.cancel(id, { reason }),
    onSuccess: async () => {
      toast.success(ru.pages.games.cancelDone);
      setCancelOpen(false);
      setCancelReason('');
      setCancelError(null);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'games'] });
    },
    onError: (error) => {
      setCancelError(getErrorMessage(error, ru.errors.unknown));
    },
  });

  if (gameQuery.isLoading) {
    return (
      <div className="stack">
        <PageSkeleton />
      </div>
    );
  }

  if (gameQuery.error || !gameQuery.data) {
    return (
      <div className="stack">
        <BackLink to="/admin/games">{ru.pages.games.backToList}</BackLink>
        <Card>
          <CardBody>
            <ErrorState
              error={gameQuery.error}
              title={ru.pages.games.notFoundTitle}
              onRetry={() => gameQuery.refetch()}
            />
            <div className="row" style={{ justifyContent: 'center', marginTop: 12 }}>
              <Link to="/admin/games" className={buttonClassName({ variant: 'secondary' })}>
                {ru.pages.games.backToList}
              </Link>
            </div>
          </CardBody>
        </Card>
      </div>
    );
  }

  const game = gameQuery.data;
  const participants = participantsQuery.data;
  const history = historyQuery.data ?? [];
  const canCancel = game.status !== 'Cancelled' && game.status !== 'Completed';

  const submitCancel = () => {
    if (!cancelReason.trim()) {
      setCancelError(ru.pages.games.cancelReasonPlaceholder);
      return;
    }
    cancelMutation.mutate(cancelReason.trim());
  };

  const participantRow = (participant: GameParticipantDto) => (
    <div key={participant.userId} className="row row--between" style={{ padding: '10px 0' }}>
      <div className="user-cell">
        <Avatar firstName={participant.displayName.split(' ')[0]} lastName={participant.displayName.split(' ')[1]} size="sm" />
        <div className="user-cell__text">
          <div className="user-cell__name">{participant.displayName}</div>
          <div className="user-cell__meta">
            {participant.status === 'Waitlist' && participant.queuePosition
              ? `${ru.pages.games.waitlistTitle} №${participant.queuePosition}`
              : ru.statuses.participation[participant.status]}
          </div>
        </div>
      </div>
      <Badge tone={participant.status === 'Main' ? 'success' : 'info'}>
        {ru.statuses.participation[participant.status]}
      </Badge>
    </div>
  );

  const historyColumns: Column<GameHistoryEntryDto>[] = [
    {
      key: 'action',
      header: ru.pages.games.historyAction,
      render: (entry) => <span className="table__cell-main">{entry.action}</span>,
    },
    {
      key: 'change',
      header: `${ru.pages.games.historyField} / ${ru.pages.games.historyOld} → ${ru.pages.games.historyNew}`,
      render: (entry) => (
        <div className="text-sm">
          {entry.field ?? '—'}
          {entry.oldValue || entry.newValue ? (
            <div className="muted">
              {entry.oldValue ?? '—'} → {entry.newValue ?? '—'}
            </div>
          ) : null}
        </div>
      ),
    },
    {
      key: 'author',
      header: ru.pages.games.historyBy,
      render: (entry) => entry.changedByName ?? ru.common.notSpecified,
    },
    {
      key: 'created',
      header: ru.common.date,
      render: (entry) => formatDateTime(entry.createdAt),
    },
  ];

  return (
    <div className="stack">
      <BackLink to="/admin/games">{ru.pages.games.backToList}</BackLink>

      <PageHeader
        eyebrow={ru.pages.games.detailTitle}
        title={
          <span className="row" style={{ gap: 12 }}>
            {game.name}
            <Badge tone={gameStatusTone(game.status)} dot>
              {ru.statuses.game[game.status]}
            </Badge>
          </span>
        }
        subtitle={`${game.sportName}${game.levelName ? ` · ${game.levelName}` : ''} · ${game.cityName ?? ''}`}
        actions={
          canCancel ? (
            <Button
              variant="danger-soft"
              icon={<Ban size={16} />}
              onClick={() => {
                setCancelError(null);
                setCancelOpen(true);
              }}
            >
              {ru.pages.games.cancelGame}
            </Button>
          ) : null
        }
      />

      {game.status === 'Cancelled' ? (
        <div className="alert alert--danger">
          <Ban size={18} className="alert__icon" aria-hidden="true" />
          <div>
            <strong>{ru.pages.games.cancelledTitle}.</strong> {ru.pages.games.cancelledText}
          </div>
        </div>
      ) : null}

      <div className="split-grid">
        <div className="stack">
          <Card>
            <CardHeader title={ru.pages.games.infoTitle} />
            <CardBody>
              <div className="detail-grid">
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldSport}</div>
                  <div className="detail-item__value">{game.sportName}</div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldLevel}</div>
                  <div className="detail-item__value">{game.levelName ?? ru.common.notSpecified}</div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldStart}</div>
                  <div className="detail-item__value">
                    {formatDateTime(game.startDateTimeUtc, game.timeZoneId)}
                    <div className="text-sm muted">{game.timeZoneId}</div>
                  </div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldDuration}</div>
                  <div className="detail-item__value">{formatDuration(game.durationMinutes)}</div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldVenue}</div>
                  <div className="detail-item__value">{game.venueName ?? ru.common.notSpecified}</div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldCity}</div>
                  <div className="detail-item__value">{game.cityName ?? ru.common.notSpecified}</div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldAddress}</div>
                  <div className="detail-item__value">{game.address ?? ru.common.notSpecified}</div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldVisibility}</div>
                  <div className="detail-item__value">{ru.statuses.visibility[game.visibility]}</div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldPrice}</div>
                  <div className="detail-item__value">
                    {game.priceAmount > 0 ? formatMoney(game.priceAmount, game.currency) : ru.pages.games.free}
                  </div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldDeadline}</div>
                  <div className="detail-item__value">
                    {game.cancellationDeadlineHours} {ru.pages.games.deadlineHours}
                  </div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldCreated}</div>
                  <div className="detail-item__value">{formatDateTime(game.createdAt)}</div>
                </div>
                <div className="detail-item">
                  <div className="detail-item__label">{ru.pages.games.fieldUpdated}</div>
                  <div className="detail-item__value">{formatDateTime(game.updatedAt)}</div>
                </div>
              </div>
            </CardBody>
          </Card>

          <Card>
            <CardHeader
              title={ru.pages.games.participantsTitle}
              actions={
                <span className="text-sm muted">
                  {ru.pages.games.placesMain}: {game.occupiedPlaces}/{game.maxPlayers} ·{' '}
                  {ru.pages.games.placesWaitlist}: {game.waitlistCount} · {ru.pages.games.placesFree}: {game.freePlaces}
                </span>
              }
            />
            <CardBody>
              {participantsQuery.isLoading ? (
                <p className="text-sm muted">{ru.common.loading}</p>
              ) : participantsQuery.error ? (
                <ErrorState error={participantsQuery.error} onRetry={() => participantsQuery.refetch()} compact />
              ) : participants && participants.main.length + participants.waitlist.length > 0 ? (
                <>
                  <div className="stack stack--sm">
                    {participants.main.map(participantRow)}
                    {participants.main.length === 0 ? (
                      <p className="text-sm muted">{ru.pages.games.noParticipants}</p>
                    ) : null}
                  </div>
                  {participants.waitlist.length > 0 ? (
                    <>
                      <div className="divider" />
                      <div className="row" style={{ gap: 8, marginBottom: 4 }}>
                        <Users size={16} aria-hidden="true" />
                        <strong style={{ fontSize: 13 }}>{ru.pages.games.waitlistTitle}</strong>
                        <Badge tone="info">{participants.waitlist.length}</Badge>
                      </div>
                      <div className="stack stack--sm">{participants.waitlist.map(participantRow)}</div>
                    </>
                  ) : null}
                </>
              ) : (
                <EmptyState compact title={ru.pages.games.noParticipants} text="" icon={<Users size={22} />} />
              )}
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.pages.games.descriptionTitle} />
            <CardBody>
              <p style={{ lineHeight: 1.65, color: '#334155' }}>{game.description ?? ru.common.notSpecified}</p>
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.pages.games.rulesTitle} />
            <CardBody>
              <p style={{ lineHeight: 1.65, color: '#334155' }}>{game.rules ?? ru.common.notSpecified}</p>
            </CardBody>
          </Card>
        </div>

        <div className="stack">
          <Card>
            <CardHeader title={ru.pages.games.organizerTitle} />
            <CardBody>
              <Link to={`/admin/users/${game.organizer.id}`} className="dropdown__item" style={{ padding: 0 }}>
                <Avatar
                  firstName={game.organizer.displayName.split(' ')[0]}
                  lastName={game.organizer.displayName.split(' ')[1]}
                  size="lg"
                />
                <span>
                  <span style={{ display: 'block', fontWeight: 600 }}>{game.organizer.displayName}</span>
                  <span className="text-sm muted">
                    ★ {formatNumber(game.organizer.rating, 1)} · {game.organizer.ratingCount} оценок
                  </span>
                </span>
              </Link>
              <div className="divider" />
              <div className="info-list">
                <div className="info-row">
                  <span className="info-row__label">{ru.pages.games.fieldVenue}</span>
                  <span className="info-row__value">{game.venueName ?? '—'}</span>
                </div>
                <div className="info-row">
                  <span className="info-row__label">{ru.pages.games.fieldCity}</span>
                  <span className="info-row__value">{game.cityName ?? '—'}</span>
                </div>
                <div className="info-row">
                  <span className="info-row__label">{ru.pages.games.fieldAddress}</span>
                  <span className="info-row__value">{game.address ?? '—'}</span>
                </div>
              </div>
              {game.venueId ? (
                <div className="row" style={{ marginTop: 12, gap: 8 }}>
                  <Badge tone="neutral" dot>
                    <MapPin size={12} aria-hidden="true" /> {game.venueName}
                  </Badge>
                  {(game.latitude != null && game.longitude != null) || game.address ? (
                    <Button size="sm" variant="secondary" onClick={() => setMapOpen(true)}>
                      {ru.map.showOnMap}
                    </Button>
                  ) : null}
                </div>
              ) : null}
            </CardBody>
          </Card>

          <Card>
            <CardHeader
              title={ru.pages.games.historyTitle}
              actions={<ScrollText size={18} className="muted" aria-hidden="true" />}
            />
            <CardBody flush>
              {historyQuery.isLoading ? (
                <p className="text-sm muted" style={{ padding: 20 }}>
                  {ru.common.loading}
                </p>
              ) : history.length === 0 ? (
                <EmptyState compact title={ru.pages.games.noHistory} text="" icon={<CalendarClock size={22} />} />
              ) : (
                <DataTable
                  columns={historyColumns}
                  rows={history}
                  rowKey={(entry) => entry.id}
                  caption={ru.pages.games.historyTitle}
                />
              )}
            </CardBody>
          </Card>
        </div>
      </div>

      <Modal
        open={cancelOpen}
        onClose={() => setCancelOpen(false)}
        title={ru.pages.games.cancelTitle}
        subtitle={game.name}
        footer={
          <>
            <Button variant="secondary" onClick={() => setCancelOpen(false)} disabled={cancelMutation.isPending}>
              {ru.common.cancel}
            </Button>
            <Button variant="danger" onClick={submitCancel} loading={cancelMutation.isPending}>
              {ru.pages.games.cancelConfirm}
            </Button>
          </>
        }
      >
        <div className="stack">
          <div className="modal__alert">
            <Ban size={20} aria-hidden="true" style={{ flexShrink: 0 }} />
            <span>{ru.pages.games.cancelText}</span>
          </div>
          {cancelError ? <div className="alert alert--danger">{cancelError}</div> : null}
          <TextAreaField
            label={ru.pages.games.cancelReason}
            placeholder={ru.pages.games.cancelReasonPlaceholder}
            value={cancelReason}
            onChange={(event) => setCancelReason(event.target.value)}
            required
          />
        </div>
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
    </div>
  );
}
