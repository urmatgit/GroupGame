import { useEffect, useState } from 'react';
import { Pressable, StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import { colors, radius, spacing } from '@/design/tokens';
import { AppText } from '@/components/ui/AppText';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { SelectField } from '@/components/ui/ListRow';
import { strings } from '@/i18n';
import {
  parseDateKey,
  pad2,
  RU_MONTHS_GENITIVE,
  RU_MONTHS_NOMINATIVE,
  todayDateKey,
} from '@/lib/datetime';

const WEEKDAY_HEADERS = ['Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб', 'Вс'] as const;
const HOURS = Array.from({ length: 24 }, (_, index) => index);
const MINUTES = Array.from({ length: 12 }, (_, index) => index * 5);

function dateKeyOf(year: number, month: number, day: number): string {
  return `${year}-${pad2(month)}-${pad2(day)}`;
}

export function formatDateKey(dateKey: string | null | undefined): string {
  const parts = parseDateKey(dateKey ?? '');
  if (!parts) return '';
  return `${parts.day} ${RU_MONTHS_GENITIVE[parts.month - 1] ?? ''} ${parts.year}`;
}

export type DateFieldProps = {
  label?: string;
  value: string | null;
  onChange: (value: string) => void;
  placeholder?: string;
  error?: string | null;
  minDate?: string;
  maxDate?: string;
  style?: StyleProp<ViewStyle>;
};

/** Поле даты + календарная нижняя шторка (без нативных зависимостей). */
export function DateField({
  label,
  value,
  onChange,
  placeholder,
  error,
  minDate,
  maxDate,
  style,
}: DateFieldProps) {
  const [visible, setVisible] = useState(false);
  return (
    <>
      <SelectField
        label={label}
        value={formatDateKey(value)}
        placeholder={placeholder ?? strings.createGame.datePlaceholder}
        onPress={() => setVisible(true)}
        error={error}
        style={style}
      />
      <DatePickerSheet
        visible={visible}
        value={value}
        minDate={minDate}
        maxDate={maxDate}
        onSelect={(next) => {
          onChange(next);
          setVisible(false);
        }}
        onClose={() => setVisible(false)}
      />
    </>
  );
}

export type DatePickerSheetProps = {
  visible: boolean;
  value: string | null;
  onSelect: (value: string) => void;
  onClose: () => void;
  minDate?: string;
  maxDate?: string;
  title?: string;
};

export function DatePickerSheet({
  visible,
  value,
  onSelect,
  onClose,
  minDate,
  maxDate,
  title = strings.createGame.date,
}: DatePickerSheetProps) {
  const initial = parseDateKey(value ?? todayDateKey()) ?? {
    year: new Date().getFullYear(),
    month: new Date().getMonth() + 1,
    day: new Date().getDate(),
  };
  const [viewYear, setViewYear] = useState(initial.year);
  const [viewMonth, setViewMonth] = useState(initial.month);

  useEffect(() => {
    if (!visible) return;
    const parts = parseDateKey(value ?? todayDateKey());
    if (parts) {
      setViewYear(parts.year);
      setViewMonth(parts.month);
    }
  }, [visible, value]);

  const today = todayDateKey();
  const firstWeekday = (new Date(Date.UTC(viewYear, viewMonth - 1, 1)).getUTCDay() + 6) % 7;
  const daysInMonth = new Date(Date.UTC(viewYear, viewMonth, 0)).getUTCDate();
  const cells: Array<number | null> = [
    ...Array.from({ length: firstWeekday }, () => null),
    ...Array.from({ length: daysInMonth }, (_, index) => index + 1),
  ];
  while (cells.length % 7 !== 0) cells.push(null);

  const shiftMonth = (delta: number): void => {
    const next = new Date(Date.UTC(viewYear, viewMonth - 1 + delta, 1));
    setViewYear(next.getUTCFullYear());
    setViewMonth(next.getUTCMonth() + 1);
  };

  const isDisabled = (day: number): boolean => {
    const key = dateKeyOf(viewYear, viewMonth, day);
    if (minDate && key < minDate) return true;
    if (maxDate && key > maxDate) return true;
    return false;
  };

  return (
    <BottomSheet visible={visible} onClose={onClose} title={title} scrollable={false}>
      <View style={styles.calendarHeader}>
        <Pressable
          onPress={() => shiftMonth(-1)}
          accessibilityRole="button"
          accessibilityLabel="Предыдущий месяц"
          hitSlop={8}
          style={styles.navButton}
        >
          <AppText variant="h3" color={colors.primary}>
            ‹
          </AppText>
        </Pressable>
        <AppText variant="bodyStrong">
          {RU_MONTHS_NOMINATIVE[viewMonth - 1] ?? ''} {viewYear}
        </AppText>
        <Pressable
          onPress={() => shiftMonth(1)}
          accessibilityRole="button"
          accessibilityLabel="Следующий месяц"
          hitSlop={8}
          style={styles.navButton}
        >
          <AppText variant="h3" color={colors.primary}>
            ›
          </AppText>
        </Pressable>
      </View>
      <View style={styles.weekRow}>
        {WEEKDAY_HEADERS.map((day) => (
          <View key={day} style={styles.cell}>
            <AppText variant="caption" color={colors.muted}>
              {day}
            </AppText>
          </View>
        ))}
      </View>
      <View style={styles.grid}>
        {cells.map((day, index) => {
          if (day === null) return <View key={`empty-${index}`} style={styles.cell} />;
          const key = dateKeyOf(viewYear, viewMonth, day);
          const selected = key === value;
          const disabled = isDisabled(day);
          const isToday = key === today;
          return (
            <Pressable
              key={key}
              onPress={disabled ? undefined : () => onSelect(key)}
              disabled={disabled}
              accessibilityRole="button"
              accessibilityLabel={formatDateKey(key)}
              accessibilityState={{ selected, disabled }}
              style={[
                styles.cell,
                styles.dayCell,
                selected ? styles.daySelected : null,
                isToday && !selected ? styles.dayToday : null,
              ]}
            >
              <AppText
                variant="bodySm"
                color={selected ? colors.white : disabled ? colors.mutedLight : colors.ink}
                weight={selected || isToday ? '600' : '400'}
              >
                {day}
              </AppText>
            </Pressable>
          );
        })}
      </View>
      <View style={styles.footer}>
        <Button
          label={strings.dateTime.today}
          variant="secondary"
          size="sm"
          onPress={() => onSelect(today)}
          fullWidth={false}
        />
        <Button label={strings.common.cancel} variant="ghost" size="sm" onPress={onClose} fullWidth={false} />
      </View>
    </BottomSheet>
  );
}

export type TimeFieldProps = {
  label?: string;
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
  error?: string | null;
  style?: StyleProp<ViewStyle>;
};

export function TimeField({
  label,
  value,
  onChange,
  placeholder,
  error,
  style,
}: TimeFieldProps) {
  const [visible, setVisible] = useState(false);
  return (
    <>
      <SelectField
        label={label}
        value={value}
        placeholder={placeholder ?? strings.createGame.timePlaceholder}
        onPress={() => setVisible(true)}
        error={error}
        style={style}
      />
      <TimePickerSheet
        visible={visible}
        value={value}
        onSelect={(next) => {
          onChange(next);
          setVisible(false);
        }}
        onClose={() => setVisible(false)}
      />
    </>
  );
}

const DEFAULT_HOUR = 18;
const DEFAULT_MINUTE = 0;

export type TimePickerSheetProps = {
  visible: boolean;
  value: string;
  onSelect: (value: string) => void;
  onClose: () => void;
  title?: string;
  minuteStep?: number;
};

export function TimePickerSheet({
  visible,
  value,
  onSelect,
  onClose,
  title = strings.createGame.time,
  minuteStep = 5,
}: TimePickerSheetProps) {
  const match = /^(\d{1,2}):(\d{2})$/.exec(value.trim());
  const initialHour = match ? Number(match[1]) : DEFAULT_HOUR;
  const initialMinute = match ? Number(match[2]) : DEFAULT_MINUTE;
  const [hour, setHour] = useState(initialHour);
  const [minute, setMinute] = useState(initialMinute);

  useEffect(() => {
    if (!visible) return;
    const next = /^(\d{1,2}):(\d{2})$/.exec(value.trim());
    setHour(next ? Number(next[1]) : DEFAULT_HOUR);
    setMinute(next ? Number(next[2]) : DEFAULT_MINUTE);
  }, [visible, value]);

  const minuteOptions =
    minuteStep === 5 ? MINUTES : Array.from({ length: Math.ceil(60 / minuteStep) }, (_, index) => index * minuteStep);

  return (
    <BottomSheet
      visible={visible}
      onClose={onClose}
      title={title}
      subtitle={`${pad2(hour)}:${pad2(minute)}`}
      footer={
        <Button label={strings.common.done} onPress={() => onSelect(`${pad2(hour)}:${pad2(minute)}`)} />
      }
    >
      <AppText variant="label" color={colors.muted}>
        {strings.createGame.hoursLabel}
      </AppText>
      <View style={styles.chipsWrap}>
        {HOURS.map((item) => {
          const selected = item === hour;
          return (
            <Pressable
              key={item}
              onPress={() => setHour(item)}
              accessibilityRole="button"
              accessibilityLabel={`${item} часов`}
              accessibilityState={{ selected }}
              style={[styles.timeChip, selected ? styles.timeChipSelected : null]}
            >
              <AppText variant="bodySm" color={selected ? colors.white : colors.ink} weight={selected ? '600' : '400'}>
                {pad2(item)}
              </AppText>
            </Pressable>
          );
        })}
      </View>
      <AppText variant="label" color={colors.muted} style={styles.marginTop}>
        {strings.createGame.minutesLabel}
      </AppText>
      <View style={styles.chipsWrap}>
        {minuteOptions.map((item) => {
          const selected = item === minute;
          return (
            <Pressable
              key={item}
              onPress={() => setMinute(item)}
              accessibilityRole="button"
              accessibilityLabel={`${item} минут`}
              accessibilityState={{ selected }}
              style={[styles.timeChip, styles.minuteChip, selected ? styles.timeChipSelected : null]}
            >
              <AppText variant="bodySm" color={selected ? colors.white : colors.ink} weight={selected ? '600' : '400'}>
                {pad2(item)}
              </AppText>
            </Pressable>
          );
        })}
      </View>
    </BottomSheet>
  );
}

const styles = StyleSheet.create({
  calendarHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingVertical: spacing.sm,
  },
  navButton: {
    width: 44,
    height: 44,
    alignItems: 'center',
    justifyContent: 'center',
    borderRadius: radius.md,
    backgroundColor: colors.primary50,
  },
  weekRow: {
    flexDirection: 'row',
    marginTop: spacing.sm,
  },
  grid: {
    flexDirection: 'row',
    flexWrap: 'wrap',
  },
  cell: {
    width: `${100 / 7}%`,
    alignItems: 'center',
    justifyContent: 'center',
  },
  dayCell: {
    height: 44,
    borderRadius: radius.md,
  },
  daySelected: {
    backgroundColor: colors.primary,
  },
  dayToday: {
    backgroundColor: colors.primary50,
    borderWidth: 1,
    borderColor: colors.primary100,
  },
  footer: {
    flexDirection: 'row',
    gap: spacing.sm,
    justifyContent: 'space-between',
    marginTop: spacing.md,
  },
  chipsWrap: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.xs + 2,
    marginTop: spacing.xs,
  },
  timeChip: {
    minWidth: 44,
    height: 40,
    borderRadius: radius.sm,
    borderWidth: 1,
    borderColor: colors.line,
    alignItems: 'center',
    justifyContent: 'center',
    paddingHorizontal: spacing.xs,
  },
  minuteChip: {
    minWidth: 56,
  },
  timeChipSelected: {
    backgroundColor: colors.primary,
    borderColor: colors.primary,
  },
  marginTop: {
    marginTop: spacing.md,
  },
});
