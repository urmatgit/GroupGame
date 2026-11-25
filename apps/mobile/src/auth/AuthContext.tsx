import { useQueryClient } from '@tanstack/react-query';
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react';

import { setSessionExpiredHandler } from '@/api/client';
import { authApi, usersApi } from '@/api/endpoints';
import { tokenStorage } from '@/api/tokenStorage';
import type { AuthResponse, RegisterRequest, UserDto } from '@/api/types';

export type AuthStatus = 'loading' | 'authenticated' | 'unauthenticated';

export type AuthContextValue = {
  status: AuthStatus;
  user: UserDto | null;
  isAuthenticated: boolean;
  login: (email: string, password: string) => Promise<UserDto>;
  register: (payload: RegisterRequest) => Promise<UserDto>;
  logout: () => Promise<void>;
  logoutAll: () => Promise<void>;
  refreshUser: () => Promise<UserDto | null>;
  updateUser: (user: UserDto) => void;
};

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<AuthStatus>('loading');
  const [user, setUserState] = useState<UserDto | null>(null);
  const mountedRef = useRef(true);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  const clearSession = useCallback(async (): Promise<void> => {
    await tokenStorage.clearTokens();
    queryClient.clear();
    if (mountedRef.current) {
      setUserState(null);
      setStatus('unauthenticated');
    }
  }, [queryClient]);

  const restoreSession = useCallback(async (): Promise<void> => {
    const hasSession = await tokenStorage.hasSession();
    if (!hasSession) {
      if (mountedRef.current) setStatus('unauthenticated');
      return;
    }
    try {
      const me = await usersApi.me();
      if (!mountedRef.current) return;
      setUserState(me);
      setStatus('authenticated');
    } catch {
      await tokenStorage.clearTokens();
      if (!mountedRef.current) return;
      setUserState(null);
      setStatus('unauthenticated');
    }
  }, []);

  useEffect(() => {
    void restoreSession();
  }, [restoreSession]);

  useEffect(() => {
    setSessionExpiredHandler(() => {
      void clearSession();
    });
    return () => setSessionExpiredHandler(null);
  }, [clearSession]);

  const applyAuthResponse = useCallback(
    async (response: AuthResponse): Promise<UserDto> => {
      await tokenStorage.saveTokens(response.accessToken, response.refreshToken);
      queryClient.clear();
      if (mountedRef.current) {
        setUserState(response.user);
        setStatus('authenticated');
      }
      return response.user;
    },
    [queryClient],
  );

  const login = useCallback(
    async (email: string, password: string): Promise<UserDto> => {
      const response = await authApi.login({ email: email.trim(), password });
      return applyAuthResponse(response);
    },
    [applyAuthResponse],
  );

  const register = useCallback(
    async (payload: RegisterRequest): Promise<UserDto> => {
      const response = await authApi.register(payload);
      return applyAuthResponse(response);
    },
    [applyAuthResponse],
  );

  const logout = useCallback(async (): Promise<void> => {
    const refreshToken = await tokenStorage.getRefreshToken();
    if (refreshToken) {
      try {
        await authApi.logout(refreshToken);
      } catch {
        // даже если сервер недоступен — выходим локально
      }
    }
    await clearSession();
  }, [clearSession]);

  const logoutAll = useCallback(async (): Promise<void> => {
    try {
      await authApi.logoutAll();
    } finally {
      await clearSession();
    }
  }, [clearSession]);

  const refreshUser = useCallback(async (): Promise<UserDto | null> => {
    try {
      const me = await usersApi.me();
      if (mountedRef.current) setUserState(me);
      return me;
    } catch {
      return null;
    }
  }, []);

  const updateUser = useCallback((next: UserDto): void => {
    setUserState(next);
  }, []);

  const value = useMemo<AuthContextValue>(
    () => ({
      status,
      user,
      isAuthenticated: status === 'authenticated',
      login,
      register,
      logout,
      logoutAll,
      refreshUser,
      updateUser,
    }),
    [status, user, login, register, logout, logoutAll, refreshUser, updateUser],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) throw new Error('useAuth must be used within AuthProvider');
  return context;
}
