import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from 'react';

import { createDefaultFilters, type GameFilters } from '@/lib/filters';

type FilterContextValue = {
  filters: GameFilters;
  setFilters: (next: GameFilters) => void;
  updateFilters: (patch: Partial<GameFilters>) => void;
  resetFilters: () => void;
};

const FilterContext = createContext<FilterContextValue | null>(null);

/** Общие фильтры каталога: лента и экран поиска работают с одним состоянием. */
export function FilterProvider({ children }: { children: ReactNode }) {
  const [filters, setFiltersState] = useState<GameFilters>(() => createDefaultFilters());

  const setFilters = useCallback((next: GameFilters) => {
    setFiltersState(next);
  }, []);

  const updateFilters = useCallback((patch: Partial<GameFilters>) => {
    setFiltersState((current) => ({ ...current, ...patch }));
  }, []);

  const resetFilters = useCallback(() => {
    setFiltersState(createDefaultFilters());
  }, []);

  const value = useMemo(
    () => ({ filters, setFilters, updateFilters, resetFilters }),
    [filters, setFilters, updateFilters, resetFilters],
  );

  return <FilterContext.Provider value={value}>{children}</FilterContext.Provider>;
}

export function useFilters(): FilterContextValue {
  const context = useContext(FilterContext);
  if (!context) throw new Error('useFilters must be used within FilterProvider');
  return context;
}
