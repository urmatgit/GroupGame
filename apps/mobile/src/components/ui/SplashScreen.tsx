import { LinearGradient } from 'expo-linear-gradient';
import { ActivityIndicator } from 'react-native';
import { StyleSheet, View } from 'react-native';
import { Volleyball } from 'lucide-react-native';

import { colors, gradients, radius, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { strings } from '@/i18n';

/** Брендированный экран загрузки/перехода (Splash). */
export function SplashScreen() {
  return (
    <LinearGradient
      colors={gradients.hero}
      start={{ x: 0, y: 0 }}
      end={{ x: 1, y: 1 }}
      style={styles.container}
    >
      <View style={styles.logo}>
        <Volleyball size={48} color={colors.white} strokeWidth={1.8} />
      </View>
      <AppText variant="display" color={colors.white} align="center">
        {strings.app.name}
      </AppText>
      <AppText variant="body" color="rgba(255,255,255,0.82)" align="center">
        {strings.app.tagline}
      </AppText>
      <ActivityIndicator color={colors.white} style={styles.spinner} />
    </LinearGradient>
  );
}

const styles = StyleSheet.create({
  container: {
    flex: 1,
    alignItems: 'center',
    justifyContent: 'center',
    padding: spacing.xxl,
    gap: spacing.md,
  },
  logo: {
    width: 96,
    height: 96,
    borderRadius: radius.xxl,
    backgroundColor: 'rgba(255,255,255,0.14)',
    alignItems: 'center',
    justifyContent: 'center',
    marginBottom: spacing.md,
    borderWidth: 1,
    borderColor: 'rgba(255,255,255,0.24)',
  },
  spinner: {
    marginTop: spacing.xl,
  },
});
