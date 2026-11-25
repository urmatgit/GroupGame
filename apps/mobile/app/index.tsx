import { Redirect } from 'expo-router';
import { useEffect, useState } from 'react';

import { useAuth } from '@/auth/AuthContext';
import { SplashScreen } from '@/components/ui/SplashScreen';
import { getOnboardingSeen } from '@/storage/preferences';

export default function IndexScreen() {
  const { status } = useAuth();
  const [onboardingSeen, setOnboardingSeen] = useState<boolean | null>(null);

  useEffect(() => {
    let active = true;
    void getOnboardingSeen().then((seen) => {
      if (active) setOnboardingSeen(seen);
    });
    return () => {
      active = false;
    };
  }, []);

  if (status === 'loading' || onboardingSeen === null) {
    return <SplashScreen />;
  }
  if (status === 'authenticated') {
    return <Redirect href="/(tabs)" />;
  }
  return <Redirect href={onboardingSeen ? '/login' : '/onboarding'} />;
}
