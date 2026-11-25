import { Route, Routes } from 'react-router-dom';
import { RequireAuth } from '@/auth/RequireAuth';
import { RequireRole } from '@/auth/RequireRole';
import { AppLayout } from '@/components/layout/AppLayout';
import { AuditPage } from '@/pages/AuditPage';
import { BlacklistPage } from '@/pages/BlacklistPage';
import { ComplaintsPage } from '@/pages/ComplaintsPage';
import { DashboardPage } from '@/pages/DashboardPage';
import { ForbiddenPage } from '@/pages/ForbiddenPage';
import { GameDetailPage } from '@/pages/GameDetailPage';
import { GamesPage } from '@/pages/GamesPage';
import { GeographyPage } from '@/pages/GeographyPage';
import { LoginPage } from '@/pages/LoginPage';
import { NotFoundPage } from '@/pages/NotFoundPage';
import { NotificationsPage } from '@/pages/NotificationsPage';
import { SettingsPage } from '@/pages/SettingsPage';
import { SportsPage } from '@/pages/SportsPage';
import { StatsPage } from '@/pages/StatsPage';
import { SubscriptionsPage } from '@/pages/SubscriptionsPage';
import { TemplatesPage } from '@/pages/TemplatesPage';
import { UserDetailPage } from '@/pages/UserDetailPage';
import { UsersPage } from '@/pages/UsersPage';

/**
 * Маршруты панели администратора.
 * Все разделы доступны ролям Moderator и Administrator; управление платформой
 * (тарифы, справочники, настройки) — только Administrator. Сервер проверяет права независимо.
 */
export function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />

      <Route element={<RequireAuth />}>
        <Route element={<AppLayout />}>
          <Route index element={<DashboardPage />} />
          <Route path="users" element={<UsersPage />} />
          <Route path="users/:id" element={<UserDetailPage />} />
          <Route path="games" element={<GamesPage />} />
          <Route path="games/:id" element={<GameDetailPage />} />
          <Route path="templates" element={<TemplatesPage />} />
          <Route path="complaints" element={<ComplaintsPage />} />
          <Route path="blacklist" element={<BlacklistPage />} />
          <Route path="notifications" element={<NotificationsPage />} />
          <Route path="stats" element={<StatsPage />} />
          <Route path="audit" element={<AuditPage />} />

          <Route element={<RequireRole roles={['Administrator']} />}>
            <Route path="subscriptions" element={<SubscriptionsPage />} />
            <Route path="sports" element={<SportsPage />} />
            <Route path="geography" element={<GeographyPage />} />
            <Route path="settings" element={<SettingsPage />} />
          </Route>

          <Route path="403" element={<ForbiddenPage />} />
          <Route path="*" element={<NotFoundPage />} />
        </Route>
      </Route>
    </Routes>
  );
}
