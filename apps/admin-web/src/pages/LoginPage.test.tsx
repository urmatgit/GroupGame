import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { systemApi } from '@/api/endpoints';
import { AuthContext, type AuthContextValue } from '@/auth/AuthContext';
import { ThemeProvider } from '@/components/theme/ThemeProvider';
import { ru } from '@/i18n';
import { LoginPage } from './LoginPage';

vi.mock('@/api/endpoints', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/api/endpoints')>();
  return { ...actual, systemApi: { info: vi.fn() } };
});

const authAnonymous: AuthContextValue = {
  status: 'anonymous',
  user: null,
  register: vi.fn(async () => { throw new Error('not used'); }),
  login: vi.fn(async () => {
    throw new Error('not used');
  }),
  logout: vi.fn(async () => undefined),
  hasRole: () => false,
  isAdministrator: false,
  isModerator: false,
};

function renderLogin() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <AuthContext.Provider value={authAnonymous}>
        <ThemeProvider>
          <MemoryRouter initialEntries={['/login']}>
            <LoginPage />
          </MemoryRouter>
        </ThemeProvider>
      </AuthContext.Provider>
    </QueryClientProvider>,
  );
}

describe('LoginPage: демо-доступы по режиму API', () => {
  beforeEach(() => {
    vi.mocked(systemApi.info).mockReset();
  });

  it('в Production не показывает блок «Демо-доступы»', async () => {
    vi.mocked(systemApi.info).mockResolvedValue({
      environment: 'Production',
      demoAccessEnabled: false,
      demoAccounts: [],
    });
    renderLogin();

    await waitFor(() => expect(systemApi.info).toHaveBeenCalled());
    expect(screen.getByLabelText(ru.auth.email)).toBeInTheDocument();
    expect(screen.queryByText(ru.auth.demoTitle)).not.toBeInTheDocument();
  });

  it('в Development показывает демо-доступы и подставляет учётку по клику', async () => {
    vi.mocked(systemApi.info).mockResolvedValue({
      environment: 'Development',
      demoAccessEnabled: true,
      demoAccounts: [
        { role: 'player', email: 'player1@groupgame.local', password: 'Player123!' },
        { role: 'admin', email: 'admin@groupgame.local', password: 'Admin123!' },
      ],
    });
    renderLogin();

    expect(await screen.findByText(ru.auth.demoTitle)).toBeInTheDocument();
    const playerRow = await screen.findByText('player1@groupgame.local / Player123!');
    fireEvent.click(playerRow);
    expect(screen.getByLabelText(ru.auth.email)).toHaveValue('player1@groupgame.local');
    expect(screen.getByLabelText(ru.auth.password)).toHaveValue('Player123!');
  });
});
