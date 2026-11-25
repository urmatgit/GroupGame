import { useEffect, useState } from 'react';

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
