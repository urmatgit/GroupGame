import { LinearGradient } from 'expo-linear-gradient';
import { useState } from 'react';
import { Image, StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import { colors, radius, sizes } from '@/design/tokens';
import { resolveMediaUrl } from '@/lib/media';
import { AppText } from '@/components/ui/AppText';

const PALETTES: Array<readonly [string, string]> = [
  ['#60A5FA', '#2563EB'],
  ['#34D399', '#059669'],
  ['#FB923C', '#EA580C'],
  ['#A78BFA', '#7C3AED'],
  ['#F472B6', '#DB2777'],
  ['#38BDF8', '#0284C7'],
];

export type AvatarProps = {
  name?: string | null;
  photoUrl?: string | null;
  size?: number;
  style?: StyleProp<ViewStyle>;
};

function initialsOf(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  const first = parts[0]?.[0] ?? '';
  const second = parts.length > 1 ? parts[1]?.[0] ?? '' : '';
  return `${first}${second}`.toUpperCase() || '?';
}

function paletteFor(name: string): readonly [string, string] {
  let hash = 0;
  for (let index = 0; index < name.length; index += 1) {
    hash = (hash * 31 + name.charCodeAt(index)) % 997;
  }
  return PALETTES[hash % PALETTES.length] ?? PALETTES[0]!;
}

export function Avatar({ name, photoUrl, size = sizes.avatarMd, style }: AvatarProps) {
  const [failed, setFailed] = useState(false);
  const displayName = (name ?? '').trim();
  const palette = paletteFor(displayName || '?');
  const borderRadius = radius.pill;
  const fontSize = Math.max(11, Math.round(size * 0.38));
  const resolvedPhoto = resolveMediaUrl(photoUrl);

  return (
    <View style={[{ width: size, height: size, borderRadius }, style]}>
      {resolvedPhoto && !failed ? (
        <Image
          source={{ uri: resolvedPhoto }}
          onError={() => setFailed(true)}
          style={{ width: size, height: size, borderRadius }}
          accessibilityIgnoresInvertColors
        />
      ) : (
        <LinearGradient
          colors={palette}
          start={{ x: 0, y: 0 }}
          end={{ x: 1, y: 1 }}
          style={[styles.fallback, { width: size, height: size, borderRadius }]}
        >
          <AppText variant="bodyStrong" color={colors.white} style={{ fontSize }}>
            {initialsOf(displayName)}
          </AppText>
        </LinearGradient>
      )}
      <View style={[styles.outline, { borderRadius }]} />
    </View>
  );
}

const styles = StyleSheet.create({
  fallback: {
    alignItems: 'center',
    justifyContent: 'center',
  },
  outline: {
    position: 'absolute',
    top: 0,
    left: 0,
    right: 0,
    bottom: 0,
    borderWidth: StyleSheet.hairlineWidth,
    borderColor: 'rgba(255,255,255,0.5)',
  },
});
