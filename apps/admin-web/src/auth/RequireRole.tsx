import { Navigate, Outlet } from 'react-router-dom';
import type { Role } from '@/api/types';
import { ForbiddenPage } from '@/pages/ForbiddenPage';
import { hasAnyRole } from '@/lib/access';
import { useAuth } from './AuthContext';
import { BootScreen } from '@/components/layout/BootScreen';

/**
 * Гард по ролям: недостаточно прав — экран 403 внутри авторизованного layout
 * (backend всё равно проверяет доступ на каждом endpoint; UI лишь не вводит в заблуждение).
 */
export function RequireRole({ roles }: { roles: readonly Role[] }) {
  const { status, user } = useAuth();

  if (status === 'loading') return <BootScreen />;
  if (!user) return <Navigate to="/login" replace />;
  if (!hasAnyRole(user, roles)) return <ForbiddenPage />;
  return <Outlet />;
}
