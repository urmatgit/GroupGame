from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")
p = root / "apps/admin-web/src/pages/player/PlayerGamePage.tsx"
raw = p.read_bytes()
bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")

def repl(old, new):
    global text
    if old not in text:
        print("WARN", old[:70].replace("\n", " "))
        return
    text = text.replace(old, new, 1)
    print("OK")

repl("import { Badge } from '@/components/ui/Badge';",
     "import { Avatar } from '@/components/ui/Avatar';\nimport { Badge } from '@/components/ui/Badge';")
repl("import { PageHeader, BackLink } from '@/components/ui/PageHeader';",
     "import { PageHeader, BackLink } from '@/components/ui/PageHeader';\nimport { RichText } from '@/components/ui/RichText';")

# format labels helper after imports/constants: insert before component
marker = "export function PlayerGamePage() {"
helper = """const FORMAT_LABEL: Record<string, string> = {
  Game: ru.player.catalog.formatGame,
  Training: ru.player.catalog.formatTraining,
  Leisure: ru.player.catalog.formatLeisure,
  Meetup: ru.player.catalog.formatMeetup,
};

export function PlayerGamePage() {"""
repl(marker, helper)

# upload mutation after invalidateGame definition
repl("""  const invalidateGame = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['player', 'game', id] }),
      queryClient.invalidateQueries({ queryKey: ['player', 'participants', id] }),
""",
    """  const uploadPhotoMutation = useMutation({
    mutationFn: (file: File) => playerApi.uploadGamePhoto(id, file),
    onSuccess: async () => {
      toast.success(ru.toast.saved);
      await invalidateGame();
    },
    onError: (error) =>
      toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });

  const invalidateGame = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['player', 'game', id] }),
      queryClient.invalidateQueries({ queryKey: ['player', 'participants', id] }),
""")

# subtitle add format
repl("""          <span className="row-gap">
            <span>{game.sportName}</span>
            {game.levelName ? <span>· {game.levelName}</span> : null}
            <span>· {formatGamePrice(game)}</span>
          </span>""",
    """          <span className="row-gap">
            <Badge tone="info">{FORMAT_LABEL[game.format] ?? game.format}</Badge>
            <span>{game.sportName}</span>
            {game.levelName ? <span>· {game.levelName}</span> : null}
            <span>· {formatGamePrice(game)}</span>
          </span>""")

# cover + upload UI after PageHeader closing (before cancelled banner)
anchor = """      {game.status === 'Cancelled' ? (
        <ErrorBanner error={new Error(ru.player.game.cancelledBanner)} />
      ) : null}"""
cover = """      {game.coverImageUrl ? (
        <img className="player-game__cover" src={game.coverImageUrl} alt={game.venueName ?? game.name} />
      ) : null}
      {isOrganizer ? (
        <label className="photo-upload">
          <span>{game.coverImageUrl ? ru.player.game.uploadPhoto : ru.player.game.coverPhoto}</span>
          <input
            type="file"
            accept="image/jpeg,image/png,image/webp,image/gif"
            onChange={(event) => {
              const file = event.target.files?.[0];
              if (file) uploadPhotoMutation.mutate(file);
              event.target.value = '';
            }}
            disabled={uploadPhotoMutation.isPending}
          />
          {uploadPhotoMutation.isPending ? <span className="text-sm muted">{ru.player.game.uploadingPhoto}</span> : null}
          <span className="field__hint">{ru.player.game.coverPhotoHint}</span>
        </label>
      ) : null}

      {game.status === 'Cancelled' ? (
        <ErrorBanner error={new Error(ru.player.game.cancelledBanner)} />
      ) : null}"""
repl(anchor, cover)

# description rich text
repl("""                <p className="text-pre">{game.description}</p>""",
     """                <RichText text={game.description} />""")

# participant main row
repl("""                    <li key={participant.userId} className="participant-list__item">
                      <span className="participant-list__name">
                        {participant.displayName}
                        {participant.userId === user?.id ? <span className="text-sm muted"> (вы)</span> : null}
                        {participant.isOrganizer ? (
                          <Badge tone="info" className="ml-6">
                            {ru.player.myGames.organizerBadge}
                          </Badge>
                        ) : null}
                      </span>""",
    """                    <li key={participant.userId} className="participant-list__item">
                      <span className="participant-list__name">
                        <Avatar size="sm" name={participant.displayName} photoUrl={participant.photoUrl} />
                        <span className="participant-list__person">
                          <span>
                            {participant.displayName}
                            {participant.userId === user?.id ? <span className="text-sm muted"> (вы)</span> : null}
                            {participant.isOrganizer ? (
                              <Badge tone="info" className="ml-6">
                                {ru.player.myGames.organizerBadge}
                              </Badge>
                            ) : null}
                          </span>
                          <span className="participant-list__meta text-sm muted">
                            {participant.levelName ? `${ru.player.game.participantLevel}: ${participant.levelName}` : null}
                            {participant.levelName && participant.reliability != null ? ' · ' : null}
                            {participant.reliability != null
                              ? `${ru.player.game.participantReliability}: ${participant.reliability}%`
                              : null}
                            {!participant.levelName && participant.reliability == null
                              ? ru.player.game.noReliability
                              : null}
                          </span>
                        </span>
                      </span>""")

# waitlist row add avatar/meta modestly
repl("""                      <li key={participant.userId} className="participant-list__item">
                        <span className="participant-list__name">
                          <span className="participant-list__queue">{participant.queuePosition ?? '—'}</span>
                          {participant.displayName}
                        </span>""",
    """                      <li key={participant.userId} className="participant-list__item">
                        <span className="participant-list__name">
                          <span className="participant-list__queue">{participant.queuePosition ?? '—'}</span>
                          <Avatar size="sm" name={participant.displayName} photoUrl={participant.photoUrl} />
                          <span className="participant-list__person">
                            <span>{participant.displayName}</span>
                            <span className="participant-list__meta text-sm muted">
                              {participant.levelName ? `${ru.player.game.participantLevel}: ${participant.levelName}` : null}
                              {participant.levelName && participant.reliability != null ? ' · ' : null}
                              {participant.reliability != null
                                ? `${ru.player.game.participantReliability}: ${participant.reliability}%`
                                : null}
                            </span>
                          </span>
                        </span>""")

p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("PlayerGamePage patched")
