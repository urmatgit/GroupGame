import { useRouter } from 'expo-router';
import { LinearGradient } from 'expo-linear-gradient';
import { Search, Trophy, Users } from 'lucide-react-native';
import { useState } from 'react';
import { Image, Pressable, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { colors, gradients, radius, shadows, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { Button } from '@/components/ui/Button';
import { strings } from '@/i18n';
import { setOnboardingSeen } from '@/storage/preferences';

const ICONS = { search: Search, users: Users, trophy: Trophy } as const;

export default function OnboardingScreen() {
  const router = useRouter();
  const [index, setIndex] = useState(0);
  const slides = strings.onboarding.slides;
  const slide = slides[index] ?? slides[0]!;
  const isLast = index === slides.length - 1;
  const Icon = ICONS[slide.icon] ?? Users;

  const finish = async (target: '/login' | '/register'): Promise<void> => {
    await setOnboardingSeen();
    router.replace(target);
  };

  const next = (): void => {
    if (isLast) {
      void finish('/login');
      return;
    }
    setIndex((current) => Math.min(slides.length - 1, current + 1));
  };

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'bottom', 'left', 'right']}>
      <View style={styles.topRow}>
        <View style={styles.brand}>
          <Image source={require('../assets/logo.png')} style={styles.brandLogo} accessibilityIgnoresInvertColors />
          <AppText variant="bodyStrong" color={colors.primary}>
            {strings.app.name}
          </AppText>
        </View>
        <Pressable
          onPress={() => void finish('/login')}
          accessibilityRole="button"
          accessibilityLabel={strings.onboarding.skip}
          hitSlop={8}
        >
          <AppText variant="label" color={colors.muted}>
            {strings.onboarding.skip}
          </AppText>
        </Pressable>
      </View>

      <View style={styles.body}>
        <LinearGradient
          colors={gradients.hero}
          start={{ x: 0, y: 0 }}
          end={{ x: 1, y: 1 }}
          style={styles.illustration}
        >
          <Icon size={104} color={colors.white} strokeWidth={1.4} />
        </LinearGradient>

        <View style={styles.textBlock}>
          <AppText variant="h1" align="center">
            {slide.title}
          </AppText>
          <AppText variant="body" color={colors.muted} align="center">
            {slide.description}
          </AppText>
        </View>

        <View style={styles.dots} accessibilityLabel={`Слайд ${index + 1} из ${slides.length}`}>
          {slides.map((item, dotIndex) => (
            <View
              key={item.title}
              style={[styles.dot, dotIndex === index ? styles.dotActive : null]}
            />
          ))}
        </View>
      </View>

      <View style={styles.footer}>
        <Button
          label={isLast ? strings.onboarding.start : strings.onboarding.next}
          onPress={next}
        />
        {isLast ? (
          <Button
            label={strings.auth.register}
            variant="secondary"
            onPress={() => void finish('/register')}
          />
        ) : (
          <Button
            label={strings.auth.noAccount + ' ' + strings.auth.register.toLowerCase()}
            variant="ghost"
            onPress={() => void finish('/register')}
          />
        )}
      </View>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: {
    flex: 1,
    backgroundColor: colors.bg,
    paddingHorizontal: spacing.xl,
  },
  topRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingVertical: spacing.md,
  },
  brandLogo: {
    width: 28,
    height: 28,
    borderRadius: 8,
  },
  brand: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
  },
  body: {
    flex: 1,
    justifyContent: 'center',
    gap: spacing.xxl,
  },
  illustration: {
    height: 260,
    borderRadius: radius.xxl,
    alignItems: 'center',
    justifyContent: 'center',
    ...shadows.floating,
  },
  textBlock: {
    gap: spacing.md,
    paddingHorizontal: spacing.sm,
  },
  dots: {
    flexDirection: 'row',
    justifyContent: 'center',
    gap: spacing.sm,
  },
  dot: {
    width: 8,
    height: 8,
    borderRadius: 4,
    backgroundColor: colors.line,
  },
  dotActive: {
    width: 24,
    backgroundColor: colors.primary,
  },
  footer: {
    gap: spacing.sm,
    paddingVertical: spacing.lg,
  },
});
