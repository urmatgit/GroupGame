import { Loader2 } from 'lucide-react';
import { ru } from '@/i18n';

export function BootScreen() {
  return (
    <div className="boot-screen" role="status" aria-live="polite">
      <div className="boot-screen__logo" aria-hidden="true">
        <img src="/brand/logo-192.png" alt="" />
      </div>
      <div className="row">
        <Loader2 size={18} className="btn__spinner" aria-hidden="true" />
        <span className="boot-screen__text">{ru.common.loading}</span>
      </div>
    </div>
  );
}
