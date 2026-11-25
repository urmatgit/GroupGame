import { useEffect, useRef } from 'react';
import {
  Animated,
  StyleSheet,
  View,
  type DimensionValue,
  type StyleProp,
  type ViewStyle,
} from 'react-native';

import { colors, radius, spacing } from '@/design/tokens';

export type SkeletonProps = {
  width?: DimensionValue;
  height?: number;
  borderRadius?: number;
  style?: StyleProp<ViewStyle>;
};

/** Пульсирующая заглушка загрузки (обязательное состояние каждого экрана). */
export function Skeleton({ width = '100%', height = 16, borderRadius = radius.sm, style }: SkeletonProps) {
  const opacity = useRef(new Animated.Value(0.45)).current;

  useEffect(() => {
    const loop = Animated.loop(
      Animated.sequence([
        Animated.timing(opacity, { toValue: 0.9, duration: 700, useNativeDriver: true }),
        Animated.timing(opacity, { toValue: 0.45, duration: 700, useNativeDriver: true }),
      ]),
    );
    loop.start();
    return () => loop.stop();
  }, [opacity]);

  return (
    <Animated.View
      style={[{ width, height, borderRadius, backgroundColor: colors.line, opacity }, style]}
    />
  );
}

export function SkeletonText({ lines = 2, style }: { lines?: number; style?: StyleProp<ViewStyle> }) {
  return (
    <View style={[{ gap: spacing.sm }, style]}>
      {Array.from({ length: lines }).map((_, index) => (
        <Skeleton key={index} height={12} width={index === lines - 1 ? '70%' : '100%'} />
      ))}
    </View>
  );
}

/** Скелетон карточки игры. */
export function GameCardSkeleton() {
  return (
    <View style={styles.card}>
      <Skeleton height={120} borderRadius={radius.md} />
      <View style={styles.cardBody}>
        <Skeleton height={18} width="70%" />
        <View style={styles.row}>
          <Skeleton height={12} width="45%" />
          <Skeleton height={12} width="25%" />
        </View>
        <Skeleton height={12} width="60%" />
        <View style={styles.row}>
          <Skeleton height={28} width={92} borderRadius={radius.pill} />
          <Skeleton height={28} width={64} borderRadius={radius.pill} />
        </View>
      </View>
    </View>
  );
}

export function ListSkeleton({ count = 3 }: { count?: number }) {
  return (
    <View style={styles.list}>
      {Array.from({ length: count }).map((_, index) => (
        <GameCardSkeleton key={index} />
      ))}
    </View>
  );
}

export function FormSkeleton() {
  return (
    <View style={styles.list}>
      {Array.from({ length: 4 }).map((_, index) => (
        <View key={index} style={styles.field}>
          <Skeleton height={12} width="35%" />
          <Skeleton height={52} borderRadius={radius.md} />
        </View>
      ))}
    </View>
  );
}

const styles = StyleSheet.create({
  card: {
    backgroundColor: colors.surface,
    borderRadius: radius.lg,
    borderWidth: 1,
    borderColor: colors.line,
    overflow: 'hidden',
    padding: spacing.sm,
  },
  cardBody: {
    padding: spacing.md,
    gap: spacing.md,
  },
  row: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    gap: spacing.md,
  },
  list: {
    gap: spacing.lg,
  },
  field: {
    gap: spacing.sm,
  },
});

export { Skeleton as default };
