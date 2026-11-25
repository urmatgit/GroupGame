import { Text, type TextProps, type TextStyle } from 'react-native';

import { colors, typography } from '@/design/tokens';

export type TextVariant = keyof typeof typography;

export type AppTextProps = TextProps & {
  variant?: TextVariant;
  color?: string;
  align?: 'left' | 'center' | 'right';
  weight?: TextStyle['fontWeight'];
};

/** Текст с дизайн-токенами: все заголовки/подписи идут через него. */
export function AppText({
  variant = 'body',
  color = colors.ink,
  align,
  weight,
  style,
  ...rest
}: AppTextProps) {
  return (
    <Text
      {...rest}
      style={[
        typography[variant],
        { color },
        align ? { textAlign: align } : null,
        weight ? { fontWeight: weight } : null,
        style,
      ]}
    />
  );
}
