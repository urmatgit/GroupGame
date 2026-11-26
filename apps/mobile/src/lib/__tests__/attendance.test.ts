import type { GameParticipantDto } from '@/api/types';
import {
  canSubmitAttendance,
  createDefaultMarks,
  cycleMark,
  getAttendanceOption,
  getAttendanceRateTone,
  getMarkFor,
  setAllMarks,
  setMark,
  summarizeMarks,
  toAttendanceRequest,
} from '@/lib/attendance';

function participant(
  userId: string,
  status: GameParticipantDto['status'] = 'Main',
): GameParticipantDto {
  return { userId, displayName: `Игрок ${userId}`, status };
}

describe('отметка посещаемости', () => {
  it('по умолчанию отмечает основной состав как пришедших', () => {
    const marks = createDefaultMarks([
      participant('a'),
      participant('b'),
      participant('c', 'Waitlist'),
      participant('d', 'Cancelled'),
      participant('e', 'Removed'),
    ]);
    expect(marks).toHaveLength(3);
    expect(marks.every((mark) => mark.status === 'Attended')).toBe(true);
  });

  it('меняет и циклически переключает отметку', () => {
    let marks = createDefaultMarks([participant('a')]);
    expect(getMarkFor(marks, 'a')).toBe('Attended');
    marks = cycleMark(marks, 'a');
    expect(getMarkFor(marks, 'a')).toBe('NoShow');
    marks = cycleMark(marks, 'a');
    expect(getMarkFor(marks, 'a')).toBe('Excused');
    marks = cycleMark(marks, 'a');
    expect(getMarkFor(marks, 'a')).toBe('Attended');
    marks = setMark(marks, 'a', 'NoShow');
    expect(getMarkFor(marks, 'a')).toBe('NoShow');
  });

  it('выставляет одинаковую отметку всем участникам', () => {
    const participants = [participant('a'), participant('b')];
    const marks = setAllMarks([], participants, 'Excused');
    expect(marks).toEqual([
      { userId: 'a', status: 'Excused' },
      { userId: 'b', status: 'Excused' },
    ]);
  });

  it('считает сводку и долю посещаемости', () => {
    const summary = summarizeMarks([
      { userId: 'a', status: 'Attended' },
      { userId: 'b', status: 'Attended' },
      { userId: 'c', status: 'NoShow' },
      { userId: 'd', status: 'Excused' },
    ]);
    expect(summary).toEqual({
      total: 4,
      attended: 2,
      noShow: 1,
      excused: 1,
      rate: 2 / 3,
    });
    expect(summarizeMarks([]).rate).toBe(0);
  });

  it('формирует запрос к API и проверяет заполненность', () => {
    const marks = [
      { userId: 'a', status: 'Attended' as const },
      { userId: 'b', status: 'NoShow' as const },
    ];
    expect(toAttendanceRequest(marks)).toEqual({ marks });
    expect(canSubmitAttendance(marks)).toBe(true);
    expect(canSubmitAttendance([])).toBe(false);
  });

  it('маппит статусы на подписи и tone', () => {
    expect(getAttendanceOption('Attended')).toMatchObject({
      label: 'Пришёл',
      tone: 'success',
    });
    expect(getAttendanceOption('NoShow').tone).toBe('danger');
    expect(getAttendanceOption('Excused').tone).toBe('warning');
    expect(getAttendanceRateTone(0.95)).toBe('success');
    expect(getAttendanceRateTone(0.75)).toBe('warning');
    expect(getAttendanceRateTone(0.4)).toBe('danger');
    expect(getAttendanceRateTone(0)).toBe('neutral');
  });
});
