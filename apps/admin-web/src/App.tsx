import { Navigate, Route, Routes } from 'react-router-dom';
import { BootScreen } from '@/components/layout/BootScreen';
import { RequireAuth } from '@/auth/RequireAuth';
import { RequireRole } from '@/auth/RequireRole';
import { useAuth } from '@/auth/AuthContext';
import { ADMIN_PANEL_ROLES, canAccessAdminPanel } from '@/lib/access';
import { AppLayout } from '@/components/layout/AppLayout';
import { GuestLayout } from '@/components/layout/GuestLayout';
import { AuditPage } from '@/pages/AuditPage';
import { BlacklistPage } from '@/pages/BlacklistPage';
import { ComplaintsPage } from '@/pages/ComplaintsPage';
import { DashboardPage } from '@/pages/DashboardPage';
import { ForbiddenPage } from '@/pages/ForbiddenPage';
import { GameDetailPage } from '@/pages/GameDetailPage';
import { GamesPage } from '@/pages/GamesPage';
import { GeographyPage } from '@/pages/GeographyPage';
import { LegalDocumentRoute } from '@/pages/LegalDocumentPage';
import { LoginPage } from '@/pages/LoginPage';
import { RegisterPage } from '@/pages/RegisterPage';
import { NotFoundPage } from '@/pages/NotFoundPage';
import { NotificationsPage } from '@/pages/NotificationsPage';
import { SettingsPage } from '@/pages/SettingsPage';
import { SportsPage } from '@/pages/SportsPage';
import { StatsPage } from '@/pages/StatsPage';
import { SystemInfoPage } from '@/pages/SystemInfoPage';
import { SubscriptionsPage } from '@/pages/SubscriptionsPage';
import { TemplatesPage } from '@/pages/TemplatesPage';
import { UserDetailPage } from '@/pages/UserDetailPage';
import { UsersPage } from '@/pages/UsersPage';
import { CatalogPage } from '@/pages/player/CatalogPage';
import { OrganizerAnalyticsPage } from '@/pages/player/OrganizerAnalyticsPage';
import { PlayerGamePage } from '@/pages/player/PlayerGamePage';
import { EditGamePage } from '@/pages/player/EditGamePage';
import { MyVenuesPage } from '@/pages/player/MyVenuesPage';
import { MyGamesPage } from '@/pages/player/MyGamesPage';
import { CreateGamePage } from '@/pages/player/CreateGamePage';
import { PlayerNotificationsPage } from '@/pages/player/PlayerNotificationsPage';
import { ProfilePage } from '@/pages/player/ProfilePage';
import { SubscriptionPage } from '@/pages/player/SubscriptionPage';
import { PlayerSettingsPage } from '@/pages/player/PlayerSettingsPage';
import { PublicProfilePage } from '@/pages/player/PublicProfilePage';

/**
 * Куда отправить пользователя после входа:
 * модераторы и администраторы — в панель, обычные игроки — в каталог игр.
 */
function RoleHomeRedirect() {
  const { status, user } = useAuth();
  if (status === 'loading') return <BootScreen />;
  return <Navigate to={canAccessAdminPanel(user) ? '/admin/dashboard' : '/play'} replace />;
}

/**
 * Маршруты веб-приложения:
 *  - `/play/**` — кабинет игрока (доступен любому авторизованному пользователю);
 *  - `/admin/**` — панель администратора (только Moderator и Administrator);
 *    управление платформой (тарифы, справочники, настройки) — только Administrator.
 * Серверная авторизация проверяется независимо от UI на каждом endpoint.
 */
function PublicHomeRoute() {
  const { status } = useAuth();
  if (status === 'loading') return <BootScreen />;
  if (status === 'authenticated') return <RoleHomeRedirect />;
  return (
    <GuestLayout>
      <CatalogPage />
    </GuestLayout>
  );
}

/** Карточка игры доступна гостю; авторизованному — в обычной оболочке кабинета. */
function PublicGameRoute() {
  const { status } = useAuth();
  if (status === 'loading') return <BootScreen />;
  if (status === 'authenticated') {
    return (
      <AppLayout>
        <PlayerGamePage />
      </AppLayout>
    );
  }
  return (
    <GuestLayout>
      <PlayerGamePage />
    </GuestLayout>
  );
}

export function App() {
  return (
    <Routes>
      <Route path="/" element={<PublicHomeRoute />} />
      <Route path="/login" element={<LoginPage />} />
      <Route path="/register" element={<RegisterPage />} />
      <Route path="/legal/:code" element={<LegalDocumentRoute />} />
      <Route path="/play/games/:id" element={<PublicGameRoute />} />

      <Route element={<RequireAuth />}>
        <Route element={<AppLayout />}>
          {/* Кабинет игрока */}
          <Route path="play" element={<CatalogPage />} />
          <Route path="play/games/:id/edit" element={<EditGamePage />} />
          <Route path="play/my-games" element={<MyGamesPage />} />
          <Route path="play/analytics" element={<OrganizerAnalyticsPage />} />
          <Route path="play/create" element={<CreateGamePage />} />
          <Route path="play/venues" element={<MyVenuesPage />} />
          <Route path="play/notifications" element={<PlayerNotificationsPage />} />
          <Route path="play/profile" element={<ProfilePage />} />
          <Route path="play/users/:id" element={<PublicProfilePage />} />
          <Route path="play/subscription" element={<SubscriptionPage />} />
          <Route path="play/settings" element={<PlayerSettingsPage />} />

          {/* Панель администратора */}
          <Route element={<RequireRole roles={ADMIN_PANEL_ROLES} />}>
            <Route path="admin" element={<Navigate to="/admin/dashboard" replace />} />
            <Route path="admin/dashboard" element={<DashboardPage />} />
            <Route path="admin/users" element={<UsersPage />} />
            <Route path="admin/users/:id" element={<UserDetailPage />} />
            <Route path="admin/games" element={<GamesPage />} />
            <Route path="admin/games/:id" element={<GameDetailPage />} />
            <Route path="admin/templates" element={<TemplatesPage />} />
            <Route path="admin/complaints" element={<ComplaintsPage />} />
            <Route path="admin/blacklist" element={<BlacklistPage />} />
            <Route path="admin/notifications" element={<NotificationsPage />} />
            <Route path="admin/stats" element={<StatsPage />} />
            <Route path="admin/audit" element={<AuditPage />} />

            <Route element={<RequireRole roles={['Administrator']} />}>
              <Route path="admin/analytics" element={<OrganizerAnalyticsPage adminMode />} />
              <Route path="admin/subscriptions" element={<SubscriptionsPage />} />
              <Route path="admin/sports" element={<SportsPage />} />
              <Route path="admin/geography" element={<GeographyPage />} />
              <Route path="admin/settings" element={<SettingsPage />} />
              <Route path="admin/system-info" element={<SystemInfoPage />} />
            </Route>
          </Route>

          <Route path="403" element={<ForbiddenPage />} />
          <Route path="*" element={<NotFoundPage />} />
        </Route>
      </Route>
    </Routes>
  );
}