import type { Role, UserDto } from '@/api/types';

/** Роли, которым доступна панель администратора (ТЗ §18). */
export const ADMIN_PANEL_ROLES: readonly Role[] = ['Moderator', 'Administrator'];

export function hasRole(user: Pick<UserDto, 'roles'> | null | undefined, role: Role): boolean {
  return Boolean(user?.roles?.includes(role));
}

export function hasAnyRole(
  user: Pick<UserDto, 'roles'> | null | undefined,
  roles: readonly Role[],
): boolean {
  if (!user?.roles?.length) return false;
  return roles.some((role) => user.roles.includes(role));
}

export function isAdministrator(user: Pick<UserDto, 'roles'> | null | undefined): boolean {
  return hasRole(user, 'Administrator');
}

export function isModerator(user: Pick<UserDto, 'roles'> | null | undefined): boolean {
  return hasAnyRole(user, ADMIN_PANEL_ROLES);
}

/** Может ли пользователь войти в панель администратора. */
export function canAccessAdminPanel(user: Pick<UserDto, 'roles'> | null | undefined): boolean {
  return hasAnyRole(user, ADMIN_PANEL_ROLES);
}

/** Только Administrator: управление ролями, тарифами, справочниками и настройками. */
export function canManagePlatform(user: Pick<UserDto, 'roles'> | null | undefined): boolean {
  return isAdministrator(user);
}

/** Только Administrator: выдача/снятие ролей. */
export function canManageRoles(user: Pick<UserDto, 'roles'> | null | undefined): boolean {
  return isAdministrator(user);
}

/** Модератор и администратор: жалобы, блокировки, отмена игр, аудит. */
export function canModerate(user: Pick<UserDto, 'roles'> | null | undefined): boolean {
  return isModerator(user);
}
