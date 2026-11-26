import { useEffect, useRef, useState } from 'react';
import type { FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  Bell,
  CheckCheck,
  LogOut,
  Menu,
  Search,
  ShieldCheck,
  UserRound,
} from 'lucide-react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { notificationsApi } from '@/api/endpoints';
import { useAuth } from '@/auth/AuthContext';
import { ru } from '@/i18n';
import { formatRelative } from '@/lib/format';
import { canAccessAdminPanel } from '@/lib/access';
import { getNotificationRoute } from '@/lib/notifications';
import { Avatar } from '@/components/ui/Avatar';
import { Badge } from '@/components/ui/Badge';
import { ConfirmDialog } from '@/components/ui/ConfirmDialog';
import { useToast } from '@/components/ui/Toast';
import { LanguageSwitcher } from './LanguageSwitcher';
import { ThemeSwitcher } from './ThemeSwitcher';

export function Topbar({ onMenuClick }: { onMenuClick: () => void }) {
  const { user, logout, isAdministrator, isModerator } = useAuth();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const toast = useToast();

  const [search, setSearch] = useState('');
  const [notificationsOpen, setNotificationsOpen] = useState(false);
  const [profileOpen, setProfileOpen] = useState(false);
  const [logoutOpen, setLogoutOpen] = useState(false);

  const notificationsRef = useRef<HTMLDivElement>(null);
  const profileRef = useRef<HTMLDivElement>(null);

  const { data: unread } = useQuery({
    queryKey: ['notifications', 'unread-count'],
    queryFn: notificationsApi.unreadCount,
    enabled: Boolean(user),
    refetchInterval: 60_000,
    retry: false,
  });

  const { data: latest } = useQuery({
    queryKey: ['notifications', 'latest'],
    queryFn: () => notificationsApi.list({ page: 1, pageSize: 5 }),
    enabled: Boolean(user) && notificationsOpen,
    retry: false,
  });

  const readAll = useMutation({
    mutationFn: notificationsApi.readAll,
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['notifications'] });
    },
  });

  const markRead = useMutation({
    mutationFn: (id: string) => notificationsApi.read(id),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['notifications'] });
    },
  });

  useEffect(() => {
    if (!notificationsOpen && !profileOpen) return;
    const handlePointerDown = (event: MouseEvent) => {
      const target = event.target as Node;
      if (notificationsOpen && !notificationsRef.current?.contains(target)) setNotificationsOpen(false);
      if (profileOpen && !profileRef.current?.contains(target)) setProfileOpen(false);
    };
    document.addEventListener('mousedown', handlePointerDown);
    return () => document.removeEventListener('mousedown', handlePointerDown);
  }, [notificationsOpen, profileOpen]);

  const unreadCount = unread?.count ?? 0;
  const canAdmin = canAccessAdminPanel(user);
  const notificationsPath = canAdmin ? '/admin/notifications' : '/play/notifications';

  const handleSearch = (event: FormEvent) => {
    event.preventDefault();
    const value = search.trim();
    // В админ-панели ищем по пользователям, в кабинете игрока — по каталогу игр.
    const target = canAdmin ? '/admin/users' : '/play';
    navigate(value ? `${target}?search=${encodeURIComponent(value)}` : target);
  };

  const handleLogout = async () => {
    await logout();
    setLogoutOpen(false);
    toast.info(ru.auth.logoutSuccess);
    navigate('/login', { replace: true });
  };

  const displayName = user ? `${user.firstName} ${user.lastName}`.trim() : '';
  const primaryRole = isAdministrator
    ? ru.statuses.role.Administrator
    : isModerator
      ? ru.statuses.role.Moderator
      : ru.statuses.role.User;

  return (
    <header className="topbar">
      <button
        type="button"
        className="icon-button topbar__menu"
        onClick={onMenuClick}
        aria-label={ru.nav.openMenu}
      >
        <Menu size={20} aria-hidden="true" />
      </button>

      <form className="topbar__search" role="search" onSubmit={handleSearch}>
        <Search size={17} className="topbar__search-icon" aria-hidden="true" />
        <input
          className="input"
          type="search"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
          placeholder={canAdmin ? ru.nav.searchPlaceholder : ru.player.catalog.searchPlaceholder}
          aria-label={canAdmin ? ru.nav.searchPlaceholder : ru.player.catalog.searchPlaceholder}
        />
      </form>

      <div className="topbar__spacer" />

      <div className="topbar__actions">
        <ThemeSwitcher />
        <LanguageSwitcher />
        <div className="dropdown" ref={notificationsRef}>
          <button
            type="button"
            className="icon-button"
            aria-label={ru.nav.notifications}
            aria-expanded={notificationsOpen}
            aria-haspopup="menu"
            onClick={() => {
              setNotificationsOpen((value) => !value);
              setProfileOpen(false);
            }}
          >
            <Bell size={20} aria-hidden="true" />
            {unreadCount > 0 ? (
              <span className="icon-button__dot" aria-label={`${unreadCount} непрочитанных`}>
                {unreadCount > 9 ? '9+' : unreadCount}
              </span>
            ) : null}
          </button>

          {notificationsOpen ? (
            <div className="dropdown__menu" role="menu" aria-label={ru.nav.notifications}>
              <div className="dropdown__header">
                <span>{ru.nav.notifications}</span>
                <button
                  type="button"
                  className="btn btn--ghost btn--sm"
                  onClick={() => readAll.mutate()}
                  disabled={unreadCount === 0 || readAll.isPending}
                >
                  <CheckCheck size={14} aria-hidden="true" />
                  {ru.nav.readAll}
                </button>
              </div>
              <div className="dropdown__divider" />
              {latest && latest.items.length > 0 ? (
                latest.items.map((item) => (
                  <button
                    key={item.id}
                    type="button"
                    role="menuitem"
                    className="notification-item"
                    onClick={() => {
                      if (!item.isRead) markRead.mutate(item.id);
                      setNotificationsOpen(false);
                      // Уведомление ведёт в карточку связанной игры (или другую связанную страницу).
                      const route = getNotificationRoute(item, { canAdmin });
                      if (route) navigate(route);
                    }}
                  >
                    {!item.isRead ? <span className="notification-item__unread" aria-hidden="true" /> : null}
                    <span style={{ minWidth: 0, flex: 1 }}>
                      <span className="notification-item__title" style={{ display: 'block' }}>
                        {item.title}
                      </span>
                      <span className="notification-item__text" style={{ display: 'block' }}>
                        {item.message}
                      </span>
                      <span className="notification-item__time" style={{ display: 'block' }}>
                        {formatRelative(item.createdAt)}
                      </span>
                    </span>
                  </button>
                ))
              ) : (
                <div className="notification-empty">{ru.common.empty}</div>
              )}
              <div className="dropdown__divider" />
              <button
                type="button"
                className="dropdown__item"
                onClick={() => {
                  setNotificationsOpen(false);
                  navigate(notificationsPath);
                }}
              >
                <Bell size={16} aria-hidden="true" />
                {ru.nav.notifications}
              </button>
            </div>
          ) : null}
        </div>

        <div className="dropdown" ref={profileRef}>
          <button
            type="button"
            className="profile-button"
            aria-label={ru.nav.profile}
            aria-expanded={profileOpen}
            aria-haspopup="menu"
            onClick={() => {
              setProfileOpen((value) => !value);
              setNotificationsOpen(false);
            }}
          >
            <Avatar firstName={user?.firstName} lastName={user?.lastName} />
            <span className="profile-button__text">
              <span className="profile-button__name">{displayName || ru.nav.profile}</span>
              <span className="profile-button__role">{primaryRole}</span>
            </span>
          </button>

          {profileOpen ? (
            <div className="dropdown__menu" role="menu" aria-label={ru.nav.profile}>
              <div style={{ padding: '10px 12px' }}>
                <div style={{ fontWeight: 600 }}>{displayName}</div>
                <div className="text-sm muted">{user?.email}</div>
                <div style={{ display: 'flex', gap: 6, marginTop: 8, flexWrap: 'wrap' }}>
                  {user?.roles.map((role) => (
                    <Badge key={role} tone={role === 'Administrator' ? 'danger' : role === 'Moderator' ? 'warning' : 'neutral'}>
                      {ru.statuses.role[role]}
                    </Badge>
                  ))}
                </div>
              </div>
              <div className="dropdown__divider" />
              <button
                type="button"
                role="menuitem"
                className="dropdown__item"
                onClick={() => {
                  setProfileOpen(false);
                  navigate('/play/profile');
                }}
              >
                <UserRound size={16} aria-hidden="true" />
                {ru.nav.playerProfile}
              </button>
              {canAdmin ? (
                <button
                  type="button"
                  role="menuitem"
                  className="dropdown__item"
                  onClick={() => {
                    setProfileOpen(false);
                    navigate('/admin/dashboard');
                  }}
                >
                  <ShieldCheck size={16} aria-hidden="true" />
                  {ru.nav.adminArea}
                </button>
              ) : null}
              {canAdmin ? (
                <button
                  type="button"
                  role="menuitem"
                  className="dropdown__item"
                  onClick={() => {
                    setProfileOpen(false);
                    navigate('/play');
                  }}
                >
                  <UserRound size={16} aria-hidden="true" />
                  {ru.nav.playerArea}
                </button>
              ) : null}
              <div className="dropdown__divider" />
              <button
                type="button"
                role="menuitem"
                className="dropdown__item dropdown__item--danger"
                onClick={() => {
                  setProfileOpen(false);
                  setLogoutOpen(true);
                }}
              >
                <LogOut size={16} aria-hidden="true" />
                {ru.auth.logout}
              </button>
            </div>
          ) : null}
        </div>
      </div>

      <ConfirmDialog
        open={logoutOpen}
        title={ru.auth.logoutConfirmTitle}
        description={ru.auth.logoutConfirmText}
        confirmLabel={ru.auth.logout}
        onConfirm={handleLogout}
        onClose={() => setLogoutOpen(false)}
        tone="primary"
      />
    </header>
  );
}
