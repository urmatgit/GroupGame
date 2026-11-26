import type { EntitlementUsageDto, MySubscriptionDto, SubscriptionStatus } from '@/api/types';
import type { Tone } from '@/design/tokens';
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

// --- Статусы подписки -----------------------------------------------------------

const SUBSCRIPTION_STATUSES: SubscriptionStatus[] = [
  'Pending',
  'PendingApproval',
  'Active',
  'Suspended',
  'Cancelled',
  'Expired',
];

export function normalizeSubscriptionStatus(
  value: string | null | undefined,
): SubscriptionStatus | 'Unknown' {
  const raw = String(value ?? '').trim();
  if (raw.length === 0) return 'Unknown';
  const normalizedKey = raw.toLowerCase().replace(/[\s_-]/g, '');
  const match = SUBSCRIPTION_STATUSES.find(
    (status) => status.toLowerCase() === normalizedKey,
  );
  return match ?? 'Unknown';
}

export type SubscriptionStatusView = {
  label: string;
  hint: string;
  tone: Tone;
};

/** Pending — ждёт оплаты, PendingApproval — ждёт подтверждения администратором. */
export function getSubscriptionStatusView(
  status: string | null | undefined,
): SubscriptionStatusView {
  switch (normalizeSubscriptionStatus(status)) {
    case 'Pending':
      return {
        label: strings.subscription.statusPending,
        hint: strings.subscription.pendingHint,
        tone: 'warning',
      };
    case 'PendingApproval':
      return {
        label: strings.subscription.statusPendingApproval,
        hint: strings.subscription.pendingApprovalHint,
        tone: 'primary',
      };
    case 'Active':
      return {
        label: strings.subscription.statusActive,
        hint: strings.subscription.activeHint,
        tone: 'success',
      };
    case 'Suspended':
      return {
        label: strings.subscription.statusSuspended,
        hint: strings.subscription.suspendedHint,
        tone: 'danger',
      };
    case 'Cancelled':
      return {
        label: strings.subscription.statusCancelled,
        hint: strings.subscription.cancelledHint,
        tone: 'neutral',
      };
    case 'Expired':
      return {
        label: strings.subscription.statusExpired,
        hint: strings.subscription.expiredHint,
        tone: 'neutral',
      };
    default:
      return {
        label: strings.subscription.free,
        hint: strings.subscription.noActive,
        tone: 'neutral',
      };
  }
}

/** Активной считается только подписка в статусе Active (права уже выданы). */
export function isSubscriptionActive(
  subscription: MySubscriptionDto | null | undefined,
): boolean {
  return normalizeSubscriptionStatus(subscription?.status) === 'Active';
}

export function isSubscriptionPending(
  subscription: MySubscriptionDto | null | undefined,
): boolean {
  return normalizeSubscriptionStatus(subscription?.status) === 'Pending';
}

export function isSubscriptionAwaitingApproval(
  subscription: MySubscriptionDto | null | undefined,
): boolean {
  return normalizeSubscriptionStatus(subscription?.status) === 'PendingApproval';
}

export function isPremiumSubscription(subscription: MySubscriptionDto | null | undefined): boolean {
  const name = getPlanDisplayName(subscription).toLowerCase();
  return name.includes('premium') || canCreateGame(subscription);
}

export function formatEntitlementUsage(entitlement: EntitlementUsageDto): string {
  if (entitlement.limitValue === null || entitlement.limitValue === undefined) {
    return strings.subscription.unlimited;
  }
  const used = entitlement.used ?? 0;
  return strings.subscription.used(used, entitlement.limitValue);
}
