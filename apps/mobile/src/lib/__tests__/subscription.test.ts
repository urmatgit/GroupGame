import type { MySubscriptionDto } from '@/api/types';
import {
  formatEntitlementUsage,
  getPlanDisplayName,
  getSubscriptionEntitlements,
  getSubscriptionStatusView,
  hasEntitlement,
  isPremiumSubscription,
  isSubscriptionActive,
  isSubscriptionAwaitingApproval,
  isSubscriptionPending,
  normalizeSubscriptionStatus,
} from '@/lib/subscription';

function subscription(overrides: Partial<MySubscriptionDto> = {}): MySubscriptionDto {
  return {
    planCode: 'premium',
    planName: 'Premium',
    status: 'Active',
    entitlements: [
      { code: 'CREATE_GAME', name: 'Создание игр', limitValue: 5, used: 1, remaining: 4 },
      { code: 'CREATE_RECURRING_GAME', name: 'Повторяющиеся игры', limitValue: null },
    ],
    ...overrides,
  };
}

describe('подписка и entitlements', () => {
  it('активной считает только подписку в статусе Active', () => {
    expect(isSubscriptionActive(subscription({ status: 'Active' }))).toBe(true);
    expect(isSubscriptionActive(subscription({ status: 'Pending' }))).toBe(false);
    expect(isSubscriptionActive(subscription({ status: 'PendingApproval' }))).toBe(false);
    expect(isSubscriptionActive(subscription({ status: 'Suspended' }))).toBe(false);
    expect(isSubscriptionActive(subscription({ status: 'Expired' }))).toBe(false);
    expect(isSubscriptionActive(null)).toBe(false);
  });

  it('распознаёт ожидающие статусы оплаты', () => {
    expect(isSubscriptionPending(subscription({ status: 'Pending' }))).toBe(true);
    expect(isSubscriptionAwaitingApproval(subscription({ status: 'PendingApproval' }))).toBe(
      true,
    );
    expect(isSubscriptionPending(subscription({ status: 'Active' }))).toBe(false);
    expect(normalizeSubscriptionStatus('pendingapproval')).toBe('PendingApproval');
    expect(normalizeSubscriptionStatus('active')).toBe('Active');
    expect(normalizeSubscriptionStatus('nonsense')).toBe('Unknown');
  });

  it('даёт подпись, пояснение и tone для статусов подписки', () => {
    expect(getSubscriptionStatusView('Pending')).toMatchObject({
      label: 'Ожидает оплаты',
      tone: 'warning',
    });
    expect(getSubscriptionStatusView('PendingApproval')).toMatchObject({
      label: 'Ожидает подтверждения администратора',
      tone: 'primary',
    });
    expect(getSubscriptionStatusView('Active')).toMatchObject({
      label: 'Активна',
      tone: 'success',
    });
    expect(getSubscriptionStatusView('Expired').tone).toBe('neutral');
  });

  it('учитывает лимиты прав', () => {
    const sub = subscription();
    expect(hasEntitlement(sub, 'CREATE_GAME')).toBe(true);
    expect(hasEntitlement(sub, 'CREATE_RECURRING_GAME')).toBe(true);
    expect(hasEntitlement(sub, 'ADVANCED_SEARCH')).toBe(false);
    expect(hasEntitlement(null, 'CREATE_GAME')).toBe(false);

    expect(
      hasEntitlement(
        subscription({
          entitlements: [{ code: 'CREATE_GAME', limitValue: 1, used: 1, remaining: 0 }],
        }),
        'CREATE_GAME',
      ),
    ).toBe(false);
    expect(
      hasEntitlement(subscription({ entitlements: [{ code: 'CREATE_GAME', limitValue: 0 }] }), 'CREATE_GAME'),
    ).toBe(false);
  });

  it('читает права из entitlements или usage и форматирует использование', () => {
    expect(getSubscriptionEntitlements(subscription()).length).toBe(2);
    const usageSub = subscription({
      entitlements: undefined,
      usage: [{ code: 'CREATE_GAME', limitValue: 10, used: 3 }],
    });
    expect(getSubscriptionEntitlements(usageSub)).toHaveLength(1);
    expect(formatEntitlementUsage({ code: 'CREATE_GAME', limitValue: null })).toBe(
      'Без ограничений',
    );
    expect(formatEntitlementUsage({ code: 'CREATE_GAME', limitValue: 10, used: 3 })).toBe(
      'Использовано 3 из 10',
    );
  });

  it('определяет название тарифа и premium-доступ', () => {
    expect(getPlanDisplayName(subscription())).toBe('Premium');
    expect(getPlanDisplayName(subscription({ planName: null, planCode: null }))).toBe('Free');
    expect(isPremiumSubscription(subscription())).toBe(true);
    expect(
      isPremiumSubscription(subscription({ planName: 'Free', entitlements: [] })),
    ).toBe(false);
  });
});
