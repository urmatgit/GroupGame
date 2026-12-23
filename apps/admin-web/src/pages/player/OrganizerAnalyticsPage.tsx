import { useEffect, useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { BarChart3, CalendarRange, TrendingDown, TrendingUp, Users, Wallet } from 'lucide-react';
import { adminApi, playerApi } from '@/api/endpoints';
import type { OrganizerAnalyticsPointDto } from '@/api/types';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { PageHeader } from '@/components/ui/PageHeader';
import { buttonClassName } from '@/components/ui/Button';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { Button } from '@/components/ui/Button';
import { SelectField, TextField } from '@/components/ui/Field';
import { ru } from '@/i18n';
import { usePageTitle, usePersistentState } from '@/hooks/useUi';
import { formatDate, formatMoney } from '@/lib/format';

function isoDate(date: Date): string {
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${date.getFullYear()}-${month}-${day}`;
}

function daysAgo(days: number): string {
  const date = new Date();
  date.setDate(date.getDate() - days);
  return isoDate(date);
}

function shortDate(value: string): string {
  const [, month, day] = value.split('-');
  return day && month ? `${day}.${month}` : value;
}

type ChartPoint = OrganizerAnalyticsPointDto;

/** Столбчатая диаграмма: доход и расходы по дням. */
function FinanceChart({ points }: { points: ChartPoint[] }) {
  const width = 920;
  const height = 240;
  const pad = { left: 64, right: 16, top: 16, bottom: 34 };
  const max = Math.max(1, ...points.map((p) => Math.max(p.revenue, p.rentalExpenses)));
  const innerWidth = width - pad.left - pad.right;
  const innerHeight = height - pad.top - pad.bottom;
  const step = innerWidth / Math.max(points.length, 1);
  const barWidth = Math.max(2, Math.min(16, step * 0.28));
  const labelEvery = Math.max(1, Math.ceil(points.length / 10));
  const y = (value: number) => pad.top + innerHeight - (value / max) * innerHeight;

  return (
    <svg
      className="analytics-chart"
      viewBox={`0 0 ${width} ${height}`}
      role="img"
      aria-label={ru.player.analytics.financeChart}
    >
      {[0, 0.25, 0.5, 0.75, 1].map((ratio) => (
        <g key={ratio}>
          <line x1={pad.left} x2={width - pad.right} y1={y(max * ratio)} y2={y(max * ratio)} className="analytics-chart__grid" />
          <text x={pad.left - 8} y={y(max * ratio) + 4} textAnchor="end" className="analytics-chart__axis">
            {Math.round(max * ratio)}
          </text>
        </g>
      ))}
      {points.map((point, index) => {
        const x = pad.left + index * step + step / 2;
        return (
          <g key={point.date}>
            <rect x={x - barWidth - 1} y={y(point.revenue)} width={barWidth} height={y(0) - y(point.revenue)} rx={2} className="analytics-chart__bar analytics-chart__bar--revenue" />
            <rect x={x + 1} y={y(point.rentalExpenses)} width={barWidth} height={y(0) - y(point.rentalExpenses)} rx={2} className="analytics-chart__bar analytics-chart__bar--expense" />
            {index % labelEvery === 0 ? (
              <text x={x} y={height - 10} textAnchor="middle" className="analytics-chart__axis">
                {shortDate(point.date)}
              </text>
            ) : null}
          </g>
        );
      })}
    </svg>
  );
}

/** Диаграмма посещаемости: пришли / не оплатили / не пришли. */
function PlayersChart({ points }: { points: ChartPoint[] }) {
  const width = 920;
  const height = 200;
  const pad = { left: 48, right: 16, top: 12, bottom: 30 };
  const max = Math.max(1, ...points.map((p) => Math.max(p.paidPlayers, p.unpaidPlayers + p.noShow)));
  const innerWidth = width - pad.left - pad.right;
  const innerHeight = height - pad.top - pad.bottom;
  const step = innerWidth / Math.max(points.length, 1);
  const barWidth = Math.max(2, Math.min(18, step * 0.5));
  const y = (value: number) => pad.top + innerHeight - (value / max) * innerHeight;
  const labelEvery = Math.max(1, Math.ceil(points.length / 10));

  return (
    <svg className="analytics-chart" viewBox={`0 0 ${width} ${height}`} role="img" aria-label={ru.player.analytics.playersChart}>
      {[0, 0.5, 1].map((ratio) => (
        <g key={ratio}>
          <line x1={pad.left} x2={width - pad.right} y1={y(max * ratio)} y2={y(max * ratio)} className="analytics-chart__grid" />
          <text x={pad.left - 8} y={y(max * ratio) + 4} textAnchor="end" className="analytics-chart__axis">
            {Math.round(max * ratio)}
          </text>
        </g>
      ))}
      {points.map((point, index) => {
        const x = pad.left + index * step + step / 2;
        const paidHeight = y(0) - y(point.paidPlayers);
        const unpaidHeight = y(0) - y(point.unpaidPlayers);
        const noShowHeight = y(0) - y(point.noShow);
        return (
          <g key={point.date}>
            <rect x={x - barWidth / 2} y={y(point.paidPlayers)} width={barWidth} height={paidHeight} rx={2} className="analytics-chart__bar analytics-chart__bar--revenue" />
            <rect x={x - barWidth / 2} y={y(point.paidPlayers) - unpaidHeight} width={barWidth} height={unpaidHeight} rx={2} className="analytics-chart__bar analytics-chart__bar--unpaid" />
            <rect x={x - barWidth / 2} y={y(point.paidPlayers) - unpaidHeight - noShowHeight} width={barWidth} height={noShowHeight} rx={2} className="analytics-chart__bar analytics-chart__bar--expense" />
            {index % labelEvery === 0 ? (
              <text x={x} y={height - 8} textAnchor="middle" className="analytics-chart__axis">
                {shortDate(point.date)}
              </text>
            ) : null}
          </g>
        );
      })}
    </svg>
  );
}

/** Аналитика заработка организатора: доход, аренда, чистая прибыль и игроки за период. */
export function OrganizerAnalyticsPage({ adminMode = false }: { adminMode?: boolean }) {
  usePageTitle(ru.player.analytics.title);
  const [searchParams, setSearchParams] = useSearchParams();
  const analyticsKey = adminMode ? 'admin.analytics' : 'player.analytics';
  const [from, setFrom] = usePersistentState(`${analyticsKey}.from`, daysAgo(29));
  const [to, setTo] = usePersistentState(`${analyticsKey}.to`, isoDate(new Date()));
  const [selectedUserId, setSelectedUserId] = useState(adminMode ? searchParams.get('userId') ?? '' : '');
  const [userSearch, setUserSearch] = useState('');

  useEffect(() => {
    if (!adminMode) return;
    const fromUrl = searchParams.get('userId') ?? '';
    if (fromUrl !== selectedUserId) setSelectedUserId(fromUrl);
  }, [adminMode, searchParams, selectedUserId]);

  const subscriptionQuery = useQuery({
    queryKey: ['player', 'subscription'],
    queryFn: playerApi.subscriptions.me,
    enabled: !adminMode,
    staleTime: 60_000,
  });
  const hasPremium = (subscriptionQuery.data?.entitlements ?? []).some((item) => item.code === 'CREATE_GAME');

  const usersQuery = useQuery({
    queryKey: ['admin', 'analytics', 'users', userSearch],
    queryFn: () => adminApi.users.list({
      search: userSearch.trim() || undefined,
      page: 1,
      pageSize: 20,
    }),
    enabled: adminMode,
    staleTime: 30_000,
  });
  const selectedUserQuery = useQuery({
    queryKey: ['admin', 'analytics', 'selected-user', selectedUserId],
    queryFn: () => adminApi.users.get(selectedUserId),
    enabled: adminMode && Boolean(selectedUserId),
    staleTime: 60_000,
  });
  const selectedUser = selectedUserQuery.data?.user;

  const query = useQuery({
    queryKey: adminMode
      ? ['admin', 'analytics', selectedUserId, from, to]
      : ['player', 'analytics', from, to],
    queryFn: () => adminMode
      ? adminApi.analytics.forUser(selectedUserId, from, to)
      : playerApi.organizerAnalytics(from, to),
    enabled: adminMode ? Boolean(selectedUserId) : hasPremium,
    staleTime: 0,
    refetchOnMount: 'always',
    refetchOnWindowFocus: true,
  });

  const data = query.data;
  const presets = useMemo(
    () => [
      { days: 6, label: ru.player.analytics.period7 },
      { days: 29, label: ru.player.analytics.period30 },
      { days: 89, label: ru.player.analytics.period90 },
    ],
    [],
  );

  const applyPreset = (days: number) => {
    setFrom(daysAgo(days));
    setTo(isoDate(new Date()));
  };

  const chooseUser = (userId: string) => {
    setSelectedUserId(userId);
    const next = new URLSearchParams(searchParams);
    if (userId) next.set('userId', userId);
    else next.delete('userId');
    setSearchParams(next, { replace: true });
  };

  const adminUserOptions = useMemo(() => {
    const items = usersQuery.data?.items ?? [];
    const options = items.map((item) => ({
      value: item.id,
      label: `${item.firstName} ${item.lastName}`.trim() || item.email,
    }));
    if (selectedUser && !options.some((option) => option.value === selectedUser.id)) {
      options.unshift({
        value: selectedUser.id,
        label: `${selectedUser.firstName} ${selectedUser.lastName}`.trim() || selectedUser.email,
      });
    }
    return [{ value: '', label: ru.player.analytics.adminUserLabel }, ...options];
  }, [selectedUser, usersQuery.data]);

  const adminUserPicker = adminMode ? (
    <Card>
      <CardBody>
        <div className="analytics-filters">
          <TextField
            label={ru.player.analytics.adminUserSearch}
            value={userSearch}
            onChange={(e) => setUserSearch(e.target.value)}
          />
          <SelectField
            label={ru.player.analytics.adminUserLabel}
            value={selectedUserId}
            options={adminUserOptions}
            onChange={(e) => chooseUser(e.target.value)}
          />
        </div>
        {selectedUser ? (
          <div className="text-sm muted" style={{ marginTop: 8 }}>
            {selectedUser.email}
          </div>
        ) : null}
      </CardBody>
    </Card>
  ) : null;

  const header = (
    <PageHeader
      title={ru.player.analytics.title}
      subtitle={ru.player.analytics.subtitle}
      actions={
        <div className="row-gap">
          {presets.map((preset) => (
            <Button key={preset.days} variant="ghost" size="sm" onClick={() => applyPreset(preset.days)}>
              {preset.label}
            </Button>
          ))}
        </div>
      }
    />
  );

  if (adminMode) {
    if (!selectedUserId) {
      return (
        <>
          {header}
          {adminUserPicker}
          <Card>
            <CardBody>
              <EmptyState
                icon={<BarChart3 size={24} />}
                title={ru.player.analytics.adminSelectTitle}
                text={ru.player.analytics.adminSelectText}
              />
            </CardBody>
          </Card>
        </>
      );
    }
  } else {
    if (subscriptionQuery.isLoading) return <PageSkeleton />;
    if (!hasPremium) {
      return (
        <>
          <PageHeader title={ru.player.analytics.title} subtitle={ru.player.analytics.subtitle} />
          <Card>
            <CardBody>
              <EmptyState
                icon={<BarChart3 size={24} />}
                title={ru.player.analytics.premiumTitle}
                text={ru.player.analytics.premiumText}
                action={
                  <Link to="/play/subscription" className={buttonClassName({ variant: 'primary' })}>
                    {ru.player.analytics.premiumCta}
                  </Link>
                }
              />
            </CardBody>
          </Card>
        </>
      );
    }
  }
  if (query.isLoading) return <PageSkeleton />;
  if (query.isError) {
    return (
      <>
        {header}
        {adminUserPicker}
        <ErrorState error={query.error} onRetry={() => void query.refetch()} />
      </>
    );
  }
  if (!data) return null;
  const { totals } = data;
  const currency = data.currency || 'RUB';

  return (
    <>
      {header}
      {adminUserPicker}

      <Card>
        <CardBody>
          <div className="analytics-filters">
            <TextField type="date" label={ru.player.analytics.from} value={from} onChange={(e) => setFrom(e.target.value)} />
            <TextField type="date" label={ru.player.analytics.to} value={to} onChange={(e) => setTo(e.target.value)} />
            <Button variant="primary" icon={<CalendarRange size={16} />} onClick={() => void query.refetch()}>
              {ru.player.analytics.apply}
            </Button>
          </div>
        </CardBody>
      </Card>

      <div className="analytics-kpis">
        <Card className="analytics-kpi analytics-kpi--primary">
          <CardBody>
            <div className="analytics-kpi__label"><TrendingUp size={16} /> {ru.player.analytics.netProfit}</div>
            <div className="analytics-kpi__value">{formatMoney(totals.netProfit, currency)}</div>
            <div className="analytics-kpi__hint">{ru.player.analytics.netProfitHint}</div>
          </CardBody>
        </Card>
        <Card className="analytics-kpi">
          <CardBody>
            <div className="analytics-kpi__label"><Wallet size={16} /> {ru.player.analytics.revenue}</div>
            <div className="analytics-kpi__value">{formatMoney(totals.revenue, currency)}</div>
            <div className="analytics-kpi__hint">{ru.player.analytics.revenueHint}</div>
          </CardBody>
        </Card>
        <Card className="analytics-kpi">
          <CardBody>
            <div className="analytics-kpi__label"><TrendingDown size={16} /> {ru.player.analytics.expenses}</div>
            <div className="analytics-kpi__value">{formatMoney(totals.rentalExpenses, currency)}</div>
            <div className="analytics-kpi__hint">{ru.player.analytics.expensesHint}</div>
          </CardBody>
        </Card>
        <Card className="analytics-kpi">
          <CardBody>
            <div className="analytics-kpi__label"><Users size={16} /> {ru.player.analytics.players}</div>
            <div className="analytics-kpi__value">{totals.attendedPlayers}</div>
            <div className="analytics-kpi__hint">
              {ru.player.analytics.playersBreakdown.replace('{paid}', String(totals.paidPlayers)).replace('{unpaid}', String(totals.unpaidPlayers)).replace('{noShow}', String(totals.noShow))}
            </div>
          </CardBody>
        </Card>
      </div>

      <div className="analytics-mini">
        <Card><CardBody><span className="muted">{ru.player.analytics.gamesCompleted}</span><strong>{totals.gamesCompleted}</strong></CardBody></Card>
        <Card><CardBody><span className="muted">{ru.player.analytics.averageRevenue}</span><strong>{formatMoney(totals.averageRevenuePerGame, currency)}</strong></CardBody></Card>
        <Card><CardBody><span className="muted">{ru.player.analytics.noShow}</span><strong>{totals.noShow}</strong></CardBody></Card>
        <Card><CardBody><span className="muted">{ru.player.analytics.excused}</span><strong>{totals.excused}</strong></CardBody></Card>
      </div>

      {data.games.length === 0 ? (
        <Card>
          <CardBody>
            <EmptyState
              icon={<BarChart3 size={24} />}
              title={ru.player.analytics.emptyTitle}
              text={ru.player.analytics.emptyText}
            />
          </CardBody>
        </Card>
      ) : (
        <>
          <Card>
            <CardHeader title={ru.player.analytics.financeChart} />
            <CardBody>
              <div className="analytics-legend">
                <span><i className="analytics-legend__dot analytics-legend__dot--revenue" /> {ru.player.analytics.revenue}</span>
                <span><i className="analytics-legend__dot analytics-legend__dot--expense" /> {ru.player.analytics.expenses}</span>
              </div>
              <FinanceChart points={data.series} />
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.player.analytics.playersChart} />
            <CardBody>
              <div className="analytics-legend">
                <span><i className="analytics-legend__dot analytics-legend__dot--revenue" /> {ru.player.analytics.paidPlayers}</span>
                <span><i className="analytics-legend__dot analytics-legend__dot--unpaid" /> {ru.player.analytics.unpaidPlayers}</span>
                <span><i className="analytics-legend__dot analytics-legend__dot--expense" /> {ru.player.analytics.noShow}</span>
              </div>
              <PlayersChart points={data.series} />
            </CardBody>
          </Card>

          <Card>
            <CardHeader title={ru.player.analytics.gamesTable} subtitle={ru.player.analytics.gamesTableHint} />
            <CardBody flush>
              <div className="analytics-table-wrap">
                <table className="analytics-table">
                  <thead>
                    <tr>
                      <th>{ru.player.analytics.columnDate}</th>
                      <th>{ru.player.analytics.columnGame}</th>
                      <th>{ru.player.analytics.columnVenue}</th>
                      <th className="num">{ru.player.analytics.columnPlayers}</th>
                      <th className="num">{ru.player.analytics.columnPaid}</th>
                      <th className="num">{ru.player.analytics.columnUnpaid}</th>
                      <th className="num">{ru.player.analytics.columnNoShow}</th>
                      <th className="num">{ru.player.analytics.revenue}</th>
                      <th className="num">{ru.player.analytics.expenses}</th>
                      <th className="num">{ru.player.analytics.netProfit}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.games.map((game) => (
                      <tr key={game.gameId}>
                        <td>{formatDate(game.startDateTimeUtc)}</td>
                        <td>{game.name}</td>
                        <td>{game.venueName ?? '—'}</td>
                        <td className="num">{game.attendedPlayers}</td>
                        <td className="num">{game.paidPlayers}</td>
                        <td className="num">{game.unpaidPlayers}</td>
                        <td className="num">{game.noShow}</td>
                        <td className="num">{formatMoney(game.revenue, currency)}</td>
                        <td className="num">{game.rentalExpenses > 0 ? `−${formatMoney(game.rentalExpenses, currency)}` : '—'}</td>
                        <td className={`num ${game.netProfit < 0 ? 'analytics-negative' : 'analytics-positive'}`}>
                          {formatMoney(game.netProfit, currency)}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot>
                    <tr>
                      <td colSpan={3}>{ru.player.analytics.total}</td>
                      <td className="num">{totals.attendedPlayers}</td>
                      <td className="num">{totals.paidPlayers}</td>
                      <td className="num">{totals.unpaidPlayers}</td>
                      <td className="num">{totals.noShow}</td>
                      <td className="num">{formatMoney(totals.revenue, currency)}</td>
                      <td className="num">{formatMoney(totals.rentalExpenses, currency)}</td>
                      <td className="num">{formatMoney(totals.netProfit, currency)}</td>
                    </tr>
                  </tfoot>
                </table>
              </div>
            </CardBody>
          </Card>
        </>
      )}
    </>
  );
}
