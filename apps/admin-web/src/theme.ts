/** Тема оформления: системная, светлая или тёмная. Выбор хранится в localStorage. */

export type ThemeMode = 'system' | 'light' | 'dark';
export type EffectiveTheme = 'light' | 'dark';

export const THEME_STORAGE_KEY = 'groupgame.theme';

export function readStoredTheme(): ThemeMode {
  try {
    const stored = window.localStorage.getItem(THEME_STORAGE_KEY);
    if (stored === 'light' || stored === 'dark' || stored === 'system') return stored;
  } catch {
    // приватный режим/запрет localStorage — работаем с системной темой
  }
  return 'system';
}

export function storeTheme(mode: ThemeMode): void {
  try {
    window.localStorage.setItem(THEME_STORAGE_KEY, mode);
  } catch {
    // ignore
  }
}

export function systemTheme(): EffectiveTheme {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') return 'light';
  return window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
}

export function resolveTheme(mode: ThemeMode): EffectiveTheme {
  return mode === 'system' ? systemTheme() : mode;
}

/** Применяет тему к документу: CSS-переменные и нативный `color-scheme`. */
export function applyTheme(mode: ThemeMode): EffectiveTheme {
  const effective = resolveTheme(mode);
  const root = document.documentElement;
  root.dataset.theme = effective;
  root.dataset.themeMode = mode;
  root.style.colorScheme = effective;
  return effective;
}
