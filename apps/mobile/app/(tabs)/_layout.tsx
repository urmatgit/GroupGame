import { Redirect, usePathname } from 'expo-router';
import { Tabs } from 'expo-router/js-tabs';

import { useAuth } from '@/auth/AuthContext';
import { TabBar } from '@/components/navigation/TabBar';
import { SplashScreen } from '@/components/ui/SplashScreen';
import { colors } from '@/design/tokens';
import { strings } from '@/i18n';

export default function TabsLayout() {
  const { status } = useAuth();
  const pathname = usePathname();

  if (status === 'loading') return <SplashScreen />;
  // Гостевой режим: главная (каталог) доступна без входа, остальные вкладки ведут на логин.
  if (status !== 'authenticated' && pathname !== '/') return <Redirect href="/login" />;

  return (
    <Tabs
      screenOptions={{
        headerShown: false,
        sceneStyle: { backgroundColor: colors.bg },
      }}
      tabBar={(props) => <TabBar {...props} />}
    >
      <Tabs.Screen name="index" options={{ title: strings.tabs.feed }} />
      <Tabs.Screen name="my-games" options={{ title: strings.tabs.myGames }} />
      <Tabs.Screen name="create" options={{ title: strings.tabs.create }} />
      <Tabs.Screen name="notifications" options={{ title: strings.tabs.notifications }} />
      <Tabs.Screen name="profile" options={{ title: strings.tabs.profile }} />
    </Tabs>
  );
}
