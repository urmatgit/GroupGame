import type { ReactNode } from 'react';
import { Link, Outlet, useLocation } from 'react-router-dom';

import { LanguageSwitcher } from '@/components/layout/LanguageSwitcher';
import { ThemeSwitcher } from '@/components/layout/ThemeSwitcher';
import { ru } from '@/i18n';

/** Публичная оболочка гостевого режима: каталог и карточка игры без входа. */
export function GuestLayout({ children }: { children?: ReactNode }) {
  const location = useLocation();
  const from = `${location.pathname}${location.search}`;

  return (
    <div className="guest-shell">
      <header className="guest-header">
        <Link to="/" className="guest-header__brand">
          <span className="guest-header__logo" aria-hidden="true">GG</span>
          <span>
            <strong>Group Game</strong>
            <small>{ru.player.catalog.title}</small>
          </span>
        </Link>
        <div className="guest-header__actions">
          <LanguageSwitcher />
          <ThemeSwitcher />
          <Link to="/login" state={{ from }} className="btn btn--secondary btn--sm">
            {ru.auth.submit}
          </Link>
          <Link to="/register" state={{ from }} className="btn btn--primary btn--sm">
            {ru.auth.loginRegisterLink}
          </Link>
        </div>
      </header>
      <main className="guest-main">{children ?? <Outlet />}</main>
    </div>
  );
}
