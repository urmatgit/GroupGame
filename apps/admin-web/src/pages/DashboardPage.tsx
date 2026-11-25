import { Link, useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import {
  ArrowRight,
  BarChart3,
  BellRing,
  CreditCard,
  Flag,
  Gamepad2,
  RefreshCw,
  Users,
} from 'lucide-react';
import {
  Area,
  AreaChart,
  CartesianGrid,
  Cell,
  Pie,
  PieChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { adminApi } from '@/api/endpoints';
import { useAuth } from '@/auth/AuthContext';
import { Badge } from '@/components/ui/Badge';
import { Button, buttonClassName } from '@/components/ui/Button';
import { Card, CardBody, CardHeader, cx } from '@/components/ui/Card';
import { PageHeader } from '@/components/ui/PageHeader';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { StatCard } from '@/components/ui/StatCard';
import { ErrorState } from '@/components/ui/States';
import { ru } from '@/i18n';
import { formatDateShort, formatDayLabel, formatMoney, formatNumber } from '@/lib/format';
import { usePageTitle } from '@/hooks/useUi';

const CHART_COLORS = ['#DC2626', '#F59E0B', '#16A34A'];

const TOOLTIP_STYLE = {
  borderRadius: 12,
  border: '1px solid #E2E8F0',
  boxShadow: '0 8px 24px rgba(15, 23, 42, 0.08)',
  fontSize: 12,
  padding: '8px 12px',
} as const;

export function DashboardPage() {
  usePageTitle(ru.pages.dashboard.title);
  const navigate = useNavigate();
  const { isAdministrator } = useAuth();

  const { data, isLoading, error, refetch, isFetching, dataUpdatedAt } = useQuery({
    queryKey: ['admin', 'dashboard'],
    queryFn: adminApi.dashboard,
    refetchInterval: 120_000,
  });

  if (isLoading) {
    return (
      <div className="stack">
        <PageHeader title={ru.pages.dashboard.title} subtitle={ru.pages.dashboard.subtitle} />
        <PageSkeleton />
      </div>
    );
  }

  if (error || !data) {
    return (
      <div className="stack">
        <PageHeader title={ru.pages.dashboard.title} subtitle={ru.pages.dashboard.subtitle} />
        <Card>
          <CardBody>
            <ErrorState error={error} onRetry={() => refetch()} />
          </CardBody>
        </Card>
      </div>
    );
  }

  const complaintsDistribution = [
    { name: ru.statuses.complaint.New, value: data.complaints.new },
    { name: ru.statuses.complaint.InReview, value: data.complaints.inReview },
    { name: ru.statuses.complaint.Resolved, value: data.complaints.resolved },
  ].filter((item) => item.value > 0);

  const totalComplaints = complaintsDistribution.reduce((sum, item) => sum + item.value, 0);

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.dashboard.title}
        subtitle={ru.pages.dashboard.subtitle}
        actions={
          <>
            <Button
              variant="secondary"
              icon={<RefreshCw size={16} className={isFetching ? 'btn__spinner' : undefined} />}
              onClick={() => refetch()}
            >
              {ru.pages.dashboard.refresh}
            </Button>
            <Link to="/admin/complaints" className={buttonClassName({ variant: 'primary' })}>
              {ru.pages.dashboard.openQueue}
              <ArrowRight size={16} aria-hidden="true" />
            </Link>
          </>
        }
      />

      <div className="stat-grid">
        <StatCard
          label={ru.pages.dashboard.kpiUsers}
          value={formatNumber(data.users.total)}
          icon={<Users size={20} />}
          tone="primary"
          hint={
            <>
              <Badge tone="success">{formatNumber(data.users.newLast30Days)}</Badge>
              {ru.pages.dashboard.kpiUsersHint}
            </>
          }
        />
        <StatCard
          label={ru.pages.dashboard.kpiGames}
          value={formatNumber(data.games.total)}
          icon={<Gamepad2 size={20} />}
          tone="info"
          hint={
            <>
              <Badge tone="info">{formatNumber(data.games.open)}</Badge>
              {ru.statuses.game.Open}
            </>
          }
        />
        <StatCard
          label={ru.pages.dashboard.kpiComplaints}
          value={formatNumber(data.complaints.total)}
          icon={<Flag size={20} />}
          tone="warning"
          hint={
            <>
              <Badge tone="danger">{formatNumber(data.complaints.new + data.complaints.inReview)}</Badge>
              {ru.pages.dashboard.kpiComplaintsHint}
            </>
          }
        />
        <StatCard
          label={ru.pages.dashboard.kpiSubscriptions}
          value={formatNumber(data.subscriptions.active)}
          icon={<CreditCard size={20} />}
          tone="success"
          hint={
            <>
              <span>{ru.pages.dashboard.kpiSubscriptionsHint}</span>
              <strong style={{ color: 'var(--ink)' }}>{formatMoney(data.subscriptions.mrr, 'RUB')}</strong>
            </>
          }
        />
      </div>

      <div className="chart-grid">
        <Card>
          <CardHeader
            title={ru.pages.dashboard.chartActivity}
            subtitle={ru.pages.dashboard.chartActivityHint}
            actions={
              <span className="text-sm muted">
                {ru.pages.dashboard.updatedAt}: {formatDateShort(dataUpdatedAt ? new Date(dataUpdatedAt) : null)}
              </span>
            }
          />
          <CardBody>
            {data.trends.length === 0 ? (
              <div className="state-block state-block--compact">
                <div className="state-block__title">{ru.pages.dashboard.noTrends}</div>
                <p className="state-block__text">{ru.pages.dashboard.noTrendsText}</p>
              </div>
            ) : (
              <div className="chart-box">
                <ResponsiveContainer width="100%" height="100%">
                  <AreaChart data={data.trends} margin={{ top: 8, right: 8, bottom: 0, left: -18 }}>
                    <defs>
                      <linearGradient id="usersGradient" x1="0" y1="0" x2="0" y2="1">
                        <stop offset="0%" stopColor="#2563EB" stopOpacity={0.24} />
                        <stop offset="100%" stopColor="#2563EB" stopOpacity={0} />
                      </linearGradient>
                      <linearGradient id="gamesGradient" x1="0" y1="0" x2="0" y2="1">
                        <stop offset="0%" stopColor="#16A34A" stopOpacity={0.2} />
                        <stop offset="100%" stopColor="#16A34A" stopOpacity={0} />
                      </linearGradient>
                    </defs>
                    <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" vertical={false} />
                    <XAxis
                      dataKey="date"
                      tickLine={false}
                      axisLine={false}
                      tick={{ fontSize: 11, fill: '#64748B' }}
                      tickFormatter={(value: string) => formatDayLabel(value)}
                      minTickGap={24}
                    />
                    <YAxis
                      tickLine={false}
                      axisLine={false}
                      tick={{ fontSize: 11, fill: '#64748B' }}
                      allowDecimals={false}
                      width={40}
                    />
                    <Tooltip
                      contentStyle={TOOLTIP_STYLE}
                      labelFormatter={(label) => formatDateShort(String(label))}
                    />
                    <Area
                      type="monotone"
                      dataKey="users"
                      name={ru.pages.dashboard.seriesUsers}
                      stroke="#2563EB"
                      strokeWidth={2}
                      fill="url(#usersGradient)"
                    />
                    <Area
                      type="monotone"
                      dataKey="games"
                      name={ru.pages.dashboard.seriesGames}
                      stroke="#16A34A"
                      strokeWidth={2}
                      fill="url(#gamesGradient)"
                    />
                  </AreaChart>
                </ResponsiveContainer>
              </div>
            )}
          </CardBody>
        </Card>

        <Card>
          <CardHeader
            title={ru.pages.dashboard.chartComplaints}
            subtitle={ru.pages.dashboard.chartComplaintsHint}
          />
          <CardBody>
            {totalComplaints === 0 ? (
              <div className="state-block state-block--compact">
                <div className="state-block__title">{ru.common.empty}</div>
                <p className="state-block__text">{ru.pages.dashboard.chartComplaintsHint}</p>
              </div>
            ) : (
              <div className="chart-box chart-box--sm">
                <ResponsiveContainer width="100%" height="100%">
                  <PieChart>
                    <Pie
                      data={complaintsDistribution}
                      dataKey="value"
                      nameKey="name"
                      innerRadius={62}
                      outerRadius={92}
                      paddingAngle={3}
                      strokeWidth={0}
                    >
                      {complaintsDistribution.map((entry, index) => (
                        <Cell key={entry.name} fill={CHART_COLORS[index % CHART_COLORS.length]} />
                      ))}
                    </Pie>
                    <Tooltip contentStyle={TOOLTIP_STYLE} />
                  </PieChart>
                </ResponsiveContainer>
              </div>
            )}
            <div className="stack stack--sm" style={{ marginTop: 12 }}>
              {complaintsDistribution.map((item, index) => (
                <div className="row row--between" key={item.name}>
                  <span className="row" style={{ gap: 8 }}>
                    <span
                      style={{
                        width: 10,
                        height: 10,
                        borderRadius: 3,
                        background: CHART_COLORS[index % CHART_COLORS.length],
                      }}
                      aria-hidden="true"
                    />
                    <span className="text-sm">{item.name}</span>
                  </span>
                  <strong>{formatNumber(item.value)}</strong>
                </div>
              ))}
            </div>
          </CardBody>
        </Card>
      </div>

      <div className="split-grid">
        <Card>
          <CardHeader
            title={ru.pages.dashboard.openComplaints}
            subtitle={ru.pages.dashboard.openComplaintsText}
            actions={
              <Link to="/admin/complaints" className={buttonClassName({ variant: 'secondary', size: 'sm' })}>
                {ru.pages.dashboard.openQueue}
              </Link>
            }
          />
          <CardBody>
            <div className="detail-grid">
              <div className="detail-item">
                <div className="detail-item__label">{ru.statuses.complaint.New}</div>
                <div className="detail-item__value" style={{ fontSize: 28, fontWeight: 700 }}>
                  {formatNumber(data.complaints.new)}
                </div>
              </div>
              <div className="detail-item">
                <div className="detail-item__label">{ru.statuses.complaint.InReview}</div>
                <div className="detail-item__value" style={{ fontSize: 28, fontWeight: 700 }}>
                  {formatNumber(data.complaints.inReview)}
                </div>
              </div>
              <div className="detail-item">
                <div className="detail-item__label">{ru.statuses.game.Open}</div>
                <div className="detail-item__value" style={{ fontSize: 28, fontWeight: 700 }}>
                  {formatNumber(data.games.open)}
                </div>
              </div>
              <div className="detail-item">
                <div className="detail-item__label">{ru.pages.dashboard.statusBlocked}</div>
                <div className="detail-item__value" style={{ fontSize: 28, fontWeight: 700 }}>
                  {formatNumber(data.users.blocked)}
                </div>
              </div>
            </div>
          </CardBody>
        </Card>

        <Card>
          <CardHeader title={ru.pages.dashboard.quickActions} />
          <CardBody>
            <div className="stack stack--sm">
              <button
                type="button"
                className={cx('dropdown__item')}
                onClick={() => navigate('/admin/users')}
              >
                <Users size={18} aria-hidden="true" />
                {ru.pages.dashboard.quickUsers}
                <ArrowRight size={16} aria-hidden="true" style={{ marginLeft: 'auto' }} />
              </button>
              <button type="button" className="dropdown__item" onClick={() => navigate('/admin/games')}>
                <Gamepad2 size={18} aria-hidden="true" />
                {ru.pages.dashboard.quickGames}
                <ArrowRight size={16} aria-hidden="true" style={{ marginLeft: 'auto' }} />
              </button>
              <button
                type="button"
                className="dropdown__item"
                onClick={() => navigate('/admin/notifications')}
              >
                <BellRing size={18} aria-hidden="true" />
                {ru.pages.dashboard.quickBroadcast}
                <ArrowRight size={16} aria-hidden="true" style={{ marginLeft: 'auto' }} />
              </button>
              {isAdministrator ? (
                <button type="button" className="dropdown__item" onClick={() => navigate('/admin/stats')}>
                  <BarChart3 size={18} aria-hidden="true" />
                  {ru.nav.stats}
                  <ArrowRight size={16} aria-hidden="true" style={{ marginLeft: 'auto' }} />
                </button>
              ) : null}
            </div>
          </CardBody>
        </Card>
      </div>
    </div>
  );
}
