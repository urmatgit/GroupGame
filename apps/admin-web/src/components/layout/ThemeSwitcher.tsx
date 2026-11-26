import { ru } from '@/i18n';
import { useTheme } from '@/components/theme/ThemeProvider';
import type { ThemeMode } from '@/theme';

const ORDER: ThemeMode[] = ['system', 'light', 'dark'];

/**
 * Переключатель темы: «как в системе», светлая или тёмная.
 * Выбор сохраняется в браузере; тёмная тема применяется сразу, без перезагрузки.
 */
export function ThemeSwitcher({ className = '' }: { className?: string }) {
  const { mode, setMode } = useTheme();

  return (
    <label className={`language-select theme-select ${className}`.trim()}>
      <span className="visually-hidden">{ru.theme.title}</span>
      <select
        className="select language-select__control"
        aria-label={ru.theme.title}
        title={ru.theme.title}
        value={mode}
        onChange={(event) => setMode(event.target.value as ThemeMode)}
      >
        {ORDER.map((item) => (
          <option key={item} value={item}>
            {ru.theme[item]}
          </option>
        ))}
      </select>
    </label>
  );
}
