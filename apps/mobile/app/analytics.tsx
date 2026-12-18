import { useQuery } from '@tanstack/react-query';
import { useRouter } from 'expo-router';
import { BarChart3, TrendingDown, TrendingUp, Users, Wallet } from 'lucide-react-native';
import { useMemo, useState } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { analyticsApi } from '@/api/endpoints';
import type { OrganizerAnalyticsPointDto } from '@/api/types';
import { AppText } from '@/components/ui/AppText';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { Chip, ChipRow } from '@/components/ui/Chip';
import { ScreenHeader } from '@/components/ui/Screen';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState, Notice } from '@/components/ui/States';
import { colors, spacing } from '@/design/tokens';
import { useMySubscription } from '@/hooks/queries';
import { strings } from '@/i18n';
import { formatDateShort, toDate, todayDateKey, addDaysToDateKey } from '@/lib/datetime';

function money(value: number, currency: string): string {
  const rounded = Math.round(value * 100) / 100;
  const formatted = new Intl.NumberFormat('ru-RU', { maximumFractionDigits: 0 }).format(Math.abs(rounded));
  const symbol = currency.toUpperCase() === 'RUB' ? '₽' : currency.toUpperCase();
  return `${rounded < 0 ? '−' : ''}${formatted} ${symbol}`;
}

function shortDate(value: string): string {
  const date = toDate(value);
  return Number.isNaN(date.getTime()) ? value : formatDateShort(date);
}

/** Мини-график: доход и аренда по дням. */
function FinanceBars({ points }: { points: OrganizerAnalyticsPointDto[] }) {
  const max = Math.max(1, ...points.map((point) => Math.max(point.revenue, point.rentalExpenses)));
  return (
    <View style={styles.chart}>
      {points.map((point, index) => (
        <View key={point.date} style={styles.chartColumn}>
          <View style={styles.chartBars}>
            <View
              style={[
                styles.chartBar,
                styles.chartBarRevenue,
                { height: Math.max(2, (point.revenue / max) * 86) },
              ]}
            />
            <View
              style={[
                styles.chartBar,
                styles.chartBarExpense,
                { height: Math.max(2, (point.rentalExpenses / max) * 86) },
              ]}
            />
          </View>
          {index % Math.max(1, Math.ceil(points.length / 5)) === 0 ? (
            <AppText variant="caption" color={colors.muted} numberOfLines={1} style={styles.chartLabel}>
              {shortDate(point.date)}
            </AppText>
          ) : (
            <View style={styles.chartLabel} />
          )}
        </View>
      ))}
    </View>
  );
}

/** Мини-график посещаемости: оплатили / не оплатили / не пришли. */
function PlayerBars({ points }: { points: OrganizerAnalyticsPointDto[] }) {
  const max = Math.max(1, ...points.map((point) => Math.max(point.paidPlayers, point.unpaidPlayers + point.noShow)));
  return (
    <View style={styles.chart}>
      {points.map((point, index) => (
        <View key={point.date} style={styles.chartColumn}>
          <View style={styles.chartBars}>
            <View style={[styles.chartBar, styles.chartBarRevenue, { height: Math.max(2, (point.paidPlayers / max) * 86) }]} />
            <View style={[styles.chartBar, styles.chartBarUnpaid, { height: Math.max(2, (point.unpaidPlayers / max) * 86) }]} />
            <View style={[styles.chartBar, styles.chartBarExpense, { height: Math.max(2, (point.noShow / max) * 86) }]} />
          </View>
          {index % Math.max(1, Math.ceil(points.length / 5)) === 0 ? (
            <AppText variant="caption" color={colors.muted} numberOfLines={1} style={styles.chartLabel}>
              {shortDate(point.date)}
            </AppText>
          ) : (
            <View style={styles.chartLabel} />
          )}
        </View>
      ))}
    </View>
  );
}

export default function AnalyticsScreen() {
  const router = useRouter();
  const [days, setDays] = useState(30);
  const subscriptionQuery = useMySubscription();
  const hasPremium = (subscriptionQuery.data?.entitlements ?? []).some((item) => item.code === 'CREATE_GAME');
  const to = todayDateKey();
  const from = addDaysToDateKey(to, -(days - 1));
  const query = useQuery({
    queryKey: ['organizer', 'analytics', from, to],
    queryFn: () => analyticsApi.organizer(from, to),
    enabled: hasPremium,
    staleTime: 0,
    refetchOnMount: 'always',
  });
  const chartPoints = useMemo(() => (query.data?.series ?? []).slice(-14), [query.data]);
  const currency = query.data?.currency ?? 'RUB';

  if (subscriptionQuery.isLoading) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.analytics.title} onBack={() => router.back()} />
        <View style={styles.skeletonWrap}><FormSkeleton /></View>
      </SafeAreaView>
    );
  }

  if (!hasPremium) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.analytics.title} onBack={() => router.back()} />
        <View style={styles.content}>
          <Notice tone="warning" message={strings.analytics.premiumText} />
          <Button label={strings.analytics.premiumCta} onPress={() => router.push('/subscription')} />
        </View>
      </SafeAreaView>
    );
  }

  if (query.isLoading) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.analytics.title} onBack={() => router.back()} />
        <View style={styles.skeletonWrap}><FormSkeleton /></View>
      </SafeAreaView>
    );
  }

  if (query.isError) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.analytics.title} onBack={() => router.back()} />
        <ErrorState error={query.error} onRetry={() => void query.refetch()} />
      </SafeAreaView>
    );
  }

  const data = query.data;
  if (!data) return null;
  const totals = data.totals;

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader title={strings.analytics.title} subtitle={strings.analytics.subtitle} onBack={() => router.back()} />
      <ScrollView contentContainerStyle={styles.content} showsVerticalScrollIndicator={false}>
        <ChipRow>
          {[
            { value: 7, label: strings.analytics.period7 },
            { value: 30, label: strings.analytics.period30 },
            { value: 90, label: strings.analytics.period90 },
          ].map((item) => (
            <Chip key={item.value} label={item.label} selected={days === item.value} onPress={() => setDays(item.value)} />
          ))}
        </ChipRow>
        <AppText variant="caption" color={colors.muted}>
          {shortDate(data.from)} — {shortDate(data.to)}
        </AppText>

        <Card style={styles.kpiPrimary}>
          <View style={styles.kpiLabelRow}>
            <TrendingUp size={16} color={colors.primary} />
            <AppText variant="bodySm" color={colors.muted}>{strings.analytics.netProfit}</AppText>
          </View>
          <AppText variant="h1">{money(totals.netProfit, currency)}</AppText>
          <AppText variant="caption" color={colors.muted}>{strings.analytics.netProfitHint}</AppText>
        </Card>

        <View style={styles.kpiRow}>
          <Card style={styles.kpiCard}>
            <View style={styles.kpiLabelRow}><Wallet size={14} color={colors.primary} /><AppText variant="caption" color={colors.muted}>{strings.analytics.revenue}</AppText></View>
            <AppText variant="h3">{money(totals.revenue, currency)}</AppText>
          </Card>
          <Card style={styles.kpiCard}>
            <View style={styles.kpiLabelRow}><TrendingDown size={14} color={colors.warning} /><AppText variant="caption" color={colors.muted}>{strings.analytics.expenses}</AppText></View>
            <AppText variant="h3">{money(totals.rentalExpenses, currency)}</AppText>
          </Card>
          <Card style={styles.kpiCard}>
            <View style={styles.kpiLabelRow}><Users size={14} color={colors.primary} /><AppText variant="caption" color={colors.muted}>{strings.analytics.players}</AppText></View>
            <AppText variant="h3">{totals.attendedPlayers}</AppText>
            <AppText variant="caption" color={colors.muted}>
              {strings.analytics.paidPlayers}: {totals.paidPlayers} · {strings.analytics.unpaidPlayers}: {totals.unpaidPlayers}
            </AppText>
          </Card>
        </View>

        <View style={styles.kpiRow}>
          <Card style={styles.kpiCard}>
            <AppText variant="caption" color={colors.muted}>{strings.analytics.gamesCompleted}</AppText>
            <AppText variant="h3">{totals.gamesCompleted}</AppText>
          </Card>
          <Card style={styles.kpiCard}>
            <AppText variant="caption" color={colors.muted}>{strings.analytics.averageRevenue}</AppText>
            <AppText variant="h3">{money(totals.averageRevenuePerGame, currency)}</AppText>
          </Card>
          <Card style={styles.kpiCard}>
            <AppText variant="caption" color={colors.muted}>{strings.analytics.noShow}</AppText>
            <AppText variant="h3">{totals.noShow}</AppText>
          </Card>
        </View>

        {data.games.length === 0 ? (
          <Card style={styles.card}>
            <EmptyState icon={BarChart3} title={strings.analytics.emptyTitle} message={strings.analytics.emptyText} />
          </Card>
        ) : (
          <>
            <Card style={styles.card}>
              <AppText variant="h3">{strings.analytics.financeChart}</AppText>
              <View style={styles.legend}>
                <View style={[styles.legendDot, { backgroundColor: colors.primary }]} /><AppText variant="caption" color={colors.muted}>{strings.analytics.revenue}</AppText>
                <View style={[styles.legendDot, { backgroundColor: colors.warning }]} /><AppText variant="caption" color={colors.muted}>{strings.analytics.expenses}</AppText>
              </View>
              <FinanceBars points={chartPoints} />
            </Card>

            <Card style={styles.card}>
              <AppText variant="h3">{strings.analytics.playersChart}</AppText>
              <View style={styles.legend}>
                <View style={[styles.legendDot, { backgroundColor: colors.primary }]} /><AppText variant="caption" color={colors.muted}>{strings.analytics.paidPlayers}</AppText>
                <View style={[styles.legendDot, { backgroundColor: '#94a3b8' }]} /><AppText variant="caption" color={colors.muted}>{strings.analytics.unpaidPlayers}</AppText>
                <View style={[styles.legendDot, { backgroundColor: colors.warning }]} /><AppText variant="caption" color={colors.muted}>{strings.analytics.noShow}</AppText>
              </View>
              <PlayerBars points={chartPoints} />
            </Card>

            <AppText variant="h3" style={styles.sectionTitle}>{strings.analytics.gamesTitle}</AppText>
            {data.games.map((game) => (
              <Card key={game.gameId} style={styles.gameCard}>
                <AppText variant="bodyStrong" numberOfLines={2}>{game.name}</AppText>
                <AppText variant="caption" color={colors.muted}>
                  {shortDate(game.startDateTimeUtc)} · {game.venueName ?? '—'}
                </AppText>
                <View style={styles.gameRow}>
                  <AppText variant="caption" color={colors.muted}>
                    {strings.analytics.players}: {game.attendedPlayers} · {strings.analytics.paidPlayers}: {game.paidPlayers} · {strings.analytics.unpaidPlayers}: {game.unpaidPlayers} · {strings.analytics.noShow}: {game.noShow}
                  </AppText>
                </View>
                <View style={styles.gameMoney}>
                  <View style={styles.moneyItem}>
                    <AppText variant="caption" color={colors.muted}>{strings.analytics.revenue}</AppText>
                    <AppText variant="bodyStrong">{money(game.revenue, currency)}</AppText>
                  </View>
                  <View style={styles.moneyItem}>
                    <AppText variant="caption" color={colors.muted}>{strings.analytics.expenses}</AppText>
                    <AppText variant="bodyStrong" color={colors.warning}>−{money(game.rentalExpenses, currency)}</AppText>
                  </View>
                  <View style={styles.moneyItem}>
                    <AppText variant="caption" color={colors.muted}>{strings.analytics.net}</AppText>
                    <AppText variant="bodyStrong" color={game.netProfit >= 0 ? colors.success : colors.danger}>
                      {money(game.netProfit, currency)}
                    </AppText>
                  </View>
                </View>
              </Card>
            ))}
          </>
        )}
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: colors.bg },
  content: { padding: spacing.md, gap: spacing.sm, paddingBottom: spacing.xxl },
  skeletonWrap: { padding: spacing.md },
  kpiPrimary: { gap: spacing.xxs, borderColor: colors.primary100, backgroundColor: colors.primary50 },
  kpiRow: { flexDirection: 'row', gap: spacing.xs },
  kpiCard: { flex: 1, gap: spacing.xxs, padding: spacing.sm },
  kpiLabelRow: { flexDirection: 'row', alignItems: 'center', gap: spacing.xxs },
  card: { gap: spacing.xs },
  chart: { flexDirection: 'row', alignItems: 'flex-end', justifyContent: 'space-between', gap: 2, marginTop: spacing.xs },
  chartColumn: { flex: 1, alignItems: 'center' },
  chartBars: { flexDirection: 'row', alignItems: 'flex-end', gap: 1, height: 90 },
  chartBar: { width: 5, borderTopLeftRadius: 2, borderTopRightRadius: 2 },
  chartBarRevenue: { backgroundColor: colors.primary },
  chartBarExpense: { backgroundColor: colors.warning },
  chartBarUnpaid: { backgroundColor: '#94a3b8' },
  chartLabel: { marginTop: 4, fontSize: 9 },
  legend: { flexDirection: 'row', alignItems: 'center', gap: spacing.xs, flexWrap: 'wrap' },
  legendDot: { width: 8, height: 8, borderRadius: 3 },
  sectionTitle: { marginTop: spacing.sm },
  gameCard: { gap: spacing.xxs },
  gameRow: { marginTop: spacing.xxs },
  gameMoney: { flexDirection: 'row', justifyContent: 'space-between', marginTop: spacing.xs },
  moneyItem: { gap: 2 },
});
