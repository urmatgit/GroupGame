import { describe, expect, it } from 'vitest';
import type { UserDto } from '@/api/types';
import {
  canAccessAdminPanel,
  canManageRoles,
  canModerate,
  hasAnyRole,
  hasRole,
  isAdministrator,
  isModerator,
} from '@/lib/access';

const moderator: Pick<UserDto, 'roles'> = { roles: ['User', 'Moderator'] };
const administrator: Pick<UserDto, 'roles'> = { roles: ['User', 'Administrator'] };
const player: Pick<UserDto, 'roles'> = { roles: ['User'] };

describe('ролевая модель админ-панели', () => {
  it('проверяет наличие конкретной роли', () => {
    expect(hasRole(moderator, 'Moderator')).toBe(true);
    expect(hasRole(administrator, 'Moderator')).toBe(false);
    expect(hasRole(null, 'User')).toBe(false);
  });

  it('проверяет любую из ролей', () => {
    expect(hasAnyRole(moderator, ['Moderator', 'Administrator'])).toBe(true);
    expect(hasAnyRole(player, ['Moderator', 'Administrator'])).toBe(false);
    expect(hasAnyRole(undefined, ['Moderator'])).toBe(false);
  });

  it('пускает в панель только модератора и администратора', () => {
    expect(canAccessAdminPanel(moderator)).toBe(true);
    expect(canAccessAdminPanel(administrator)).toBe(true);
    expect(canAccessAdminPanel(player)).toBe(false);
    expect(canAccessAdminPanel(null)).toBe(false);
  });

  it('разделяет права модератора и администратора', () => {
    expect(isModerator(moderator)).toBe(true);
    expect(isModerator(administrator)).toBe(true);
    expect(isModerator(player)).toBe(false);

    expect(isAdministrator(administrator)).toBe(true);
    expect(isAdministrator(moderator)).toBe(false);

    expect(canManageRoles(administrator)).toBe(true);
    expect(canManageRoles(moderator)).toBe(false);
    expect(canModerate(moderator)).toBe(true);
    expect(canModerate(player)).toBe(false);
  });
});
