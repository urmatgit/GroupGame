import type { AttendanceStatus, GameParticipantDto, SubmitAttendanceRequest } from '@/api/types';
import type { Tone } from '@/design/tokens';
import { strings } from '@/i18n';

export type AttendanceMark = { userId: string; status: AttendanceStatus; paid?: boolean };

export type AttendanceOption = {
  value: AttendanceStatus;
  label: string;
  shortLabel: string;
  tone: Tone;
};

export const ATTENDANCE_OPTIONS: AttendanceOption[] = [
  {
    value: 'Attended',
    label: strings.attendance.attended,
    shortLabel: strings.attendance.attended,
    tone: 'success',
  },
  {
    value: 'NoShow',
    label: strings.attendance.noShow,
    shortLabel: strings.attendance.noShow,
    tone: 'danger',
  },
  {
    value: 'Excused',
    label: strings.attendance.excused,
    shortLabel: strings.attendance.excused,
    tone: 'warning',
  },
];

export function getAttendanceOption(status: AttendanceStatus): AttendanceOption {
  return ATTENDANCE_OPTIONS.find((option) => option.value === status) ?? ATTENDANCE_OPTIONS[0]!;
}

export function isAttendanceStatus(value: string): value is AttendanceStatus {
  return value === 'Attended' || value === 'NoShow' || value === 'Excused';
}

/** По умолчанию все участники основного состава отмечены как пришедшие. */
export function createDefaultMarks(participants: GameParticipantDto[]): AttendanceMark[] {
  return participants
    .filter((participant) => participant.status === 'Main' || participant.status === 'Waitlist')
    .map((participant) => ({ userId: participant.userId, status: 'Attended' as AttendanceStatus, paid: true }));
}

export function getMarkFor(marks: AttendanceMark[], userId: string): AttendanceStatus | null {
  return marks.find((mark) => mark.userId === userId)?.status ?? null;
}

export function setMark(marks: AttendanceMark[], userId: string, status: AttendanceStatus): AttendanceMark[] {
  const existing = marks.findIndex((mark) => mark.userId === userId);
  if (existing === -1) return [...marks, { userId, status, paid: true }];
  const next = [...marks];
  next[existing] = { ...next[existing]!, status };
  return next;
}

export function setPaid(marks: AttendanceMark[], userId: string, paid: boolean): AttendanceMark[] {
  const existing = marks.findIndex((mark) => mark.userId === userId);
  if (existing === -1) return [...marks, { userId, status: 'Attended', paid }];
  const next = [...marks];
  next[existing] = { ...next[existing]!, paid };
  return next;
}

/** Переключение по кругу: Пришёл → Не пришёл → Уважительная → Пришёл. */
export function cycleMark(marks: AttendanceMark[], userId: string): AttendanceMark[] {
  const current = getMarkFor(marks, userId) ?? 'Attended';
  const order: AttendanceStatus[] = ['Attended', 'NoShow', 'Excused'];
  const index = order.indexOf(current);
  const nextStatus = order[(index + 1) % order.length] ?? 'Attended';
  return setMark(marks, userId, nextStatus);
}

export function setAllMarks(
  marks: AttendanceMark[],
  participants: GameParticipantDto[],
  status: AttendanceStatus,
): AttendanceMark[] {
  const base = new Map(marks.map((mark) => [mark.userId, mark.status] as const));
  const paidBase = new Map(marks.map((mark) => [mark.userId, mark.paid] as const));
  return participants
    .filter((participant) => participant.status === 'Main' || participant.status === 'Waitlist')
    .map((participant) => {
      const paid = paidBase.get(participant.userId);
      const mark: AttendanceMark = {
        userId: participant.userId,
        status: base.get(participant.userId) ?? status,
      };
      if (paid !== undefined) mark.paid = paid;
      return mark;
    });
}

export type AttendanceSummary = {
  total: number;
  attended: number;
  noShow: number;
  excused: number;
  /** 0..1 — доля пришедших от пришедших+неявившихся. */
  rate: number;
};

export function summarizeMarks(marks: AttendanceMark[]): AttendanceSummary {
  let attended = 0;
  let noShow = 0;
  let excused = 0;
  for (const mark of marks) {
    if (mark.status === 'Attended') attended += 1;
    else if (mark.status === 'NoShow') noShow += 1;
    else if (mark.status === 'Excused') excused += 1;
  }
  const total = marks.length;
  const basis = attended + noShow;
  return { total, attended, noShow, excused, rate: basis > 0 ? attended / basis : 0 };
}

export function toAttendanceRequest(marks: AttendanceMark[]): SubmitAttendanceRequest {
  return {
    marks: marks.map((mark) => ({ userId: mark.userId, status: mark.status, paid: mark.paid })),
  };
}

export function canSubmitAttendance(marks: AttendanceMark[]): boolean {
  return marks.length > 0 && marks.every((mark) => isAttendanceStatus(mark.status));
}

export function getAttendanceRateTone(rate: number | null | undefined): Tone {
  const value = Number(rate ?? 0);
  if (!Number.isFinite(value) || value <= 0) return 'neutral';
  if (value >= 0.9) return 'success';
  if (value >= 0.7) return 'warning';
  return 'danger';
}
