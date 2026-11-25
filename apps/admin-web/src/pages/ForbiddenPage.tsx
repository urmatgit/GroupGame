import { Link } from 'react-router-dom';
import { ShieldX } from 'lucide-react';
import { useAuth } from '@/auth/AuthContext';
import { buttonClassName } from '@/components/ui/Button';
import { ru } from '@/i18n';
import { usePageTitle } from '@/hooks/useUi';

export function ForbiddenPage() {
  usePageTitle(ru.nav.forbidden);
  const { user, isAdministrator } = useAuth();

  return (
    <div className="state-block" style={{ paddingTop: 80 }}>
      <div className="state-block__icon state-block__icon--danger" aria-hidden="true">
        <ShieldX size={28} />
      </div>
      <div className="state-block__title">{ru.nav.accessDeniedTitle}</div>
      <p className="state-block__text">{ru.nav.accessDeniedText}</p>
      {user ? (
        <p className="text-sm muted">
          {ru.nav.roleLabel}: {user.roles.map((role) => ru.statuses.role[role]).join(', ')}
        </p>
      ) : null}
      <div className="state-block__actions">
        <Link to="/" className={buttonClassName({ variant: 'primary' })}>
          {ru.nav.backHome}
        </Link>
        {isAdministrator ? (
          <Link to="/admin/audit" className={buttonClassName({ variant: 'secondary' })}>
            {ru.nav.audit}
          </Link>
        ) : null}
      </div>
    </div>
  );
}
