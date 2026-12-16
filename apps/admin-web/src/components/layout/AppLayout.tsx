import type { ReactNode } from 'react';
import { useEffect, useState } from 'react';
import { Outlet, useLocation } from 'react-router-dom';
import { ru } from '@/i18n';
import { Topbar } from './Topbar';
import { Sidebar } from './Sidebar';

const COLLAPSED_KEY = 'groupgame.admin.sidebarCollapsed';

export function AppLayout({ children }: { children?: ReactNode }) {
  const [collapsed, setCollapsed] = useState<boolean>(() => {
    try {
      return window.localStorage.getItem(COLLAPSED_KEY) === '1';
    } catch {
      return false;
    }
  });
  const [mobileOpen, setMobileOpen] = useState(false);
  const location = useLocation();

  useEffect(() => {
    try {
      window.localStorage.setItem(COLLAPSED_KEY, collapsed ? '1' : '0');
    } catch {
      // ignore
    }
  }, [collapsed]);

  // Навигация закрывает мобильное меню.
  useEffect(() => {
    setMobileOpen(false);
  }, [location.pathname]);

  return (
    <div
      className={[
        'app-shell',
        collapsed ? 'app-shell--collapsed' : '',
        mobileOpen ? 'app-shell--mobile-open' : '',
      ]
        .filter(Boolean)
        .join(' ')}
    >
      <Sidebar
        collapsed={collapsed}
        onToggleCollapsed={() => setCollapsed((value) => !value)}
        onNavigate={() => setMobileOpen(false)}
      />

      <button
        type="button"
        className="sidebar__backdrop"
        aria-label={ru.nav.closeMenu}
        onClick={() => setMobileOpen(false)}
      />

      <div className="main-area">
        <Topbar onMenuClick={() => setMobileOpen((value) => !value)} />
        <main className="page">
          {children ?? <Outlet />}
        </main>
      </div>
    </div>
  );
}
