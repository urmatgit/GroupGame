import { Star } from 'lucide-react-native';
import { Pressable, StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import { colors, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { formatRating } from '@/lib/datetime';

const STARS = [1, 2, 3, 4, 5];

export type RatingStarsProps = {
  value: number;
  onChange?: (value: number) => void;
  size?: number;
  showValue?: boolean;
  count?: number | null;
  style?: StyleProp<ViewStyle>;
  /** Подпись для скринридера, например «Рейтинг организатора». */
  accessibilityLabel?: string;
};

export function RatingStars({
  value,
  onChange,
  size = 16,
  showValue = false,
  count,
  style,
  accessibilityLabel,
}: RatingStarsProps) {
  const rounded = Math.round(Math.min(5, Math.max(0, value)));
  return (
    <View style={[styles.row, style]} accessibilityLabel={accessibilityLabel}>
      {STARS.map((star) => {
        const filled = star <= rounded;
        const starNode = (
          <Star
            size={size}
            color={filled ? colors.warning : colors.line}
            fill={filled ? colors.warning : colors.transparent}
            strokeWidth={2}
          />
        );
        if (!onChange) {
          return (
            <View key={star} accessibilityElementsHidden importantForAccessibility="no">
              {starNode}
            </View>
          );
        }
        return (
          <Pressable
            key={star}
            onPress={() => onChange(star)}
            accessibilityRole="button"
            accessibilityLabel={`${star} из 5`}
            accessibilityState={{ selected: star <= rounded }}
            hitSlop={6}
            style={styles.starButton}
          >
            {starNode}
          </Pressable>
        );
      })}
      {showValue ? (
        <AppText variant="caption" color={colors.muted} style={styles.value}>
          {formatRating(value)}
          {typeof count === 'number' && count > 0 ? ` (${count})` : ''}
        </AppText>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  row: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 2,
  },
  starButton: {
    paddingVertical: 2,
  },
  value: {
    marginLeft: spacing.xs,
  },
});
