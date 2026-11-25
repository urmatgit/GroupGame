import type { BottomTabBarProps } from 'expo-router/js-tabs';
import {
  Bell,
  CalendarDays,
  House,
  Plus,
  UserRound,
  type LucideIcon,
} from 'lucide-react-native';
import { Pressable, StyleSheet, View } from 'react-native';

import { colors, radius, shadows, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { useUnreadNotificationsCount } from '@/hooks/queries';
import { strings } from '@/i18n';

type TabConfig = {
  label: string;
  icon: LucideIcon;
};

const TAB_CONFIG: Record<string, TabConfig> = {
  index: { label: strings.tabs.feed, icon: House },
  'my-games': { label: strings.tabs.myGames, icon: CalendarDays },
  create: { label: strings.tabs.create, icon: Plus },
  notifications: { label: strings.tabs.notifications, icon: Bell },
  profile: { label: strings.tabs.profile, icon: UserRound },
};

/** Кастомная нижняя навигация: сине-белая, тап ≥ 44px, бейдж непрочитанных. */
export function TabBar({ state, descriptors, navigateToTab, insets }: BottomTabBarProps) {
  const { data: unreadCount = 0 } = useUnreadNotificationsCount();

  return (
    <View style={[styles.container, { paddingBottom: Math.max(insets.bottom, spacing.xs) }]}>
      {state.routes.map((route, index) => {
        const config = TAB_CONFIG[route.name] ?? { label: route.name, icon: House };
        const options = descriptors[route.key]?.options;
        const title =
          typeof options?.title === 'string' && options.title.length > 0
            ? options.title
            : config.label;
        const focused = state.index === index;
        const isCreate = route.name === 'create';
        const showBadge = route.name === 'notifications' && unreadCount > 0;

        if (isCreate) {
          return (
            <Pressable
              key={route.key}
              onPress={() => navigateToTab(route.key)}
              accessibilityRole="tab"
              accessibilityLabel={title}
              accessibilityState={{ selected: focused }}
              style={styles.tab}
            >
              <View style={[styles.createButton, focused ? styles.createButtonFocused : null]}>
                <Plus size={26} color={colors.white} strokeWidth={2.6} />
              </View>
              <AppText variant="caption" color={colors.muted} numberOfLines={1}>
                {title}
              </AppText>
            </Pressable>
          );
        }

        const Icon = config.icon;
        return (
          <Pressable
            key={route.key}
            onPress={() => navigateToTab(route.key)}
            accessibilityRole="tab"
            accessibilityLabel={title}
            accessibilityState={{ selected: focused }}
            style={styles.tab}
          >
            <View style={styles.iconWrap}>
              <Icon
                size={22}
                color={focused ? colors.primary : colors.muted}
                strokeWidth={focused ? 2.4 : 2}
              />
              {showBadge ? (
                <View style={styles.badge}>
                  <AppText variant="caption" color={colors.white} style={styles.badgeText}>
                    {unreadCount > 99 ? '99+' : unreadCount}
                  </AppText>
                </View>
              ) : null}
            </View>
            <AppText
              variant="caption"
              color={focused ? colors.primary : colors.muted}
              weight={focused ? '600' : '500'}
              numberOfLines={1}
            >
              {title}
            </AppText>
          </Pressable>
        );
      })}
    </View>
  );
}

const styles = StyleSheet.create({
  container: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    backgroundColor: colors.surface,
    borderTopWidth: StyleSheet.hairlineWidth,
    borderTopColor: colors.line,
    paddingTop: spacing.sm,
    ...shadows.card,
  },
  tab: {
    flex: 1,
    minHeight: 48,
    alignItems: 'center',
    justifyContent: 'center',
    gap: 2,
    paddingVertical: spacing.xs,
  },
  iconWrap: {
    width: 44,
    height: 28,
    alignItems: 'center',
    justifyContent: 'center',
  },
  badge: {
    position: 'absolute',
    top: -4,
    right: 2,
    minWidth: 16,
    height: 16,
    borderRadius: 8,
    backgroundColor: colors.danger,
    alignItems: 'center',
    justifyContent: 'center',
    paddingHorizontal: 3,
  },
  badgeText: {
    fontSize: 9,
    lineHeight: 12,
    fontWeight: '700',
  },
  createButton: {
    width: 44,
    height: 44,
    borderRadius: radius.pill,
    backgroundColor: colors.primary,
    alignItems: 'center',
    justifyContent: 'center',
    marginTop: -14,
    borderWidth: 3,
    borderColor: colors.surface,
    ...shadows.floating,
  },
  createButtonFocused: {
    backgroundColor: colors.primaryDark,
  },
});
