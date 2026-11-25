import { Check, Crown } from 'lucide-react-native';
import { StyleSheet, View } from 'react-native';

import type { SubscriptionPlanDto } from '@/api/types';
import { colors, radius, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { strings } from '@/i18n';
import { formatMoney } from '@/lib/datetime';

export type PlanCardProps = {
  plan: SubscriptionPlanDto;
  current?: boolean;
  onSelect?: () => void;
  busy?: boolean;
};

export function PlanCard({ plan, current = false, onSelect, busy = false }: PlanCardProps) {
  const periodLabel = plan.billingPeriod === 'Year' ? strings.subscription.perYear : strings.subscription.perMonth;
  const entitlements = Array.isArray(plan.entitlements) ? plan.entitlements : [];

  return (
    <View style={[styles.card, current ? styles.current : null]}>
      <View style={styles.header}>
        <View style={styles.headerText}>
          <View style={styles.nameRow}>
            <AppText variant="h2">{plan.name}</AppText>
            {current ? <Badge label={strings.subscription.current} tone="primary" icon={Crown} /> : null}
          </View>
          {plan.description ? (
            <AppText variant="bodySm" color={colors.muted}>
              {plan.description}
            </AppText>
          ) : null}
        </View>
        <View style={styles.priceBlock}>
          <AppText variant="h2" color={colors.primary}>
            {formatMoney(plan.priceAmount, plan.currency)}
          </AppText>
          <AppText variant="caption" color={colors.muted}>
            {periodLabel}
          </AppText>
        </View>
      </View>

      {entitlements.length > 0 ? (
        <View style={styles.entitlements}>
          {entitlements.map((entitlement) => (
            <View key={entitlement.code} style={styles.entitlementRow}>
              <Check size={16} color={colors.success} strokeWidth={2.6} />
              <AppText variant="bodySm" color={colors.inkSoft} style={styles.entitlementText}>
                {entitlement.name ?? entitlement.code}
                {typeof entitlement.limitValue === 'number' ? ` · до ${entitlement.limitValue}` : ''}
              </AppText>
            </View>
          ))}
        </View>
      ) : null}

      {!current && onSelect ? (
        <Button
          label={strings.subscription.choosePlan}
          onPress={onSelect}
          variant={plan.priceAmount > 0 ? 'primary' : 'secondary'}
          loading={busy}
        />
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  card: {
    backgroundColor: colors.surface,
    borderRadius: radius.xl,
    borderWidth: 1.5,
    borderColor: colors.line,
    padding: spacing.lg,
    gap: spacing.md,
  },
  current: {
    borderColor: colors.primary,
    backgroundColor: colors.primary50,
  },
  header: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    gap: spacing.md,
  },
  headerText: {
    flex: 1,
    gap: spacing.xs,
  },
  nameRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
    flexWrap: 'wrap',
  },
  priceBlock: {
    alignItems: 'flex-end',
  },
  entitlements: {
    gap: spacing.xs + 2,
  },
  entitlementRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
  },
  entitlementText: {
    flex: 1,
  },
});
