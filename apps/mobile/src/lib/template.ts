import type { GameTemplateDto, TemplateRecurrence, TemplateStatus } from '@/api/types';
import { strings } from '@/i18n';
import { formatGameWhen, parseTime } from '@/lib/datetime';

export const TEMPLATE_STATUS_LABELS: Record<TemplateStatus, string> = {
  Active: strings.createTemplate.statusActive,
  Paused: strings.createTemplate.statusPaused,
  Archived: strings.createTemplate.statusArchived,
};

export function normalizeTemplateStatus(value: string | null | undefined): TemplateStatus {
  const normalized = String(value ?? '').toLowerCase();
  if (normalized === 'paused') return 'Paused';
  if (normalized === 'archived') return 'Archived';
  return 'Active';
}

export function normalizeRecurrence(value: string | null | undefined): TemplateRecurrence {
  const normalized = String(value ?? '').toLowerCase();
  if (normalized === 'daily') return 'Daily';
  if (normalized === 'selecteddays' || normalized === 'selected_days') return 'SelectedDays';
  return 'Weekly';
}

function formatTimeShort(value: string): string {
  const parsed = parseTime(value);
  if (!parsed) return value;
  return `${String(parsed.hours).padStart(2, '0')}:${String(parsed.minutes).padStart(2, '0')}`;
}

/** «Еженедельно · пн, ср · 19:00» */
export function describeTemplateSchedule(template: GameTemplateDto): string {
  const recurrence = normalizeRecurrence(template.recurrence);
  const time = formatTimeShort(template.startTimeLocal);
  if (recurrence === 'Daily') {
    return `${strings.createTemplate.daily} · ${time}`;
  }
  const days = (template.daysOfWeek ?? [])
    .map((day) => strings.createTemplate.weekdays[day - 1])
    .filter((label) => label !== undefined)
    .join(', ');
  if (recurrence === 'SelectedDays' && days.length > 0) {
    return `${strings.createTemplate.selectedDays}: ${days} · ${time}`;
  }
  return `${strings.createTemplate.weekly} · ${time}`;
}

export function describeTemplateNextOccurrence(template: GameTemplateDto): string {
  if (!template.nextOccurrenceUtc) return strings.createTemplate.noUpcoming;
  return formatGameWhen(template.nextOccurrenceUtc, null);
}

export function canPauseTemplate(template: GameTemplateDto | null | undefined): boolean {
  return normalizeTemplateStatus(template?.status) !== 'Archived';
}

export function isTemplatePaused(template: GameTemplateDto | null | undefined): boolean {
  return normalizeTemplateStatus(template?.status) === 'Paused';
}
