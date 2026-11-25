import { CircleDot, Dumbbell, Goal, Target, Volleyball, type LucideIcon } from 'lucide-react-native';

import { sportVisuals, type SportKind } from '@/design/tokens';

const SPORT_ICONS: Record<SportKind, LucideIcon> = {
  volleyball: Volleyball,
  football: Goal,
  basketball: CircleDot,
  tennis: Target,
  default: Dumbbell,
};

/** Определяет вид спорта по названию/слагу (рус/англ) для визуала карточки. */
export function detectSportKind(value: string | null | undefined): SportKind {
  const normalized = String(value ?? '').toLowerCase();
  if (normalized.includes('волейбол') || normalized.includes('volley')) return 'volleyball';
  if (
    normalized.includes('футбол') ||
    normalized.includes('football') ||
    normalized.includes('soccer')
  ) {
    return 'football';
  }
  if (normalized.includes('баскет') || normalized.includes('basket')) return 'basketball';
  if (
    normalized.includes('теннис') ||
    normalized.includes('tennis') ||
    normalized.includes('падл') ||
    normalized.includes('padel') ||
    normalized.includes('пиклбол')
  ) {
    return 'tennis';
  }
  return 'default';
}

export function getSportIcon(name: string | null | undefined): LucideIcon {
  return SPORT_ICONS[detectSportKind(name)];
}

export function getSportVisual(name: string | null | undefined) {
  return sportVisuals[detectSportKind(name)];
}

export function getSportIconByName(kind: SportKind): LucideIcon {
  return SPORT_ICONS[kind];
}
