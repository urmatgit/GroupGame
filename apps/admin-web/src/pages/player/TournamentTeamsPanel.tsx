import { useState } from 'react';

import type { GameDto, GameParticipantDto, UserDto } from '@/api/types';
import type { ApiError } from '@/api/errors';
import { playerApi } from '@/api/endpoints';
import { Avatar } from '@/components/ui/Avatar';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { ru } from '@/i18n/ru';

type Props = {
  game: GameDto;
  participants?: { main: GameParticipantDto[]; waitlist: GameParticipantDto[] };
  user: UserDto | null;
  onChanged: () => Promise<void> | void;
};

/** Турнирные команды в web-кабинете игрока. */
export function TournamentTeamsPanel({ game, participants, user, onChanged }: Props) {
  const [name, setName] = useState('');
  const [memberTeamId, setMemberTeamId] = useState<string | null>(null);
  const [selected, setSelected] = useState<string[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  if (game.format !== 'Tournament') return null;

  const teams = game.teams ?? [];
  const allParticipants = [...(participants?.main ?? []), ...(participants?.waitlist ?? [])];
  const myTeam = teams.find((team) => team.members.some((member) => member.userId === user?.id));
  const isOrganizer = game.organizer.id === user?.id;
  const isParticipant = allParticipants.some((participant) => participant.userId === user?.id);
  const canCreate = !myTeam && (isOrganizer || Boolean(game.allowPlayerTeams && isParticipant));
  const canJoin = Boolean(game.allowPlayerTeams && isParticipant && !myTeam);
  const taken = new Set(teams.flatMap((team) => team.members.map((member) => member.userId)));
  const available = allParticipants.filter((participant) => !taken.has(participant.userId));

  const run = async (action: () => Promise<unknown>): Promise<void> => {
    setBusy(true);
    setError(null);
    try {
      await action();
      await onChanged();
    } catch (cause) {
      setError((cause as ApiError).message ?? ru.errors.unknown);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Card>
      <CardHeader
        title={ru.tournament.title}
        subtitle={`${ru.tournament.maxTeamsLabel}: ${game.maxTeams ?? 0} · ${ru.tournament.maxTeamSizeLabel}: ${game.maxTeamSize ?? 0}`}
      />
      <CardBody>
        {error ? <p className="form-error">{error}</p> : null}
        {teams.length === 0 ? (
          <p className="text-sm muted">{ru.tournament.noTeams}</p>
        ) : (
          <ul className="team-list">
            {teams.map((team) => {
              const canManage = isOrganizer || team.captainUserId === user?.id;
              const pickerOpen = memberTeamId === team.id;
              return (
                <li key={team.id} className="team-card">
                  <div className="team-card__head">
                    <div>
                      <strong>{team.name}</strong>
                      <div className="text-sm muted">
                        {`${team.memberCount}/${team.maxMembers} ${ru.tournament.players}`}
                        {team.isFull ? ` · ${ru.tournament.full}` : ''}
                      </div>
                    </div>
                    {canJoin && !team.isFull ? (
                      <Button
                        size="sm"
                        variant="secondary"
                        loading={busy}
                        onClick={() => void run(() => playerApi.joinGameTeam(game.id, team.id))}
                      >
                        {ru.tournament.join}
                      </Button>
                    ) : null}
                  </div>
                  <div className="team-card__members">
                    {team.members.map((member) => (
                      <span key={member.userId} className="team-card__member">
                        <Avatar size="sm" name={member.displayName} photoUrl={member.photoUrl} />
                        {member.displayName}
                        {member.userId === team.captainUserId ? (
                          <span className="text-sm muted"> · {ru.tournament.captain}</span>
                        ) : null}
                      </span>
                    ))}
                  </div>
                  {canManage ? (
                    <Button
                      size="sm"
                      variant="ghost"
                      disabled={team.isFull || available.length === 0}
                      onClick={() => {
                        setMemberTeamId(pickerOpen ? null : team.id);
                        setSelected([]);
                      }}
                    >
                      {ru.tournament.addPlayers}
                    </Button>
                  ) : null}
                  {pickerOpen ? (
                    <div className="team-card__picker">
                      <p className="text-sm muted">{ru.tournament.choosePlayers}</p>
                      {available.length === 0 ? (
                        <p className="text-sm muted">{ru.tournament.noPlayers}</p>
                      ) : (
                        available.map((participant) => {
                          const active = selected.includes(participant.userId);
                          return (
                            <label key={participant.userId} className="checkbox">
                              <input
                                type="checkbox"
                                checked={active}
                                onChange={() =>
                                  setSelected((current) =>
                                    active
                                      ? current.filter((id) => id !== participant.userId)
                                      : [...current, participant.userId],
                                  )
                                }
                              />
                              <span className="checkbox__text">{participant.displayName}</span>
                            </label>
                          );
                        })
                      )}
                      <Button
                        size="sm"
                        loading={busy}
                        disabled={selected.length === 0 || selected.length + team.memberCount > team.maxMembers}
                        onClick={() =>
                          void run(async () => {
                            await playerApi.addGameTeamMembers(game.id, team.id, selected);
                            setSelected([]);
                            setMemberTeamId(null);
                          })
                        }
                      >
                        {ru.tournament.add}
                      </Button>
                    </div>
                  ) : null}
                </li>
              );
            })}
          </ul>
        )}

        {canCreate ? (
          <div className="team-create">
            <input
              className="input"
              value={name}
              maxLength={80}
              placeholder={ru.tournament.teamName}
              onChange={(event) => setName(event.target.value)}
            />
            <Button
              loading={busy}
              disabled={!name.trim()}
              onClick={() =>
                void run(async () => {
                  await playerApi.createGameTeam(game.id, name.trim());
                  setName('');
                })
              }
            >
              {ru.tournament.create}
            </Button>
          </div>
        ) : !isParticipant && !isOrganizer ? (
          <p className="text-sm muted">{ru.tournament.needJoin}</p>
        ) : null}
      </CardBody>
    </Card>
  );
}
