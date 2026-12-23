import { useEffect, useState, type Dispatch, type SetStateAction } from 'react';

/** Откладывает обновление значения — для поиска, чтобы не дёргать API на каждый символ. */
export function useDebouncedValue<T>(value: T, delay = 350): T {
  const [debounced, setDebounced] = useState(value);

  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delay);
    return () => window.clearTimeout(timer);
  }, [value, delay]);

  return debounced;
}

/** Устанавливает заголовок вкладки браузера. */
export function usePageTitle(title: string): void {
  useEffect(() => {
    const previous = document.title;
    document.title = `${title} — Group Game`;
    return () => {
      document.title = previous;
    };
  }, [title]);
}


const FILTER_STORAGE_PREFIX = 'groupgame.filters.';

/**
 * Filter/list state persisted in sessionStorage for the current browser tab.
 * Navigating to a detail page and back (or returning through the sidebar) restores
 * search, role/status, pagination and sort instead of resetting the list.
 */
export function usePersistentState<T>(
  key: string,
  initial: T | (() => T),
  options: { preferInitial?: boolean } = {},
): [T, Dispatch<SetStateAction<T>>] {
  const resolveInitial = () => (typeof initial === 'function' ? (initial as () => T)() : initial);
  const [value, setValue] = useState<T>(() => {
    if (!options.preferInitial) {
      try {
        const raw = window.sessionStorage.getItem(FILTER_STORAGE_PREFIX + key);
        if (raw !== null) return JSON.parse(raw) as T;
      } catch {
        // Storage may be unavailable in private mode — fall back to defaults.
      }
    }
    return resolveInitial();
  });

  useEffect(() => {
    try {
      window.sessionStorage.setItem(FILTER_STORAGE_PREFIX + key, JSON.stringify(value));
    } catch {
      // Persistence is best-effort; the page must still work without sessionStorage.
    }
  }, [key, value]);

  return [value, setValue];
}
