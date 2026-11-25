import type { TextStyle, ViewStyle } from 'react-native';

/**
 * Дизайн-токены Group Game (mobile-first, сине-белая система из AGENTS.md §5).
 * Все экраны и компоненты используют только эти значения.
 */
export const colors = {
  primary: '#2563EB',
  primaryDark: '#1D4ED8',
  primary50: '#EFF6FF',
  primary100: '#DBEAFE',
  primary200: '#BFDBFE',
  ink: '#0F172A',
  inkSoft: '#334155',
  muted: '#64748B',
  mutedLight: '#94A3B8',
  line: '#E2E8F0',
  lineSoft: '#F1F5F9',
  surface: '#FFFFFF',
  bg: '#F8FAFC',
  success: '#16A34A',
  success50: '#F0FDF4',
  warning: '#F59E0B',
  warning50: '#FFFBEB',
  danger: '#DC2626',
  danger50: '#FEF2F2',
  overlay: 'rgba(15, 23, 42, 0.45)',
  white: '#FFFFFF',
  black: '#000000',
  transparent: 'transparent',
} as const;

export const gradients = {
  primary: ['#2563EB', '#1D4ED8'] as const,
  hero: ['#1E3A8A', '#2563EB'] as const,
  soft: ['#EFF6FF', '#FFFFFF'] as const,
} as const;

export const spacing = {
  xxs: 2,
  xs: 4,
  sm: 8,
  md: 12,
  lg: 16,
  xl: 20,
  xxl: 24,
  xxxl: 32,
  huge: 40,
} as const;

export const radius = {
  sm: 8,
  md: 12,
  lg: 16,
  xl: 20,
  xxl: 28,
  pill: 999,
} as const;

export const sizes = {
  screenPadding: 20,
  contentMaxWidth: 640,
  tabBarHeight: 64,
  headerHeight: 56,
  button: 52,
  input: 52,
  tap: 44,
  chip: 36,
  avatarSm: 28,
  avatarMd: 40,
  avatarLg: 64,
  avatarXl: 88,
} as const;

export const typography: Record<
  'display' | 'h1' | 'h2' | 'h3' | 'body' | 'bodyStrong' | 'bodySm' | 'caption' | 'label' | 'button',
  TextStyle
> = {
  display: { fontSize: 32, lineHeight: 38, fontWeight: '700', letterSpacing: -0.4 },
  h1: { fontSize: 26, lineHeight: 32, fontWeight: '700', letterSpacing: -0.3 },
  h2: { fontSize: 21, lineHeight: 27, fontWeight: '700', letterSpacing: -0.2 },
  h3: { fontSize: 17, lineHeight: 23, fontWeight: '600' },
  body: { fontSize: 15, lineHeight: 21, fontWeight: '400' },
  bodyStrong: { fontSize: 15, lineHeight: 21, fontWeight: '600' },
  bodySm: { fontSize: 13.5, lineHeight: 19, fontWeight: '400' },
  caption: { fontSize: 12, lineHeight: 16, fontWeight: '500' },
  label: { fontSize: 13, lineHeight: 18, fontWeight: '600' },
  button: { fontSize: 16, lineHeight: 20, fontWeight: '600' },
};

export const shadows: Record<'none' | 'card' | 'floating' | 'sheet', ViewStyle> = {
  none: {},
  card: {
    shadowColor: colors.ink,
    shadowOpacity: 0.06,
    shadowRadius: 12,
    shadowOffset: { width: 0, height: 4 },
    elevation: 2,
  },
  floating: {
    shadowColor: colors.ink,
    shadowOpacity: 0.12,
    shadowRadius: 20,
    shadowOffset: { width: 0, height: 8 },
    elevation: 6,
  },
  sheet: {
    shadowColor: colors.ink,
    shadowOpacity: 0.16,
    shadowRadius: 28,
    shadowOffset: { width: 0, height: -6 },
    elevation: 12,
  },
};

export const motion = {
  fast: 140,
  normal: 240,
  slow: 380,
} as const;

export const sportVisuals = {
  volleyball: { gradient: ['#3B82F6', '#1D4ED8'] as const, soft: '#DBEAFE', accent: '#1D4ED8' },
  football: { gradient: ['#22C55E', '#15803D'] as const, soft: '#DCFCE7', accent: '#15803D' },
  basketball: { gradient: ['#FB923C', '#C2410C'] as const, soft: '#FFEDD5', accent: '#C2410C' },
  tennis: { gradient: ['#FACC15', '#A16207'] as const, soft: '#FEF9C3', accent: '#A16207' },
  default: { gradient: ['#60A5FA', '#2563EB'] as const, soft: colors.primary50, accent: colors.primary },
} as const;

export type SportKind = keyof typeof sportVisuals;

export const tones = {
  primary: { bg: colors.primary50, fg: colors.primaryDark, border: colors.primary100 },
  success: { bg: colors.success50, fg: colors.success, border: '#BBF7D0' },
  warning: { bg: colors.warning50, fg: '#B45309', border: '#FDE68A' },
  danger: { bg: colors.danger50, fg: colors.danger, border: '#FECACA' },
  neutral: { bg: colors.lineSoft, fg: colors.muted, border: colors.line },
  dark: { bg: colors.ink, fg: colors.white, border: colors.ink },
} as const;

export type Tone = keyof typeof tones;

export const theme = {
  colors,
  gradients,
  spacing,
  radius,
  sizes,
  typography,
  shadows,
  motion,
  tones,
} as const;
