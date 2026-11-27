import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import type { Role, UserDto } from '@/api/types';
import { AuthContext, type AuthContextValue } from '@/auth/AuthContext';
import { RequireAuth } from '@/auth/RequireAuth';
import { RequireRole } from '@/auth/RequireRole';
import { ru } from '@/i18n';

function makeUser(roles: Role[]): UserDto {
  return {
    id: 'user-1',
    email: 'test@groupgame.local',
    firstName: 'Тест',
    lastName: 'Тестов',
    photoUrl: null,
    cityId: null,
    cityName: null,
    accountStatus: 'Active',
    roles,
    preferredLanguage: 'ru',
    emailConfirmed: true,
    createdAt: '2026-01-01T00:00:00Z',
    attendanceRate: 1,
    noShowCount: 0,
    gamesPlayed: 0,
  };
}

function makeAuth(overrides: Partial<AuthContextValue> = {}): AuthContextValue {
  const user = overrides.user === undefined ? makeUser(['User', 'Moderator']) : overrides.user;
  const roles = user?.roles ?? [];
  return {
    status: 'authenticated',
    user,
    login: vi.fn(async () => user as UserDto),
    register: vi.fn(async () => user as UserDto),
    logout: vi.fn(async () => undefined),
    hasRole: (role: Role) => roles.includes(role),
    isAdministrator: roles.includes('Administrator'),
    isModerator: roles.includes('Moderator') || roles.includes('Administrator'),
    ...overrides,
  };
}

function renderGuarded(path: string, auth: AuthContextValue) {
  return render(
    <AuthContext.Provider value={auth}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/login" element={<div>login screen</div>} />
          <Route element={<RequireAuth />}>
            <Route path="/users" element={<div>users screen</div>} />
            <Route path="/complaints" element={<div>complaints screen</div>} />
            <Route element={<RequireRole roles={['Administrator']} />}>
              <Route path="/settings" element={<div>settings screen</div>} />
            </Route>
          </Route>
        </Routes>
      </MemoryRouter>
    </AuthContext.Provider>,
  );
}

describe('RequireAuth и RequireRole', () => {
  it('анонимного пользователя перенаправляет на /login', () => {
    renderGuarded('/users', makeAuth({ status: 'anonymous', user: null }));
    expect(screen.getByText('login screen')).toBeInTheDocument();
    expect(screen.queryByText('users screen')).not.toBeInTheDocument();
  });

  it('авторизованного пользователя пропускает к защищённому разделу', () => {
    renderGuarded('/users', makeAuth());
    expect(screen.getByText('users screen')).toBeInTheDocument();
  });

  it('показывает экран загрузки, пока сессия восстанавливается', () => {
    renderGuarded('/users', makeAuth({ status: 'loading', user: null }));
    expect(screen.getByRole('status')).toHaveTextContent(ru.common.loading);
  });

  it('модератору показывает 403 на административном разделе', () => {
    renderGuarded('/settings', makeAuth({ user: makeUser(['User', 'Moderator']) }));
    expect(screen.getByText(ru.nav.accessDeniedTitle)).toBeInTheDocument();
    expect(screen.queryByText('settings screen')).not.toBeInTheDocument();
  });

  it('администратора пропускает на административный раздел', () => {
    renderGuarded('/settings', makeAuth({ user: makeUser(['User', 'Administrator']) }));
    expect(screen.getByText('settings screen')).toBeInTheDocument();
  });

  it('модератора пропускает в общие разделы модерации', () => {
    renderGuarded('/complaints', makeAuth({ user: makeUser(['User', 'Moderator']) }));
    expect(screen.getByText('complaints screen')).toBeInTheDocument();
  });
});
