import { useMemo } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import { Bell, CheckCheck } from 'lucide-react';
import { notificationsApi } from '@/api/endpoints';
import { usePageTitle, usePersistentState } from '@/hooks/useUi';
import { ru } from '@/i18n';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody } from '@/components/ui/Card';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { Tabs } from '@/components/ui/Tabs';
import { formatDateTime } from '@/lib/format';
import { getNotificationGameId, getNotificationRoute } from '@/lib/notifications';

const PAGE_SIZE = 15;

/** In-app уведомления игрока (ТЗ §16): список, отметки о прочтении. */
export function PlayerNotificationsPage() {
  usePageTitle(ru.nav.notifications);
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [unreadOnly, setUnreadOnly] = usePersistentState('player.notifications.unreadOnly', false);
  const [page, setPage] = usePersistentState('player.notifications.page', 1);

  const query = useQuery({
    queryKey: ['player', 'notifications', unreadOnly, page],
    queryFn: () => notificationsApi.list({ page, pageSize: PAGE_SIZE, unreadOnly }),
  });

  const unreadQuery = useQuery({
    queryKey: ['notifications', 'unread-count'],
    queryFn: notificationsApi.unreadCount,
  });

  const invalidate = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['player', 'notifications'] }),
      queryClient.invalidateQueries({ queryKey: ['notifications'] }),
    ]);
  };

  const readOne = useMutation({
    mutationFn: (id: string) => notificationsApi.read(id),
    onSuccess: invalidate,
  });

  const readAll = useMutation({
    mutationFn: () => notificationsApi.readAll(),
    onSuccess: invalidate,
  });

  const items = useMemo(() => query.data?.items ?? [], [query.data]);
  const anyUnread = items.some((item) => !item.isRead) || (unreadQuery.data?.count ?? 0) > 0;

  return (
    <>
      <PageHeader
        title={ru.nav.notifications}
        subtitle={`${unreadQuery.data?.count ?? 0} — ${ru.nav.notificationsCount.toLowerCase()}`}
        actions={
          <Button
            variant="secondary"
            icon={<CheckCheck size={16} />}
            disabled={!anyUnread || readAll.isPending}
            onClick={() => readAll.mutate()}
          >
            {ru.nav.readAll}
          </Button>
        }
      />

      <div className="player-toolbar">
        <Tabs
          label={ru.nav.notifications}
          value={unreadOnly ? 'unread' : 'all'}
          onChange={(value) => {
            setUnreadOnly(value === 'unread');
            setPage(1);
          }}
          items={[
            { id: 'all', label: ru.common.all },
            { id: 'unread', label: ru.pages.notifications.unread, count: unreadQuery.data?.count },
          ]}
        />
      </div>

      {query.isLoading ? (
        <PageSkeleton />
      ) : query.isError ? (
        <ErrorState error={query.error} onRetry={() => void query.refetch()} />
      ) : items.length === 0 ? (
        <EmptyState title={ru.player.common.noData} text={ru.player.catalog.emptyHint} icon={<Bell size={28} />} />
      ) : (
        <>
          <Card>
            <CardBody className="card__body--flush">
              <ul className="notification-list">
                {items.map((item) => {
                  const route = getNotificationRoute(item, { canAdmin: false });
                  const gameId = getNotificationGameId(item);
                  return (
                    <li key={item.id} className={`notification-list__item${item.isRead ? '' : ' notification-list__item--unread'}`}>
                      <button
                        type="button"
                        className="notification-list__button"
                        onClick={() => {
                          if (!item.isRead) readOne.mutate(item.id);
                          if (route) navigate(route);
                        }}
                        disabled={!route}
                        aria-label={gameId ? `${item.title} — открыть игру` : item.title}
                      >
                        <span className="notification-list__icon" aria-hidden="true">
                          <Bell size={16} />
                        </span>
                        <span className="notification-list__content">
                          <span className="notification-list__title-row">
                            <span className="notification-list__title">{item.title}</span>
                            <Badge tone="neutral">{item.type}</Badge>
                            {!item.isRead ? (
                              <span
                                role="button"
                                tabIndex={0}
                                className="link-button"
                                onClick={(event) => {
                                  event.stopPropagation();
                                  readOne.mutate(item.id);
                                }}
                                onKeyDown={(event) => {
                                  if (event.key === 'Enter' || event.key === ' ') {
                                    event.stopPropagation();
                                    readOne.mutate(item.id);
                                  }
                                }}
                              >
                                Отметить прочитанным
                              </span>
                            ) : null}
                          </span>
                          <span className="notification-list__text">{item.message}</span>
                          <span className="notification-list__time">
                            {formatDateTime(item.createdAt)}
                            {gameId ? <span className="notification-list__link"> · Открыть игру</span> : null}
                          </span>
                        </span>
                      </button>
                    </li>
                  );
                })}
              </ul>
            </CardBody>
          </Card>
          <Pagination
            page={query.data?.page ?? page}
            pageSize={query.data?.pageSize ?? PAGE_SIZE}
            totalCount={query.data?.totalCount ?? 0}
            totalPages={query.data?.totalPages ?? 1}
            onPageChange={setPage}
            pageSizeOptions={[PAGE_SIZE]}
          />
        </>
      )}
    </>
  );
}
