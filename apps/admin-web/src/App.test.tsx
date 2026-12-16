import { describe, expect, it } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { App } from '@/App';
import { AuthProvider } from '@/auth/AuthContext';
import { ToastProvider } from '@/components/ui/Toast';
import { ThemeProvider } from '@/components/theme/ThemeProvider';
import { ru } from '@/i18n';

function renderApp(path: string) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[path]}>
        <AuthProvider>
          <ToastProvider>
            <ThemeProvider>
              <App />
            </ThemeProvider>
          </ToastProvider>
        </AuthProvider>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('App: маршрутизация и экран входа', () => {
  it('без сессии открывает гостевой каталог с фильтрами вместо входа', async () => {
    renderApp('/');
    await waitFor(() => {
      expect(screen.getByRole('heading', { name: ru.player.catalog.title })).toBeInTheDocument();
    });
    expect(screen.getByRole('link', { name: ru.auth.submit })).toBeInTheDocument();
    expect(screen.getByText(ru.player.catalog.sport)).toBeInTheDocument();
  });

  it('на экране входа показывает форму; демо-доступы рендерятся только по данным API', async () => {
    renderApp('/login');
    await waitFor(() => {
      expect(screen.getByLabelText(ru.auth.email)).toBeInTheDocument();
    });
    // API в unit-тестах недоступен — блок демо-доступов не должен появляться (fail-safe).
    await waitFor(() => {
      expect(screen.queryByText(ru.auth.demoTitle)).not.toBeInTheDocument();
    });
  });
});
