import { useLocalSearchParams, useRouter } from 'expo-router';
import { Crown, ListOrdered, Users } from 'lucide-react-native';
import { useState } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import type { GameParticipantDto } from '@/api/types';
import { AppText } from '@/components/ui/AppText';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { ParticipantRow } from '@/components/domain/ParticipantRow';
import { ScreenHeader } from '@/components/ui/Screen';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState, Notice } from '@/components/ui/States';
import { TextField } from '@/components/ui/TextField';
import { colors, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useGame, useGameParticipants } from '@/hooks/queries';
import { usePromoteParticipant, useRemoveParticipant } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';
import { canManageGame, getOccupancy, isOrganizer, sortWaitlist } from '@/lib/participation';

type SheetMode = 'none' | 'remove' | 'promote';

export default function ParticipantsScreen() {
  const params = useLocalSearchParams<{ id: string }>();
  const gameId = typeof params.id === 'string' ? params.id : undefined;
  const router = useRouter();
  const { user } = useAuth();

  const gameQuery = useGame(gameId);
  const participantsQuery = useGameParticipants(gameId);
  const removeMutation = useRemoveParticipant(gameId);
  const promoteMutation = usePromoteParticipant(gameId);

  const [mode, setMode] = useState<SheetMode>('none');
  const [selected, setSelected] = useState<GameParticipantDto | null>(null);
  const [reason, setReason] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);

  const game = gameQuery.data;
  const canManage = game ? canManageGame(game, user?.id) : false;
  const main = participantsQuery.data?.main ?? [];
  const waitlist = sortWaitlist(participantsQuery.data?.waitlist ?? []);
  const occupancy = game ? getOccupancy(game) : null;

  const closeSheet = (): void => {
    setMode('none');
    setSelected(null);
    setReason('');
    setActionError(null);
  };

  const confirmRemove = (): void => {
    if (!selected) return;
    removeMutation.mutate(
      { userId: selected.userId, reason: reason.trim() || undefined },
      {
        onSuccess: () => {
          closeSheet();
          void participantsQuery.refetch();
        },
        onError: (error) => setActionError(describeError(error).message),
      },
    );
  };

  const confirmPromote = (): void => {
    if (!selected) return;
    promoteMutation.mutate(selected.userId, {
      onSuccess: () => {
        closeSheet();
        void participantsQuery.refetch();
      },
      onError: (error) => setActionError(describeError(error).message),
    });
  };

  if (participantsQuery.isLoading || gameQuery.isLoading) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.participants.title} onBack={() => router.back()} />
        <View style={styles.skeletonWrap}>
          <FormSkeleton />
        </View>
      </SafeAreaView>
    );
  }

  if (participantsQuery.isError) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.participants.title} onBack={() => router.back()} />
        <ErrorState
          error={participantsQuery.error}
          title={strings.participants.errorTitle}
          onRetry={() => void participantsQuery.refetch()}
        />
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.participants.title}
        subtitle={game?.name}
        onBack={() => router.back()}
      />
      <ScrollView contentContainerStyle={styles.content} showsVerticalScrollIndicator={false}>
        {!canManage ? (
          <Notice tone="neutral" message={strings.participants.onlyOrganizerHint} />
        ) : null}

        <Card style={styles.card}>
          <View style={styles.sectionHeader}>
            <View style={styles.sectionTitle}>
              <Users size={18} color={colors.primary} strokeWidth={2.2} />
              <AppText variant="h3">{strings.participants.main}</AppText>
            </View>
            <AppText variant="bodySm" color={colors.muted}>
              {main.length}
              {occupancy ? ` / ${occupancy.maxPlayers}` : ''}
            </AppText>
          </View>
          {main.length === 0 ? (
            <EmptyState compact title={strings.participants.emptyMain} />
          ) : (
            main.map((participant) => (
              <ParticipantRow
                key={participant.userId}
                participant={participant}
                isOrganizer={game ? isOrganizer(game, participant.userId) : false}
                isMe={participant.userId === user?.id}
                canManage={canManage}
                onRemove={
                  canManage
                    ? () => {
                        setSelected(participant);
                        setMode('remove');
                      }
                    : undefined
                }
              />
            ))
          )}
        </Card>

        <Card style={styles.card}>
          <View style={styles.sectionHeader}>
            <View style={styles.sectionTitle}>
              <ListOrdered size={18} color={colors.warning} strokeWidth={2.2} />
              <AppText variant="h3">{strings.participants.waitlist}</AppText>
            </View>
            <AppText variant="bodySm" color={colors.muted}>
              {waitlist.length}
            </AppText>
          </View>
          {waitlist.length === 0 ? (
            <EmptyState compact title={strings.participants.emptyWaitlist} />
          ) : (
            waitlist.map((participant, index) => (
              <ParticipantRow
                key={participant.userId}
                participant={participant}
                showQueuePosition={participant.queuePosition ?? index + 1}
                isMe={participant.userId === user?.id}
                canManage={canManage}
                onPromote={
                  canManage
                    ? () => {
                        setSelected(participant);
                        setMode('promote');
                      }
                    : undefined
                }
                onRemove={
                  canManage
                    ? () => {
                        setSelected(participant);
                        setMode('remove');
                      }
                    : undefined
                }
              />
            ))
          )}
        </Card>
      </ScrollView>

      <BottomSheet
        visible={mode !== 'none'}
        onClose={closeSheet}
        title={
          mode === 'promote'
            ? strings.participants.promoteConfirmTitle
            : strings.participants.removeTitle
        }
        subtitle={selected?.displayName}
        footer={
          mode === 'promote' ? (
            <Button
              label={promoteMutation.isPending ? strings.common.loading : strings.participants.promote}
              icon={Crown}
              loading={promoteMutation.isPending}
              onPress={confirmPromote}
            />
          ) : (
            <Button
              label={removeMutation.isPending ? strings.common.loading : strings.participants.removeConfirm}
              variant="danger"
              loading={removeMutation.isPending}
              onPress={confirmRemove}
            />
          )
        }
      >
        {actionError ? <Notice tone="danger" message={actionError} /> : null}
        {mode === 'promote' ? (
          <Notice
            tone="primary"
            message={
              selected ? strings.participants.promoteConfirmText(selected.displayName) : ''
            }
          />
        ) : (
          <>
            <Notice
              tone="warning"
              message={selected ? strings.participants.removeText(selected.displayName) : ''}
            />
            <TextField
              label={strings.participants.removeReason}
              value={reason}
              onChangeText={setReason}
              placeholder={strings.participants.removeReasonPlaceholder}
              multiline
              numberOfLines={2}
            />
          </>
        )}
      </BottomSheet>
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
  card: {
    gap: spacing.xs,
  },
  sectionHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: spacing.md,
    marginBottom: spacing.xs,
  },
  sectionTitle: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.sm,
  },
});
