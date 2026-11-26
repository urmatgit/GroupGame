import type { GameTemplateDto } from '@/api/types';
import {
  canPauseTemplate,
  describeTemplateNextOccurrence,
  describeTemplateSchedule,
  isTemplatePaused,
  normalizeRecurrence,
  normalizeTemplateStatus,
} from '@/lib/template';

function template(overrides: Partial<GameTemplateDto> = {}): GameTemplateDto {
  return {
    id: 'template-1',
    name: 'Волейбол по вторникам',
    sportName: 'Волейбол',
    durationMinutes: 90,
    startTimeLocal: '19:00:00',
    recurrence: 'Weekly',
    daysOfWeek: [2],
    startDate: '2026-11-25',
    maxPlayers: 12,
    priceAmount: 500,
    currency: 'RUB',
    timeZoneId: 'Europe/Moscow',
    status: 'Active',
    generatedCount: 4,
    nextOccurrenceUtc: '2026-12-01T16:00:00Z',
    ...overrides,
  };
}

describe('шаблоны повторяющихся игр', () => {
  it('описывает периодичность для разных режимов', () => {
    expect(describeTemplateSchedule(template({ recurrence: 'Daily' }))).toBe(
      'Ежедневно · 19:00',
    );
    expect(
      describeTemplateSchedule(
        template({ recurrence: 'SelectedDays', daysOfWeek: [2, 4] }),
      ),
    ).toBe('Выбранные дни: Вт, Чт · 19:00');
    expect(describeTemplateSchedule(template({ recurrence: 'Weekly', daysOfWeek: [2] }))).toBe(
      'Еженедельно · 19:00',
    );
  });

  it('нормализует периодичность и статус', () => {
    expect(normalizeRecurrence('daily')).toBe('Daily');
    expect(normalizeRecurrence('selecteddays')).toBe('SelectedDays');
    expect(normalizeRecurrence(undefined)).toBe('Weekly');
    expect(normalizeTemplateStatus('paused')).toBe('Paused');
    expect(normalizeTemplateStatus('archived')).toBe('Archived');
    expect(normalizeTemplateStatus(null)).toBe('Active');
  });

  it('описывает ближайшую игру и паузу', () => {
    expect(describeTemplateNextOccurrence(template())).toContain('декабря');
    expect(
      describeTemplateNextOccurrence(template({ nextOccurrenceUtc: null })),
    ).toBe('Ближайшая игра не запланирована');
    expect(isTemplatePaused(template({ status: 'Paused' }))).toBe(true);
    expect(canPauseTemplate(template({ status: 'Active' }))).toBe(true);
    expect(canPauseTemplate(template({ status: 'Archived' }))).toBe(false);
  });
});
