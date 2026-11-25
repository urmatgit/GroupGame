import { useEffect, useMemo, useState } from 'react';
import { NavLink } from 'react-router-dom';
import {
  Ban,
  BarChart3,
  Bell,
  CalendarClock,
  ChevronsLeft,
  ChevronsRight,
  CreditCard,
  Flag,
  Gamepad2,
  LayoutDashboard,
  MapPin,
  ScrollText,
  Settings,
  Trophy,
  Users,
} from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
import { useQuery } from '@tanstack/react-query';
import { adminApi } from '@/api/endpoints';
import type { Role } from '@/api/types';
import { useAuth } from '@/auth/AuthContext';
import { ru } from '@/i18n';
import { cx } from '@/components/ui/Card';

interface NavItem {
  to: string;
  label: string;
  icon: LucideIcon;
  end?: boolean;
  roles?: Role[];
  badge?: 'newComplaints';
}

interface NavGroup {
  title: string;
  items: NavItem[];
}

const NAV_GROUPS: NavGroup[] = [
  {
    title: ru.nav.overview,
    items: [
      { to: '/', label: ru.nav.dashboard, icon: LayoutDashboard, end: true },
      { to: '/stats', label: ru.nav.stats, icon: BarChart3 },
    ],
  },
  {
    title: ru.nav.moderation,
    items: [
      { to: '/complaints', label: ru.nav.complaints, icon: Flag, badge: 'newComplaints' },
      { to: '/blacklist', label: ru.nav.blacklist, icon: Ban },
      { to: '/audit', label: ru.nav.audit, icon: ScrollText },
    ],
  },
  {
    title: ru.nav.community,
    items: [
      { to: '/users', label: ru.nav.users, icon: Users },
      { to: '/games', label: ru.nav.games, icon: Gamepad2 },
      { to: '/templates', label: ru.nav.templates, icon: CalendarClock },
    ],
  },
  {
    title: ru.nav.billing,
    items: [
      { to: '/subscriptions', label: ru.nav.subscriptions, icon: CreditCard, roles: ['Administrator'] },
    ],
  },
  {
    title: ru.nav.reference,
    items: [
      { to: '/sports', label: ru.nav.sports, icon: Trophy, roles: ['Administrator'] },
      { to: '/geography', label: ru.nav.geography, icon: MapPin, roles: ['Administrator'] },
    ],
  },
  {
    title: ru.nav.system,
    items: [
      { to: '/notifications', label: ru.nav.notifications, icon: Bell },
      { to: '/settings', label: ru.nav.settings, icon: Settings, roles: ['Administrator'] },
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

  const groups = useMemo(
    () =>
      NAV_GROUPS.map((group) => ({
        ...group,
        items: group.items.filter(
          (item) => !item.roles || !user || item.roles.some((role) => user.roles.includes(role)),
        ),
      })).filter((group) => group.items.length > 0),
    [user],
  );

  return (
    <aside className="sidebar" aria-label={ru.app.panel}>
      <div className="sidebar__brand">
        <div className="sidebar__logo" aria-hidden="true">
          GG
        </div>
        <div className="sidebar__brand-text">
          <span className="sidebar__brand-name">{ru.app.brand}</span>
          <span className="sidebar__brand-caption">{ru.app.panel}</span>
        </div>
      </div>

      <nav className="sidebar__nav">
        {groups.map((group) => (
          <div className="nav-group" key={group.title}>
            <div className="nav-group__title">{group.title}</div>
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
