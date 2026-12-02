import { Check, Plus, UserPlus, Users } from 'lucide-react-native';
import { useMemo, useState } from 'react';
import { Pressable, StyleSheet, View } from 'react-native';

import type { GameDto, GameParticipantDto } from '@/api/types';
import { Avatar } from '@/components/ui/Avatar';
import { AppText } from '@/components/ui/AppText';
import { Button } from '@/components/ui/Button';
import { Card, Divider } from '@/components/ui/Card';
import { Notice } from '@/components/ui/States';
import { TextField } from '@/components/ui/TextField';
import { colors, radius, spacing } from '@/design/tokens';
import { useAddGameTeamMembers, useCreateGameTeam, useJoinGameTeam } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';

type Props = {
  game: GameDto;
  participants: GameParticipantDto[] | undefined;
  currentUserId: string | undefined;
};

/** Турнирные команды: создание, вступление и набор игроков капитаном. */
export function TournamentTeamsCard({ game, participants, currentUserId }: Props) {
  const createMutation = useCreateGameTeam(game.id);
  const joinMutation = useJoinGameTeam(game.id);
  const addMutation = useAddGameTeamMembers(game.id);
  const [name, setName] = useState('');
  const [showCreate, setShowCreate] = useState(false);
  const [membersTeamId, setMembersTeamId] = useState<string | null>(null);
  const [selected, setSelected] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);

  const teams = game.teams ?? [];
  const allParticipants = useMemo(
    () => [...(participants ?? [])].filter((item) => item.status === 'Main' || item.status === 'Waitlist'),
    [participants],
  );
  const myTeam = teams.find((team) => team.members.some((member) => member.userId === currentUserId));
  const isOrganizer = game.organizer?.id === currentUserId || game.organizerId === currentUserId;
  const isParticipant = allParticipants.some((item) => item.userId === currentUserId);
  const canCreate = !myTeam && (isOrganizer || Boolean(game.allowPlayerTeams && isParticipant));
  const canJoin = Boolean(game.allowPlayerTeams && isParticipant && !myTeam);
  const inAnyTeam = new Set(teams.flatMap((team) => team.members.map((member) => member.userId)));
  const available = allParticipants.filter((item) => !inAnyTeam.has(item.userId));

  if (game.format !== 'Tournament') return null;

  const run = async (action: () => Promise<unknown>) => {
    setError(null);
    try {
      await action();
    } catch (cause) {
      setError(describeError(cause).message);
    }
  };

  const createTeam = () => {
    if (!name.trim()) return;
    void run(async () => {
      await createMutation.mutateAsync(name.trim());
      setName('');
      setShowCreate(false);
    });
  };

  const toggle = (userId: string) => {
    setSelected((current) =>
      current.includes(userId) ? current.filter((id) => id !== userId) : [...current, userId],
    );
  };

  const addMembers = () => {
    if (!membersTeamId || selected.length === 0) return;
    void run(async () => {
      await addMutation.mutateAsync({ teamId: membersTeamId, userIds: selected });
      setSelected([]);
      setMembersTeamId(null);
    });
  };

  return (
    <Card style={styles.card}>
      <View style={styles.head}>
        <View style={styles.titleRow}>
          <Users size={20} color={colors.primary} strokeWidth={2.2} />
          <AppText variant="h3">{strings.tournament.title}</AppText>
        </View>
        <AppText variant="caption" color={colors.muted}>
          {strings.tournament.info(game.maxTeams ?? 0, game.maxTeamSize ?? 0)}
        </AppText>
      </View>

      {error ? <Notice tone="danger" message={error} /> : null}

      {teams.length === 0 ? (
        <View style={styles.empty}>
          <AppText variant="bodySm" color={colors.muted}>{strings.tournament.noTeams}</AppText>
          <AppText variant="caption" color={colors.mutedLight}>{strings.tournament.noTeamsHint}</AppText>
        </View>
      ) : (
        teams.map((team) => {
          const isCaptain = team.captainUserId === currentUserId;
          const canAdd = isOrganizer || isCaptain;
          return (
            <View key={team.id} style={styles.team}>
              <View style={styles.teamTop}>
                <View style={styles.teamNameBlock}>
                  <AppText variant="body" style={styles.teamName}>{team.name}</AppText>
                  <AppText variant="caption" color={colors.muted}>
                    {strings.tournament.membersCount(team.memberCount, team.maxMembers)}
                    {team.isFull ? ` · ${strings.tournament.full}` : ''}
                  </AppText>
                </View>
                {canJoin && !team.isFull ? (
                  <Button
                    label={strings.tournament.joinTeam}
                    size="sm"
                    variant="secondary"
                    loading={joinMutation.isPending}
                    onPress={() => void run(() => joinMutation.mutateAsync(team.id))}
                  />
                ) : null}
              </View>
              <View style={styles.members}>
                {team.members.map((member) => (
                  <View key={member.userId} style={styles.member}>
                    <Avatar name={member.displayName} photoUrl={member.photoUrl} size={28} />
                    <AppText variant="caption" numberOfLines={1} style={styles.memberName}>
                      {member.displayName}
                      {member.userId === team.captainUserId ? ` · ${strings.tournament.captain}` : ''}
                    </AppText>
                  </View>
                ))}
              </View>
              {canAdd ? (
                <Button
                  label={strings.tournament.addPlayers}
                  size="sm"
                  variant="ghost"
                  icon={UserPlus}
                  disabled={team.isFull || available.length === 0}
                  onPress={() => {
                    setMembersTeamId(membersTeamId === team.id ? null : team.id);
                    setSelected([]);
                  }}
                />
              ) : null}
              {membersTeamId === team.id ? (
                <View style={styles.picker}>
                  <AppText variant="caption" color={colors.muted}>{strings.tournament.choosePlayers}</AppText>
                  {available.length === 0 ? (
                    <AppText variant="caption" color={colors.mutedLight}>{strings.tournament.noPlayers}</AppText>
                  ) : (
                    available.map((participant) => {
                      const active = selected.includes(participant.userId);
                      return (
                        <Pressable
                          key={participant.userId}
                          onPress={() => toggle(participant.userId)}
                          style={[styles.option, active ? styles.optionActive : null]}
                        >
                          <Avatar name={participant.displayName} photoUrl={participant.photoUrl} size={28} />
                          <AppText variant="bodySm" style={styles.optionName} numberOfLines={1}>
                            {participant.displayName}
                          </AppText>
                          {active ? <Check size={18} color={colors.primary} strokeWidth={2.5} /> : <Plus size={18} color={colors.muted} />}
                        </Pressable>
                      );
                    })
                  )}
                  <Button
                    label={strings.tournament.savePlayers}
                    size="sm"
                    loading={addMutation.isPending}
                    disabled={selected.length === 0 || selected.length + team.memberCount > team.maxMembers}
                    onPress={addMembers}
                  />
                </View>
              ) : null}
              <Divider />
            </View>
          );
        })
      )}

      {canCreate ? (
        showCreate ? (
          <View style={styles.createForm}>
            <TextField
              label={strings.tournament.teamName}
              placeholder={strings.tournament.teamNamePlaceholder}
              value={name}
              onChangeText={setName}
              maxLength={80}
            />
            <Button
              label={strings.tournament.createTeam}
              loading={createMutation.isPending}
              disabled={!name.trim()}
              onPress={createTeam}
            />
            <Button label={strings.common.cancel} variant="ghost" size="sm" onPress={() => setShowCreate(false)} />
          </View>
        ) : (
          <Button
            label={strings.tournament.createTeam}
            icon={Plus}
            variant="secondary"
            onPress={() => setShowCreate(true)}
          />
        )
      ) : !isParticipant ? (
        <AppText variant="caption" color={colors.muted}>{strings.tournament.needJoin}</AppText>
      ) : null}
    </Card>
  );
}

const styles = StyleSheet.create({
  card: { gap: spacing.sm },
  head: { gap: spacing.xs },
  titleRow: { flexDirection: 'row', alignItems: 'center', gap: spacing.xs },
  empty: { gap: spacing.xs, paddingVertical: spacing.sm },
  team: { gap: spacing.sm, paddingVertical: spacing.xs },
  teamTop: { flexDirection: 'row', alignItems: 'center', gap: spacing.sm },
  teamNameBlock: { flex: 1, gap: 2 },
  teamName: { fontWeight: '600' },
  members: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.xs },
  member: { flexDirection: 'row', alignItems: 'center', gap: 4, paddingRight: spacing.sm },
  memberName: { maxWidth: 140 },
  picker: { gap: spacing.xs, padding: spacing.sm, backgroundColor: colors.bg, borderRadius: radius.md },
  option: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.xs,
    paddingVertical: 6,
    paddingHorizontal: spacing.xs,
    borderRadius: radius.sm,
  },
  optionActive: { backgroundColor: colors.primary50 },
  optionName: { flex: 1 },
  createForm: { gap: spacing.sm },
});
