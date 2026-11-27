from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes()
    bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old, new in pairs:
        if old not in text:
            print("WARN", rel, "->", old[:70].replace("\n", " "))
            continue
        text = text.replace(old, new, 1)
        print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# ---------------- CatalogPage: format filter ----------------
patch("apps/admin-web/src/pages/player/CatalogPage.tsx", [(
    """  const sportId = params.get('sportId') ?? '';""",
    """  const sportId = params.get('sportId') ?? '';
  const format = params.get('format') ?? '';""",
), (
    """      sportId: sportId || undefined,
      cityId: cityId || undefined,""",
    """      sportId: sportId || undefined,
      format: (format || undefined) as 'Game' | 'Training' | 'Leisure' | 'Meetup' | undefined,
      cityId: cityId || undefined,""",
), (
    """    [page, search, sportId, cityId, dateFrom, dateTo, freeOnly, sort],""",
    """    [page, search, sportId, format, cityId, dateFrom, dateTo, freeOnly, sort],""",
), (
    """            <SelectField
              label={ru.player.catalog.sport}
              value={sportId}
              options={sportOptions}
              onChange={(event) => updateParam('sportId', event.target.value)}
            />""",
    """            <SelectField
              label={ru.player.catalog.sport}
              value={sportId}
              options={sportOptions}
              onChange={(event) => updateParam('sportId', event.target.value)}
            />
            <SelectField
              label={ru.player.catalog.format}
              value={format}
              options={[
                { value: '', label: ru.player.catalog.allFormats },
                { value: 'Game', label: ru.player.catalog.formatGame },
                { value: 'Training', label: ru.player.catalog.formatTraining },
                { value: 'Leisure', label: ru.player.catalog.formatLeisure },
                { value: 'Meetup', label: ru.player.catalog.formatMeetup },
              ]}
              onChange={(event) => updateParam('format', event.target.value)}
            />""",
)])

# ---------------- GameTile: cover + format ----------------
patch("apps/admin-web/src/pages/player/GameTile.tsx", [(
    """import { gameStatusLabel, gameStatusTone, isOrganizerOf } from './playerUtils';""",
    """import { gameStatusLabel, gameStatusTone, isOrganizerOf } from './playerUtils';

const FORMAT_LABEL: Record<string, string> = {
  Game: ru.player.catalog.formatGame,
  Training: ru.player.catalog.formatTraining,
  Leisure: ru.player.catalog.formatLeisure,
  Meetup: ru.player.catalog.formatMeetup,
};""",
), (
    """    <Link to={`/play/games/${game.id}`} className={cx('game-tile', className)}>
      <div className="game-tile__head">
        <span className="game-tile__sport">{game.sportName}</span>
        <Badge tone={gameStatusTone(game.status)} dot>
          {gameStatusLabel(game.status)}
        </Badge>
      </div>""",
    """    <Link to={`/play/games/${game.id}`} className={cx('game-tile', className)}>
      {game.coverImageUrl ? (
        <img className="game-tile__cover" src={game.coverImageUrl} alt={game.venueName ?? game.name} loading="lazy" />
      ) : null}
      <div className="game-tile__head">
        <span className="game-tile__sport">{game.sportName}</span>
        <span className="game-tile__badges">
          <Badge tone="info">{FORMAT_LABEL[game.format] ?? game.format}</Badge>
          <Badge tone={gameStatusTone(game.status)} dot>
            {gameStatusLabel(game.status)}
          </Badge>
        </span>
      </div>""",
)])

# ---------------- GameFormFields: format + markdown hint/preview ----------------
patch("apps/admin-web/src/pages/player/GameFormFields.tsx", [(
    """import { SelectField, TextAreaField, TextField } from '@/components/ui/Field';
import { MapView } from '@/components/map/MapView';""",
    """import { SelectField, TextAreaField, TextField } from '@/components/ui/Field';
import { RichText } from '@/components/ui/RichText';
import { MapView } from '@/components/map/MapView';""",
), (
    """      <div className="form-grid">
        <SelectField
          label={ru.player.create.sport}""",
    """      <div className="form-grid">
        <SelectField
          label={ru.player.create.format}
          value={state.format}
          onChange={(event) => onChange('format', event.target.value as GameFormState['format'])}
          options={[
            { value: 'Game', label: ru.player.catalog.formatGame },
            { value: 'Training', label: ru.player.catalog.formatTraining },
            { value: 'Leisure', label: ru.player.catalog.formatLeisure },
            { value: 'Meetup', label: ru.player.catalog.formatMeetup },
          ]}
        />
        <SelectField
          label={ru.player.create.sport}""",
), (
    """        <TextAreaField
          label={ru.player.create.description}
          value={state.description}
          onChange={(event) => onChange('description', event.target.value)}
          rows={3}
        />""",
    """        <div>
          <TextAreaField
            label={ru.player.create.description}
            value={state.description}
            onChange={(event) => onChange('description', event.target.value)}
            rows={4}
          />
          <p className="field__hint">{ru.player.create.descriptionHint}</p>
          {state.description.trim() ? (
            <div className="rich-preview">
              <span className="field__hint">{ru.player.create.descriptionPreview}</span>
              <RichText text={state.description} />
            </div>
          ) : null}
        </div>""",
)])
print("catalog/tile/form patched")
