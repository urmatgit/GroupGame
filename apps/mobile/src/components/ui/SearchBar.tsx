import { Search, SlidersHorizontal, X } from 'lucide-react-native';
import { Pressable, StyleSheet, TextInput, View, type StyleProp, type ViewStyle } from 'react-native';

import { colors, radius, sizes, spacing, typography } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { IconButton } from '@/components/ui/IconButton';
import { strings } from '@/i18n';

export type SearchBarProps = {
  value?: string;
  onChangeText?: (value: string) => void;
  onPress?: () => void;
  onFilterPress?: () => void;
  activeFilters?: number;
  placeholder?: string;
  editable?: boolean;
  style?: StyleProp<ViewStyle>;
  autoFocus?: boolean;
};

/**
 * Строка поиска.
 *
 * Интерактивная часть (иконка + подсказка/ввод) и кнопки-иконки — соседние элементы
 * внутри `View`: вложенные Pressable превращаются в `<button>` внутри `<button>` на web,
 * что вызывает предупреждение React о вложенных интерактивных элементах.
 */
export function SearchBar({
  value,
  onChangeText,
  onPress,
  onFilterPress,
  activeFilters = 0,
  placeholder = strings.feed.searchPlaceholder,
  editable = false,
  style,
  autoFocus = false,
}: SearchBarProps) {
  const pressable = Boolean(onPress) && !editable;
  const hasValue = Boolean(value && value.length > 0);

  const label = (
    <>
      <Search size={20} color={colors.mutedLight} strokeWidth={2} />
      {editable ? (
        <TextInput
          value={value}
          onChangeText={onChangeText}
          placeholder={placeholder}
          placeholderTextColor={colors.mutedLight}
          style={styles.input}
          autoFocus={autoFocus}
          returnKeyType="search"
          accessibilityLabel={placeholder}
          editable
        />
      ) : (
        <AppText
          variant="bodySm"
          color={hasValue ? colors.ink : colors.mutedLight}
          numberOfLines={1}
          style={styles.pressableText}
        >
          {hasValue ? value : placeholder}
        </AppText>
      )}
    </>
  );

  return (
    <View style={[styles.field, style]}>
      {pressable ? (
        <Pressable
          onPress={onPress}
          accessibilityRole="button"
          accessibilityLabel={placeholder}
          style={({ pressed }) => [styles.fieldPressable, pressed ? styles.pressed : null]}
        >
          {label}
        </Pressable>
      ) : (
        <View style={styles.fieldPressable}>{label}</View>
      )}

      {editable && hasValue ? (
        <IconButton
          icon={X}
          accessibilityLabel={strings.common.reset}
          onPress={() => onChangeText?.('')}
          size={28}
          iconSize={16}
          color={colors.muted}
          background={colors.transparent}
        />
      ) : null}

      {onFilterPress ? (
        <Pressable
          onPress={onFilterPress}
          accessibilityRole="button"
          accessibilityLabel={strings.feed.filters}
          hitSlop={6}
          style={styles.filterButton}
        >
          <SlidersHorizontal size={20} color={colors.primary} strokeWidth={2.2} />
          {activeFilters > 0 ? (
            <View style={styles.filterBadge}>
              <AppText variant="caption" color={colors.white} style={styles.filterBadgeText}>
                {activeFilters}
              </AppText>
            </View>
          ) : null}
        </Pressable>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  field: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
    minHeight: sizes.input,
    backgroundColor: colors.surface,
    borderRadius: radius.md,
    borderWidth: 1,
    borderColor: colors.line,
    paddingHorizontal: spacing.md,
  },
  fieldPressable: {
    flex: 1,
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
    minHeight: 24,
  },
  input: {
    flex: 1,
    color: colors.ink,
    fontSize: typography.body.fontSize,
    paddingVertical: 0,
    minHeight: 24,
  },
  pressableText: {
    flex: 1,
  },
  filterButton: {
    width: 32,
    height: 32,
    alignItems: 'center',
    justifyContent: 'center',
    borderRadius: radius.sm,
    backgroundColor: colors.primary50,
  },
  filterBadge: {
    position: 'absolute',
    top: -4,
    right: -4,
    minWidth: 16,
    height: 16,
    borderRadius: 8,
    backgroundColor: colors.primary,
    alignItems: 'center',
    justifyContent: 'center',
    paddingHorizontal: 3,
  },
  filterBadgeText: {
    fontSize: 10,
    lineHeight: 12,
    fontWeight: '700',
  },
  pressed: {
    opacity: 0.9,
  },
});
