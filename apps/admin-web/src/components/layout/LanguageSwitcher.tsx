import { useState } from 'react';
import { playerApi } from '@/api/endpoints';
import { useAuth } from '@/auth/AuthContext';
import { getLocale, LOCALE_LABELS, setLocale, type AppLocale } from '@/i18n';

const ARIA_LABEL: Record<AppLocale, string> = {
  ru: 'Язык интерфейса',
  ky: 'Интерфейс тили',
  en: 'Interface language',
};

const ORDER: AppLocale[] = ['ru', 'ky', 'en'];

/**
 * Переключатель языка интерфейса (русский / кыргызский / английский).
 * Язык сохраняется в браузере и в профиле пользователя (для локализации уведомлений на сервере).
 */
export function LanguageSwitcher({ className = '' }: { className?: string }) {
  const { user } = useAuth();
  const [locale, setLocaleState] = useState<AppLocale>(getLocale());

  const change = async (next: AppLocale) => {
    setLocale(next);
    setLocaleState(next);
    if (user) {
      try {
        await playerApi.updateMe({ preferredLanguage: next });
      } catch {
        // смена языка не должна падать из-за сети; сервер догонит при следующем входе
      }
    }
    // Полная перерисовка: все тексты берутся из активного словаря.
    window.location.reload();
  };

  return (
    <label className={`language-select ${className}`.trim()}>
      <span className="visually-hidden">{ARIA_LABEL[locale]}</span>
      <select
        className="select language-select__control"
        aria-label={ARIA_LABEL[locale]}
        value={locale}
        onChange={(event) => void change(event.target.value as AppLocale)}
      >
        {ORDER.map((item) => (
          <option key={item} value={item}>
            {LOCALE_LABELS[item]}
          </option>
        ))}
      </select>
    </label>
  );
}
