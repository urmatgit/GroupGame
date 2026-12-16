import type { CityDto, SportDto, SportLevelDto, VenueDto } from '@/api/types';
import { ru } from '@/i18n';
import { SelectField, TextAreaField, TextField } from '@/components/ui/Field';
import { RichText } from '@/components/ui/RichText';
import { MapView } from '@/components/map/MapView';
import type { GameFormState } from './gameForm';

interface GameFormFieldsProps {
  state: GameFormState;
  onChange: <K extends keyof GameFormState>(key: K, value: GameFormState[K]) => void;
  sports: SportDto[];
  levels: SportLevelDto[];
  cities: CityDto[];
  venues: VenueDto[];
  currentUserId?: string | null;
  /** Выбранная площадка: если у неё есть координаты — показываем мини-карту. */
  selectedVenue?: VenueDto | null;
  /** В редактировании вид спорта не меняется — показываем только чтение. */
  lockSport?: boolean;
}

/**
 * Поля формы игры, общие для создания и редактирования.
 * Список площадок уже отфильтрован сервером: площадки платформы + личные залы владельца.
 */
export function GameFormFields({
  state,
  onChange,
  sports,
  levels,
  cities,
  venues,
  selectedVenue,
  currentUserId,
  lockSport = false,
}: GameFormFieldsProps) {
  const venueLabel = (venue: VenueDto): string => {
    const personal = venue.ownerUserId && venue.ownerUserId === currentUserId;
    const base = `${venue.name} — ${venue.address}`;
    return personal ? `${base} (${ru.player.game.myVenue})` : base;
  };

  return (
    <>
      <div className="form-grid">
        <SelectField
          label={ru.player.create.format}
          value={state.format}
          onChange={(event) => onChange('format', event.target.value as GameFormState['format'])}
          options={[
            { value: 'Game', label: ru.player.catalog.formatGame },
            { value: 'Training', label: ru.player.catalog.formatTraining },
            { value: 'Leisure', label: ru.player.catalog.formatLeisure },
            { value: 'Meetup', label: ru.player.catalog.formatMeetup },
            { value: 'Tournament', label: ru.player.catalog.formatTournament },
          ]}
        />
        {state.format === 'Tournament' ? (
          <>
            <TextField
              type="number"
              min={2}
              max={64}
              label={ru.player.create.maxTeams}
              value={state.maxTeams}
              onChange={(event) => onChange('maxTeams', event.target.value)}
            />
            <TextField
              type="number"
              min={2}
              max={50}
              label={ru.player.create.maxTeamSize}
              value={state.maxTeamSize}
              onChange={(event) => onChange('maxTeamSize', event.target.value)}
            />
            <label className="checkbox">
              <input
                type="checkbox"
                checked={state.allowPlayerTeams}
                onChange={(event) => onChange('allowPlayerTeams', event.target.checked)}
              />
              <span className="checkbox__text">{ru.player.create.allowPlayerTeams}</span>
            </label>
          </>
        ) : null}
        <SelectField
          label={ru.player.create.sport}
          value={state.sportId}
          disabled={lockSport}
          onChange={(event) => {
            onChange('sportId', event.target.value);
            onChange('levelId', '');
          }}
          options={[
            { value: '', label: ru.player.common.allSports },
            ...sports.map((sport) => ({ value: sport.id, label: sport.name })),
          ]}
        />
        <TextField label={ru.player.create.name} value={state.name} onChange={(event) => onChange('name', event.target.value)} required />
        <TextField
          type="number"
          min={1}
          max={20}
          label={ru.player.create.maxPlayersPerBooking}
          value={state.maxPlayersPerBooking}
          onChange={(event) => onChange('maxPlayersPerBooking', event.target.value)}
        />
        <SelectField
          label={ru.player.create.level}
          value={state.levelId}
          onChange={(event) => onChange('levelId', event.target.value)}
          options={[
            { value: '', label: ru.player.common.allLevels },
            ...levels.map((level) => ({ value: level.id, label: level.name })),
          ]}
        />
        <SelectField
          label={ru.player.create.city}
          value={state.cityId}
          onChange={(event) => {
            onChange('cityId', event.target.value);
            onChange('venueId', '');
          }}
          options={[
            { value: '', label: ru.player.common.allCities },
            ...cities.map((city) => ({ value: city.id, label: city.name })),
          ]}
        />
        <SelectField
          label={ru.player.create.venue}
          value={state.venueId}
          onChange={(event) => onChange('venueId', event.target.value)}
          options={[
            { value: '', label: ru.common.notSpecified },
            ...venues.map((venue) => ({ value: venue.id, label: venueLabel(venue) })),
          ]}
        />

        {selectedVenue && selectedVenue.latitude != null && selectedVenue.longitude != null ? (
          <div className="game-form__map">
            <MapView
              center={{ lat: selectedVenue.latitude, lng: selectedVenue.longitude }}
              marker={{ lat: selectedVenue.latitude, lng: selectedVenue.longitude }}
              zoom={15}
              height={180}
              interactive={false}
            />
          </div>
        ) : null}
        <TextField
          label={ru.player.create.address}
          value={state.customAddress}
          onChange={(event) => onChange('customAddress', event.target.value)}
        />
        <TextField type="date" label={ru.player.create.date} value={state.date} onChange={(event) => onChange('date', event.target.value)} required />
        <TextField type="time" label={ru.player.create.time} value={state.time} onChange={(event) => onChange('time', event.target.value)} required />
        <TextField
          type="number"
          min={15}
          label={ru.player.create.duration}
          value={state.durationMinutes}
          onChange={(event) => onChange('durationMinutes', event.target.value)}
        />
        <TextField
          type="number"
          min={0}
          max={100}
          label={ru.player.create.minParticipants}
          value={state.minParticipants}
          onChange={(event) => onChange('minParticipants', event.target.value)}
        />
        <TextField
          type="number"
          min={2}
          max={100}
          label={ru.player.create.maxPlayers}
          value={state.maxPlayers}
          onChange={(event) => onChange('maxPlayers', event.target.value)}
        />
        <TextField
          type="number"
          min={0}
          label={ru.player.create.price}
          value={state.priceAmount}
          onChange={(event) => onChange('priceAmount', event.target.value)}
        />
        <TextField
          type="number"
          min={0}
          max={168}
          label={ru.player.create.cancellationDeadline}
          value={state.cancellationDeadlineHours}
          onChange={(event) => onChange('cancellationDeadlineHours', event.target.value)}
        />
      </div>

      <div className="form-grid form-grid--wide">
        <div>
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
        </div>
        <TextAreaField
          label={ru.player.create.rules}
          value={state.rules}
          onChange={(event) => onChange('rules', event.target.value)}
          rows={3}
        />
      </div>
    </>
  );
}
