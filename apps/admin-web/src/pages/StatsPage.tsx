import { useQuery } from '@tanstack/react-query';
import { BarChart3, Flag, Gamepad2, RefreshCw, TrendingUp, Users, Wallet } from 'lucide-react';
import {
  Area,
  AreaChart,
  Bar,
  BarChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { adminApi } from '@/api/endpoints';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { Input, SelectField } from '@/components/ui/Field';
import { PageHeader } from '@/components/ui/PageHeader';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { StatCard } from '@/components/ui/StatCard';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { ru } from '@/i18n';
import { usePageTitle, usePersistentState } from '@/hooks/useUi';
import { formatDateShort, formatDayLabel, formatMoney, formatNumber, isoDateOffset, toDateInputValue } from '@/lib/format';

const TOOLTIP_STYLE = {
  borderRadius: 12,
  border: '1px solid #E2E8F0',
  boxShadow: '0 8px 24px rgba(15, 23, 42, 0.08)',
  fontSize: 12,
  padding: '8px 12px',
} as const;

export function StatsPage() {
  usePageTitle(ru.pages.stats.title);

  const [from, setFrom] = usePersistentState('admin.stats.from', isoDateOffset(-29));
  const [to, setTo] = usePersistentState('admin.stats.to', isoDateOffset(0));
  const [groupBy, setGroupBy] = usePersistentState<'day' | 'week'>('admin.stats.groupBy', 'day');

  const query = useQuery({
    queryKey: ['admin', 'stats', { from, to, groupBy }],
    queryFn: () => adminApi.stats({ from, to, groupBy }),
  });

  const applyQuickRange = (days: number) => {
    setFrom(isoDateOffset(-(days - 1)));
    setTo(isoDateOffset(0));
  };

  const applyCurrentMonth = () => {
    const now = new Date();
    setFrom(toDateInputValue(new Date(now.getFullYear(), now.getMonth(), 1)));
    setTo(toDateInputValue(now));
  };

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.stats.title}
        subtitle={ru.pages.stats.subtitle}
        actions={
          <Button
            variant="secondary"
            icon={<RefreshCw size={16} />}
            onClick={() => query.refetch()}
            loading={query.isFetching}
          >
            {ru.common.refresh}
          </Button>
        }
      />

      <Card>
        <CardHeader title={ru.pages.stats.quickRange} />
        <CardBody>
          <div className="filters" style={{ marginBottom: 0 }}>
            <div className="field filters__field">
              <label className="field__label" htmlFor="stats-from">
                {ru.pages.stats.periodFrom}
              </label>
              <Input
                id="stats-from"
                type="date"
                value={from}
                max={to}
                onChange={(event) => setFrom(event.target.value)}
              />
            </div>
            <div className="field filters__field">
              <label className="field__label" htmlFor="stats-to">
                {ru.pages.stats.periodTo}
              </label>
              <Input
                id="stats-to"
                type="date"
                value={to}
                min={from}
                onChange={(event) => setTo(event.target.value)}
              />
            </div>
            <SelectField
              className="filters__field"
              label={ru.pages.stats.groupBy}
              value={groupBy}
              onChange={(event) => setGroupBy(event.target.value === 'week' ? 'week' : 'day')}
              options={[
                { value: 'day', label: ru.pages.stats.groupByDay },
                { value: 'week', label: ru.pages.stats.groupByWeek },
              ]}
            />
            <div className="filters__actions">
              <Button variant="ghost" onClick={() => applyQuickRange(7)}>
                {ru.pages.stats.last7Days}
              </Button>
              <Button variant="ghost" onClick={() => applyQuickRange(30)}>
                {ru.pages.stats.last30Days}
              </Button>
              <Button variant="ghost" onClick={applyCurrentMonth}>
                {ru.pages.stats.thisMonth}
              </Button>
            </div>
          </div>
        </CardBody>
      </Card>

      {query.isLoading ? (
        <PageSkeleton />
      ) : query.error || !query.data ? (
        <Card>
          <CardBody>
            <ErrorState
              error={query.error}
              title={ru.pages.stats.loadError}
              onRetry={() => query.refetch()}
            />
          </CardBody>
        </Card>
      ) : (
        <>
          <div className="stat-grid">
            <StatCard
              label={ru.pages.stats.totalNewUsers}
              value={formatNumber(query.data.totals.newUsers)}
              icon={<Users size={20} />}
              tone="primary"
            />
            <StatCard
              label={ru.pages.stats.totalGamesCreated}
              value={formatNumber(query.data.totals.gamesCreated)}
              icon={<Gamepad2 size={20} />}
              tone="info"
            />
            <StatCard
              label={ru.pages.stats.totalComplaints}
              value={formatNumber(query.data.totals.complaints)}
              icon={<Flag size={20} />}
              tone="warning"
            />
            <StatCard
              label={ru.pages.stats.totalRevenue}
              value={formatMoney(query.data.totals.revenue, 'RUB')}
              icon={<Wallet size={20} />}
              tone="success"
            />
          </div>

          <div className="chart-grid">
            <Card>
              <CardHeader
                title={ru.pages.stats.chartTitle}
                subtitle={ru.pages.stats.chartHint}
                actions={
                  <span className="text-sm muted">
                    {ru.pages.stats.from} {formatDateShort(query.data.from)} {ru.pages.stats.to}{' '}
                    {formatDateShort(query.data.to)}
                  </span>
                }
              />
              <CardBody>
                {query.data.series.length === 0 ? (
                  <EmptyState
                    compact
                    icon={<BarChart3 size={24} />}
                    title={ru.pages.stats.noData}
                    text={ru.pages.stats.noDataText}
                  />
                ) : (
                  <div className="chart-box">
                    <ResponsiveContainer width="100%" height="100%">
                      <AreaChart
                        data={query.data.series}
                        margin={{ top: 8, right: 8, bottom: 0, left: -18 }}
                      >
                        <defs>
                          <linearGradient id="statsUsers" x1="0" y1="0" x2="0" y2="1">
                            <stop offset="0%" stopColor="#2563EB" stopOpacity={0.2} />
                            <stop offset="100%" stopColor="#2563EB" stopOpacity={0} />
                          </linearGradient>
                        </defs>
                        <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" vertical={false} />
                        <XAxis
                          dataKey="period"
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
                          name={ru.pages.stats.seriesUsers}
                          stroke="#2563EB"
                          strokeWidth={2}
                          fill="url(#statsUsers)"
                        />
                        <Area
                          type="monotone"
                          dataKey="games"
                          name={ru.pages.stats.seriesGames}
                          stroke="#16A34A"
                          strokeWidth={2}
                          fill="transparent"
                        />
                        <Area
                          type="monotone"
                          dataKey="complaints"
                          name={ru.pages.stats.seriesComplaints}
                          stroke="#F59E0B"
                          strokeWidth={2}
                          fill="transparent"
                        />
                      </AreaChart>
                    </ResponsiveContainer>
                  </div>
                )}
              </CardBody>
            </Card>

            <Card>
              <CardHeader
                title={ru.pages.stats.chartRevenue}
                actions={<TrendingUp size={18} className="muted" aria-hidden="true" />}
              />
              <CardBody>
                {query.data.series.length === 0 ? (
                  <EmptyState compact icon={<BarChart3 size={24} />} title={ru.pages.stats.noData} text="" />
                ) : (
                  <div className="chart-box chart-box--sm">
                    <ResponsiveContainer width="100%" height="100%">
                      <BarChart
                        data={query.data.series}
                        margin={{ top: 8, right: 8, bottom: 0, left: -18 }}
                      >
                        <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" vertical={false} />
                        <XAxis
                          dataKey="period"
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
                          width={48}
                        />
                        <Tooltip
                          contentStyle={TOOLTIP_STYLE}
                          labelFormatter={(label) => formatDateShort(String(label))}
                        />
                        <Bar
                          dataKey="revenue"
                          name={ru.pages.stats.chartRevenue}
                          fill="#2563EB"
                          radius={[6, 6, 0, 0]}
                        />
                      </BarChart>
                    </ResponsiveContainer>
                  </div>
                )}
              </CardBody>
            </Card>
          </div>
        </>
      )}
    </div>
  );
}
