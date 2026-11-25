import { Link } from 'react-router-dom';
import { Compass } from 'lucide-react';
import { buttonClassName } from '@/components/ui/Button';
import { ru } from '@/i18n';
import { usePageTitle } from '@/hooks/useUi';

export function NotFoundPage() {
  usePageTitle(ru.nav.notFound);

  return (
    <div className="state-block" style={{ paddingTop: 80 }}>
      <div className="state-block__icon state-block__icon--primary" aria-hidden="true">
        <Compass size={28} />
      </div>
      <div className="state-block__title">{ru.nav.notFoundTitle}</div>
      <p className="state-block__text">{ru.nav.notFoundText}</p>
      <div className="state-block__actions">
        <Link to="/" className={buttonClassName({ variant: 'primary' })}>
          {ru.nav.backHome}
        </Link>
      </div>
    </div>
  );
}
