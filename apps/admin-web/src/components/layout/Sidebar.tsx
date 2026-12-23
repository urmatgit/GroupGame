import { useEffect, useMemo, useState } from 'react';
import { NavLink } from 'react-router-dom';
import {
  Ban,
  BarChart3,
  Bell,
  CalendarClock,
  CalendarDays,
  ChevronsLeft,
  ChevronsRight,
  CreditCard,
  Flag,
  Gamepad2,
  Info,
  LayoutDashboard,
  MapPin,
  PlusCircle,
  ScrollText,
  Settings,
  ShieldCheck,
  Trophy,
  UserRound,
  Users,
} from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
import { useQuery } from '@tanstack/react-query';
import { adminApi, playerApi } from '@/api/endpoints';
import type { Role } from '@/api/types';
import { useAuth } from '@/auth/AuthContext';
import { canAccessAdminPanel } from '@/lib/access';
import { ru } from '@/i18n';
import { cx } from '@/components/ui/Card';

interface NavItem {
  to: string;
  label: string;
  icon: LucideIcon;
  end?: boolean;
  roles?: Role[];
  badge?: 'newComplaints';
  premiumOnly?: boolean;
}

interface NavGroup {
  /** Уникальный ключ группы (заголовки могут повторяться: «Сообщество» есть и у игрока, и у админа). */
  id: string;
  title: string;
  items: NavItem[];
  /** Группы админ-панели показываются только модераторам и администраторам. */
  adminOnly?: boolean;
}

/** Кабинет игрока — доступен любому авторизованному пользователю. */
const PLAYER_GROUPS: NavGroup[] = [
  {
    id: 'player-main',
    title: ru.nav.overview,
    items: [
      { to: '/play', label: ru.nav.catalog, icon: CalendarDays, end: true },
      { to: '/play/my-games', label: ru.nav.myGames, icon: Gamepad2 },
      { to: '/play/analytics', label: ru.nav.analytics, icon: BarChart3, premiumOnly: true },
      { to: '/play/create', label: ru.nav.createGame, icon: PlusCircle },
      { to: '/play/venues', label: ru.nav.myVenues, icon: MapPin },
    ],
  },
  {
    id: 'player-account',
    title: ru.nav.community,
    items: [
      { to: '/play/notifications', label: ru.nav.notifications, icon: Bell },
      { to: '/play/profile', label: ru.nav.playerProfile, icon: UserRound },
      { to: '/play/subscription', label: ru.nav.mySubscription, icon: CreditCard },
      { to: '/play/settings', label: ru.nav.playerSettings, icon: Settings },
    ],
  },
];

/** Панель администратора — те же разделы, что и раньше, но под /admin. */
const ADMIN_GROUPS: NavGroup[] = [
  {
    id: 'admin-overview',
    title: ru.nav.adminArea,
    adminOnly: true,
    items: [
      { to: '/admin/dashboard', label: ru.nav.dashboard, icon: LayoutDashboard },
      { to: '/admin/stats', label: ru.nav.stats, icon: BarChart3 },
    ],
  },
  {
    id: 'admin-moderation',
    title: ru.nav.moderation,
    adminOnly: true,
    items: [
      { to: '/admin/complaints', label: ru.nav.complaints, icon: Flag, badge: 'newComplaints' },
      { to: '/admin/blacklist', label: ru.nav.blacklist, icon: Ban },
      { to: '/admin/audit', label: ru.nav.audit, icon: ScrollText },
    ],
  },
  {
    id: 'admin-community',
    title: ru.nav.community,
    adminOnly: true,
    items: [
      { to: '/admin/users', label: ru.nav.users, icon: Users },
      { to: '/admin/games', label: ru.nav.games, icon: Gamepad2 },
      { to: '/admin/templates', label: ru.nav.templates, icon: CalendarClock },
      { to: '/admin/analytics', label: ru.nav.analytics, icon: BarChart3, roles: ['Administrator'] },
    ],
  },
  {
    id: 'admin-billing',
    title: ru.nav.billing,
    adminOnly: true,
    items: [
      { to: '/admin/subscriptions', label: ru.nav.subscriptions, icon: CreditCard, roles: ['Administrator'] },
    ],
  },
  {
    id: 'admin-reference',
    title: ru.nav.reference,
    adminOnly: true,
    items: [
      { to: '/admin/sports', label: ru.nav.sports, icon: Trophy, roles: ['Administrator'] },
      { to: '/admin/geography', label: ru.nav.geography, icon: MapPin, roles: ['Administrator'] },
    ],
  },
  {
    id: 'admin-system',
    title: ru.nav.system,
    adminOnly: true,
    items: [
      { to: '/admin/notifications', label: ru.nav.notifications, icon: Bell },
      { to: '/admin/settings', label: ru.nav.settings, icon: Settings, roles: ['Administrator'] },
      { to: '/admin/system-info', label: ru.nav.systemInfo, icon: Info, roles: ['Administrator'] },
    ],
  },
];

export interface SidebarProps {
  collapsed: boolean;
  onToggleCollapsed: () => void;
  onNavigate: () => void;
}

export function Sidebar({ collapsed, onToggleCollapsed, onNavigate }: SidebarProps) {
  const { user, isModerator } = useAuth();
  const [newComplaints, setNewComplaints] = useState(0);
  const canAdmin = canAccessAdminPanel(user);

  const { data: subscription } = useQuery({
    queryKey: ['player', 'subscription'],
    queryFn: playerApi.subscriptions.me,
    enabled: Boolean(user),
    staleTime: 60_000,
    retry: false,
  });
  const hasPremium = (subscription?.entitlements ?? []).some((item) => item.code === 'CREATE_GAME');

  const { data: complaints } = useQuery({
    queryKey: ['complaints', 'new-count'],
    queryFn: () => adminApi.complaints.list({ status: 'New', pageSize: 1 }),
    enabled: isModerator,
    staleTime: 60_000,
    retry: false,
  });

  useEffect(() => {
    if (complaints) setNewComplaints(complaints.totalCount);
  }, [complaints]);

  const groups = useMemo(() => {
    const all: NavGroup[] = canAdmin ? [...PLAYER_GROUPS, ...ADMIN_GROUPS] : PLAYER_GROUPS;
    return all
      .map((group) => ({
        ...group,
        items: group.items.filter(
          (item) =>
            (!item.premiumOnly || hasPremium) &&
            (!item.roles || !user || item.roles.some((role) => user.roles.includes(role))),
        ),
      }))
      .filter((group) => group.items.length > 0 && (!group.adminOnly || canAdmin));
  }, [canAdmin, user, hasPremium]);

  return (
    <aside className="sidebar" aria-label={ru.app.panel}>
      <div className="sidebar__brand">
        <div className="sidebar__logo" aria-hidden="true">
          <img src="/brand/logo-64.png" alt="" />
        </div>
        <div className="sidebar__brand-text">
          <span className="sidebar__brand-name">{ru.app.brand}</span>
          <span className="sidebar__brand-caption">{canAdmin ? ru.app.panel : ru.nav.playerArea}</span>
        </div>
      </div>

      <nav className="sidebar__nav">
        {groups.map((group) => (
          <div className="nav-group" key={group.id}>
            <div className="nav-group__title">
              {group.adminOnly ? (
                <span className="nav-group__title-icon">
                  <ShieldCheck size={12} aria-hidden="true" /> {group.title}
                </span>
              ) : (
                group.title
              )}
            </div>
            <div className="nav-group__items">
              {group.items.map((item) => {
                const Icon = item.icon;
                const badge = item.badge === 'newComplaints' && newComplaints > 0 ? newComplaints : null;
                return (
                  <NavLink
                    key={item.to}
                    to={item.to}
                    end={item.end}
                    className={({ isActive }) => cx('nav-item', isActive && 'nav-item--active')}
                    onClick={onNavigate}
                    title={collapsed ? item.label : undefined}
                    aria-label={item.label}
                  >
                    <Icon size={19} className="nav-item__icon" aria-hidden="true" />
                    <span className="nav-item__label">{item.label}</span>
                    {badge ? (
                      <span className="nav-item__badge" aria-label={`${badge} новых жалоб`}>
                        {badge > 99 ? '99+' : badge}
                      </span>
                    ) : null}
                  </NavLink>
                );
              })}
            </div>
          </div>
        ))}
      </nav>

      <div className="sidebar__footer">
        <button
          type="button"
          className="sidebar__collapse"
          onClick={onToggleCollapsed}
          aria-label={collapsed ? ru.nav.expand : ru.nav.collapse}
        >
          {collapsed ? <ChevronsRight size={18} aria-hidden="true" /> : <ChevronsLeft size={18} aria-hidden="true" />}
          <span className="sidebar__footer-text">{ru.nav.collapse}</span>
        </button>
      </div>
    </aside>
  );
}
