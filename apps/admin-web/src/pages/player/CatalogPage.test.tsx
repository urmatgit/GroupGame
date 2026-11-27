import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { GameDto, UserDto } from '@/api/types';
import { AuthContext, type AuthContextValue } from '@/auth/AuthContext';
import { ru } from '@/i18n';
import { CatalogPage } from './CatalogPage';

const catalogMock = vi.hoisted(() => vi.fn());

vi.mock('@/api/endpoints', () => ({
  playerApi: { catalog: catalogMock },
  referenceApi: {
    sports: vi.fn(async () => []),
    cities: vi.fn(async () => []),
  },
}));

const user: UserDto = {
  id: 'user-1',
  email: 'player@groupgame.local',
  firstName: 'Павел',
  lastName: 'Игроков',
  photoUrl: null,
  cityId: null,
  cityName: null,
  accountStatus: 'Active',
  roles: ['User'],
  preferredLanguage: 'ru',
  emailConfirmed: true,
  createdAt: '2026-01-01T00:00:00Z',
  attendanceRate: 1,
  noShowCount: 0,
  gamesPlayed: 0,
};

const game: GameDto = {
  id: 'game-1',
  name: 'Волейбол на Патриарших',
  sportId: 'sport-1',
  sportName: 'Волейбол',
  levelId: null,
  levelName: 'Средний',
  venueId: 'venue-1',
  venueName: 'Площадка «Патриаршие»',
  address: 'Москва, Патриаршие пруды',
  cityId: 'city-1',
  cityName: 'Москва',
  latitude: 55.75,
  longitude: 37.61,
  startDateTimeUtc: '2026-12-01T16:00:00Z',
  endDateTimeUtc: '2026-12-01T18:00:00Z',
  timeZoneId: 'Europe/Moscow',
  startLocal: '2026-12-01T19:00:00',
  durationMinutes: 120,
  maxPlayers: 12,
  occupiedPlaces: 5,
  waitlistCount: 0,
  freePlaces: 7,
  priceAmount: 0,
  currency: 'RUB',
  description: null,
  rules: null,
  visibility: 'Public',
  status: 'Open',
  organizer: { id: 'organizer-1', displayName: 'Организатор', photoUrl: null, rating: 0, ratingCount: 0 },
  cancellationDeadlineHours: 12,
  createdAt: '2026-11-20T10:00:00Z',
  updatedAt: '2026-11-20T10:00:00Z',
  isFree: true,
  cancellationDeadline: null,
  canJoin: true,
  canLeave: false,
  myParticipation: null,
};

function makeAuth(): AuthContextValue {
  return {
    status: 'authenticated',
    user,
    login: vi.fn(async () => user),
    register: vi.fn(async () => user),
    logout: vi.fn(async () => undefined),
    hasRole: () => true,
    isAdministrator: false,
    isModerator: false,
  };
}

function renderCatalog() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <AuthContext.Provider value={makeAuth()}>
        <MemoryRouter initialEntries={['/play']}>
          <CatalogPage />
        </MemoryRouter>
      </AuthContext.Provider>
    </QueryClientProvider>,
  );
}

describe('CatalogPage: вкладки «Список» и «На карте»', () => {
  beforeEach(() => {
    catalogMock.mockReset();
    catalogMock.mockResolvedValue({ items: [game], page: 1, pageSize: 9, totalCount: 1, totalPages: 1 });
  });

  it('по умолчанию показывает список игр', async () => {
    renderCatalog();
    expect(await screen.findByText(game.name)).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: new RegExp(ru.player.catalog.tabList) })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('tab', { name: new RegExp(ru.player.catalog.tabMap) })).toHaveAttribute('aria-selected', 'false');
  });

  it('на вкладке карты показывает маркер игры и карточку по клику', async () => {
    renderCatalog();
    await screen.findByText(game.name);

    fireEvent.click(screen.getByRole('tab', { name: new RegExp(ru.player.catalog.tabMap) }));

    const marker = await screen.findByRole('button', {
      name: `${game.name} — ${game.venueName}`,
    });
    fireEvent.click(marker);

    await waitFor(() => {
      expect(screen.getByText(ru.player.catalog.mapHint)).toBeInTheDocument();
      expect(screen.getAllByText(game.name).length).toBeGreaterThan(0);
    });
  });
});
