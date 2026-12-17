import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import type { ReactNode } from 'react';
import {
  AUTH_EXPIRED_EVENT,
  authApi,
  clearTokens,
  hasStoredSession,
  setTokens,
} from '@/api/client';
import type { LoginRequest, RegisterRequest, Role, UserDto } from '@/api/types';
import { playerApi } from '@/api/endpoints';
import { getLocale, hasStoredLocale } from '@/i18n';
import { hasRole as userHasRole } from '@/lib/access';

export type AuthStatus = 'loading' | 'authenticated' | 'anonymous';

export interface AuthContextValue {
  status: AuthStatus;
  user: UserDto | null;
  login: (credentials: LoginRequest) => Promise<UserDto>;
  register: (payload: RegisterRequest) => Promise<UserDto>;
  logout: () => Promise<void>;
  refreshUser?: () => Promise<UserDto>;
  hasRole: (role: Role) => boolean;
  isAdministrator: boolean;
  isModerator: boolean;
}

export const AuthContext = createContext<AuthContextValue | null>(null);

/**
 * Язык, выбранный на странице входа, сохраняется в браузере. После входа переносим его в профиль,
 * чтобы сервер локализовал уведомления на том же языке, что и интерфейс.
 */
async function syncPreferredLanguage(user: UserDto): Promise<void> {
  const locale = getLocale();
  if (!hasStoredLocale() || user.preferredLanguage === locale) return;
  try {
    await playerApi.updateMe({ preferredLanguage: locale });
  } catch {
    // смена языка не должна мешать входу; повторится при следующем переключении
  }
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [status, setStatus] = useState<AuthStatus>('loading');
  const [user, setUser] = useState<UserDto | null>(null);

  useEffect(() => {
    let cancelled = false;

    async function bootstrap() {
      // Access-токен живёт в памяти и теряется при перезагрузке, поэтому сессия восстанавливается
      // по refresh-токену из localStorage.
      if (!hasStoredSession()) {
        if (!cancelled) setStatus('anonymous');
        return;
      }
      try {
        const tokens = await authApi.refresh();
        if (cancelled) return;
        void syncPreferredLanguage(tokens.user);
        setUser(tokens.user);
        setStatus('authenticated');
      } catch {
        if (cancelled) return;
        setUser(null);
        setStatus('anonymous');
      }
    }

    void bootstrap();
    return () => {
      cancelled = true;
    };
  }, []);

  useEffect(() => {
    const handleExpired = () => {
      setUser(null);
      setStatus('anonymous');
    };
    window.addEventListener(AUTH_EXPIRED_EVENT, handleExpired);
    return () => window.removeEventListener(AUTH_EXPIRED_EVENT, handleExpired);
  }, []);

  const login = useCallback(async (credentials: LoginRequest): Promise<UserDto> => {
    const tokens = await authApi.login(credentials);
    setTokens(tokens);
    void syncPreferredLanguage(tokens.user);
    setUser(tokens.user);
    setStatus('authenticated');
    return tokens.user;
  }, []);

  const register = useCallback(async (payload: RegisterRequest): Promise<UserDto> => {
    const tokens = await authApi.register(payload);
    setTokens(tokens);
    void syncPreferredLanguage(tokens.user);
    setUser(tokens.user);
    setStatus('authenticated');
    return tokens.user;
  }, []);

  const refreshUser = useCallback(async (): Promise<UserDto> => {
    const tokens = await authApi.refresh();
    setUser(tokens.user);
    return tokens.user;
  }, []);

  const logout = useCallback(async (): Promise<void> => {
    try {
      await authApi.logout();
    } catch {
      // logout должен завершаться локально, даже если сервер недоступен
    } finally {
      clearTokens();
      setUser(null);
      setStatus('anonymous');
    }
  }, []);

  const value = useMemo<AuthContextValue>(
    () => ({
      status,
      user,
      login,
      register,
      logout,
      refreshUser,
      hasRole: (role: Role) => userHasRole(user, role),
      isAdministrator: Boolean(user?.roles.includes('Administrator')),
      isModerator: Boolean(
        user?.roles.includes('Administrator') || user?.roles.includes('Moderator'),
      ),
    }),
    [status, user, login, register, logout],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) throw new Error('useAuth должен использоваться внутри AuthProvider');
  return context;
}
