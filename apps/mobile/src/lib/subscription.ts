import type { EntitlementUsageDto, MySubscriptionDto } from '@/api/types';
import { strings } from '@/i18n';

export const ENTITLEMENT_LABELS: Record<string, string> = {
  CREATE_GAME: strings.subscription.entitlementCreateGame,
  CREATE_RECURRING_GAME: strings.subscription.entitlementCreateRecurring,
  ADVANCED_SEARCH: strings.subscription.entitlementAdvancedSearch,
  ADVANCED_STATISTICS: strings.subscription.entitlementAdvancedStats,
};

export function getEntitlementLabel(code: string): string {
  return ENTITLEMENT_LABELS[code] ?? code;
}

/** Сервер может отдавать права в `entitlements` или `usage` — поддерживаем оба. */
export function getSubscriptionEntitlements(
  subscription: MySubscriptionDto | null | undefined,
): EntitlementUsageDto[] {
  if (!subscription) return [];
  const list = subscription.entitlements ?? subscription.usage ?? [];
  return Array.isArray(list) ? list : [];
}

export function findEntitlement(
  subscription: MySubscriptionDto | null | undefined,
  code: string,
): EntitlementUsageDto | null {
  return getSubscriptionEntitlements(subscription).find((item) => item.code === code) ?? null;
}

/** Учитывает лимит: limitValue == null — без ограничений. */
export function hasEntitlement(
  subscription: MySubscriptionDto | null | undefined,
  code: string,
): boolean {
  const entitlement = findEntitlement(subscription, code);
  if (!entitlement) return false;
  if (entitlement.limitValue === null || entitlement.limitValue === undefined) return true;
  const remaining = entitlement.remaining;
  if (typeof remaining === 'number') return remaining > 0;
  if (typeof entitlement.used === 'number') return entitlement.used < entitlement.limitValue;
  return entitlement.limitValue > 0;
}

export function canCreateGame(subscription: MySubscriptionDto | null | undefined): boolean {
  return hasEntitlement(subscription, 'CREATE_GAME');
}

export function canCreateTemplate(subscription: MySubscriptionDto | null | undefined): boolean {
  return hasEntitlement(subscription, 'CREATE_RECURRING_GAME');
}

export function getPlanDisplayName(subscription: MySubscriptionDto | null | undefined): string {
  const name = subscription?.planName?.trim();
  if (name) return name;
  const code = subscription?.planCode?.trim();
  if (code) return code;
  return strings.subscription.free;
}

export function isPremiumSubscription(subscription: MySubscriptionDto | null | undefined): boolean {
  const name = getPlanDisplayName(subscription).toLowerCase();
  return name.includes('premium') || canCreateGame(subscription);
}

export function isSubscriptionActive(subscription: MySubscriptionDto | null | undefined): boolean {
  const status = String(subscription?.status ?? '').toLowerCase();
  if (status.length === 0) return getSubscriptionEntitlements(subscription).length > 0;
  return status === 'active' || status === 'canceledatperiodend' || status === 'canceled';
}

export function formatEntitlementUsage(entitlement: EntitlementUsageDto): string {
  if (entitlement.limitValue === null || entitlement.limitValue === undefined) {
    return strings.subscription.unlimited;
  }
  const used = entitlement.used ?? 0;
  return strings.subscription.used(used, entitlement.limitValue);
}
