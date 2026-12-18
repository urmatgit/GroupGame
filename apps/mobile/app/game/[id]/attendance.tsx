import { useLocalSearchParams, useRouter } from 'expo-router';
import { Check, ClipboardCheck, X, ShieldQuestion } from 'lucide-react-native';
import type { LucideIcon } from 'lucide-react-native';
import { useEffect, useMemo, useState } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import type { AttendanceStatus } from '@/api/types';
import { AppText } from '@/components/ui/AppText';
import { Avatar } from '@/components/ui/Avatar';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { ProgressBar } from '@/components/ui/ProgressBar';
import { ScreenHeader } from '@/components/ui/Screen';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState, Notice } from '@/components/ui/States';
import { colors, radius, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useGame, useGameAttendance, useGameParticipants } from '@/hooks/queries';
import { useSubmitAttendance } from '@/hooks/mutations';
import { strings } from '@/i18n';
import {
  ATTENDANCE_OPTIONS,
  createDefaultMarks,
  getMarkFor,
  setAllMarks,
  setMark,
  setPaid,
  summarizeMarks,
  toAttendanceRequest,
  type AttendanceMark,
} from '@/lib/attendance';
import { describeError } from '@/lib/errors';
import { canMarkAttendance } from '@/lib/participation';
import { formatPercent } from '@/lib/datetime';

const OPTION_ICONS: Record<AttendanceStatus, LucideIcon> = {
  Attended: Check,
  NoShow: X,
  Excused: ShieldQuestion,
};

export default function AttendanceScreen() {
  const params = useLocalSearchParams<{ id: string }>();
  const gameId = typeof params.id === 'string' ? params.id : undefined;
  const router = useRouter();
  const { user } = useAuth();

  const gameQuery = useGame(gameId);
  const participantsQuery = useGameParticipants(gameId);
  const attendanceQuery = useGameAttendance(gameId);
  const submitMutation = useSubmitAttendance(gameId);

  const [marks, setMarks] = useState<AttendanceMark[]>([]);
  const [initialized, setInitialized] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  const game = gameQuery.data;
  const participants = participantsQuery.data;
  const allParticipants = useMemo(
    () => [...(participants?.main ?? []), ...(participants?.waitlist ?? [])],
    [participants],
  );

  useEffect(() => {
    if (initialized || allParticipants.length === 0 || attendanceQuery.isLoading) return;
    const existing = attendanceQuery.data?.marks ?? [];
    if (existing.length === 0) {
      setMarks(createDefaultMarks(allParticipants));
    } else {
      const byUser = new Map(existing.map((mark) => [mark.userId, mark]));
      setMarks(
        allParticipants.map((participant) => {
          const mark = byUser.get(participant.userId);
          return {
            userId: participant.userId,
            status: mark?.status ?? 'Attended',
            paid: mark?.paid !== false,
          };
        }),
      );
    }
    setInitialized(true);
  }, [allParticipants, attendanceQuery.data, attendanceQuery.isLoading, initialized]);

  const canMark = game ? canMarkAttendance(game, user?.id) : false;
  const summary = summarizeMarks(marks);

  const save = (): void => {
    setActionError(null);
    submitMutation.mutate(toAttendanceRequest(marks), {
      onSuccess: () => {
        setSaved(true);
        void gameQuery.refetch();
        void participantsQuery.refetch();
        void attendanceQuery.refetch();
      },
      onError: (error) => setActionError(describeError(error).message),
    });
  };

  if (gameQuery.isLoading || participantsQuery.isLoading) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.attendance.title} onBack={() => router.back()} />
        <View style={styles.skeletonWrap}>
          <FormSkeleton />
        </View>
      </SafeAreaView>
    );
  }

  if (gameQuery.isError || participantsQuery.isError) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.attendance.title} onBack={() => router.back()} />
        <ErrorState
          error={gameQuery.error ?? participantsQuery.error}
          onRetry={() => {
            void gameQuery.refetch();
            void participantsQuery.refetch();
          }}
        />
      </SafeAreaView>
    );
  }

  if (!game || allParticipants.length === 0) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.attendance.title} onBack={() => router.back()} />
        <EmptyState
          icon={ClipboardCheck}
          title={strings.attendance.emptyTitle}
          message={strings.attendance.emptyText}
        />
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.attendance.title}
        subtitle={game.name}
        onBack={() => router.back()}
      />
      <ScrollView
        contentContainerStyle={styles.content}
        showsVerticalScrollIndicator={false}
        keyboardShouldPersistTaps="handled"
      >
        {!canMark ? (
          <Notice tone="warning" message={strings.attendance.notCompleted} />
        ) : (
          <Notice tone="primary" message={strings.attendance.infoText} />
        )}

        <Card style={styles.summaryCard}>
          <View style={styles.summaryRow}>
            <AppText variant="h3">{strings.attendance.summary(summary.attended, summary.total)}</AppText>
            <AppText variant="bodySm" color={colors.muted}>
              {strings.attendance.rate}: {formatPercent(summary.rate)}
            </AppText>
          </View>
          <ProgressBar value={summary.rate} tone="success" />
          <View style={styles.summaryStats}>
            <AppText variant="caption" color={colors.success}>
              {strings.attendance.attended}: {summary.attended}
            </AppText>
            <AppText variant="caption" color={colors.danger}>
              {strings.attendance.noShow}: {summary.noShow}
            </AppText>
            <AppText variant="caption" color={colors.warning}>
              {strings.attendance.excused}: {summary.excused}
            </AppText>
          </View>
        </Card>

        {canMark ? (
          <Button
            label={strings.attendance.allAttended}
            variant="secondary"
            size="sm"
            onPress={() => setMarks(setAllMarks(marks, allParticipants, 'Attended'))}
          />
        ) : null}

        {allParticipants.map((participant) => {
          const current = getMarkFor(marks, participant.userId);
          const paid = marks.find((mark) => mark.userId === participant.userId)?.paid ?? true;
          return (
            <Card key={participant.userId} style={styles.participantCard}>
              <View style={styles.participantHeader}>
                <Avatar
                  name={participant.displayName}
                  photoUrl={participant.photoUrl}
                  size={40}
                />
                <View style={styles.flex}>
                  <AppText variant="bodyStrong" numberOfLines={1}>
                    {participant.displayName}
                  </AppText>
                  <AppText variant="caption" color={colors.muted}>
                    {participant.status === 'Waitlist'
                      ? strings.participants.queueLabel(participant.queuePosition ?? 0)
                      : strings.participants.mainLabel}
                  </AppText>
                </View>
              </View>
              <Pressable
                onPress={() => canMark && setMarks(setPaid(marks, participant.userId, !paid))}
                disabled={!canMark}
                accessibilityRole="checkbox"
                accessibilityLabel={strings.attendance.paid}
                accessibilityState={{ checked: paid, disabled: !canMark }}
                style={styles.paidRow}
              >
                <View style={[styles.checkbox, paid ? styles.checkboxChecked : null, !canMark ? styles.optionDisabled : null]}>
                  {paid ? <Check size={14} color={colors.white} strokeWidth={3} /> : null}
                </View>
                <AppText variant="bodySm" color={colors.ink}>
                  {strings.attendance.paid}
                </AppText>
              </Pressable>
              <View style={styles.optionsRow}>
                {ATTENDANCE_OPTIONS.map((option) => {
                  const selected = current === option.value;
                  const Icon = OPTION_ICONS[option.value];
                  return (
                    <Pressable
                      key={option.value}
                      onPress={() => canMark && setMarks(setMark(marks, participant.userId, option.value))}
                      disabled={!canMark}
                      accessibilityRole="button"
                      accessibilityLabel={option.label}
                      accessibilityState={{ selected, disabled: !canMark }}
                      style={[
                        styles.option,
                        selected ? styles.optionSelected : null,
                        !canMark ? styles.optionDisabled : null,
                      ]}
                    >
                      <Icon
                        size={16}
                        color={selected ? colors.white : colors.muted}
                        strokeWidth={2.4}
                      />
                      <AppText
                        variant="caption"
                        color={selected ? colors.white : colors.muted}
                        numberOfLines={1}
                      >
                        {option.shortLabel}
                      </AppText>
                    </Pressable>
                  );
                })}
              </View>
            </Card>
          );
        })}

        {actionError ? <Notice tone="danger" message={actionError} /> : null}
        {saved ? (
          <Notice tone="success" title={strings.attendance.successTitle} message={strings.attendance.successText} />
        ) : null}

        {canMark ? (
          <Button
            label={submitMutation.isPending ? strings.attendance.submitting : strings.attendance.submit}
            icon={ClipboardCheck}
            loading={submitMutation.isPending}
            onPress={save}
            style={styles.submit}
          />
        ) : null}
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: {
    flex: 1,
    backgroundColor: colors.bg,
  },
  skeletonWrap: {
    padding: spacing.xl,
  },
  content: {
    paddingHorizontal: spacing.xl,
    paddingBottom: spacing.huge,
    gap: spacing.md,
  },
  summaryCard: {
    gap: spacing.sm,
  },
  summaryRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: spacing.sm,
  },
  summaryStats: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
  },
  participantCard: {
    gap: spacing.md,
  },
  participantHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
  },
  flex: {
    flex: 1,
    gap: 2,
  },
  paidRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
    marginTop: spacing.sm,
    alignSelf: 'flex-start',
    paddingVertical: 4,
  },
  checkbox: {
    width: 22,
    height: 22,
    borderRadius: 6,
    borderWidth: 2,
    borderColor: colors.line,
    backgroundColor: colors.surface,
    alignItems: 'center',
    justifyContent: 'center',
  },
  checkboxChecked: {
    borderColor: colors.primary,
    backgroundColor: colors.primary,
  },
  optionsRow: {
    flexDirection: 'row',
    gap: spacing.xs,
  },
  option: {
    flex: 1,
    minHeight: 44,
    borderRadius: radius.md,
    borderWidth: 1,
    borderColor: colors.line,
    backgroundColor: colors.surface,
    alignItems: 'center',
    justifyContent: 'center',
    flexDirection: 'row',
    gap: spacing.xs,
    paddingHorizontal: spacing.xs,
  },
  optionSelected: {
    backgroundColor: colors.primary,
    borderColor: colors.primary,
  },
  optionDisabled: {
    opacity: 0.6,
  },
  submit: {
    marginTop: spacing.sm,
  },
});
