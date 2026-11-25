import { Redirect, Stack } from 'expo-router';

import { useAuth } from '@/auth/AuthContext';
import { colors } from '@/design/tokens';
import { SplashScreen } from '@/components/ui/SplashScreen';

export default function AuthLayout() {
  const { status } = useAuth();

  if (status === 'loading') return <SplashScreen />;
  if (status === 'authenticated') return <Redirect href="/(tabs)" />;

  return (
    <Stack
      screenOptions={{
        headerShown: false,
        contentStyle: { backgroundColor: colors.bg },
      }}
    />
  );
}
