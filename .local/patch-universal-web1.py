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

# types
patch("apps/admin-web/src/api/types.ts", [(
    """export type GameStatus = 'Draft' | 'Open' | 'Full' | 'InProgress' | 'Completed' | 'Cancelled';""",
    """export type GameStatus = 'Draft' | 'Open' | 'Full' | 'InProgress' | 'Completed' | 'Cancelled';
/** Формат события: игра, тренировка, отдых/пикник или встреча/обсуждение. */
export type GameFormat = 'Game' | 'Training' | 'Leisure' | 'Meetup';""",
), (
    """  description: string | null;
  rules: string | null;
  visibility: GameVisibility;
  status: GameStatus;
  organizer: GameOrganizerDto;""",
    """  description: string | null;
  rules: string | null;
  /** URL фото площадки/обложки, загруженного организатором. */
  coverImageUrl: string | null;
  /** Формат события (по умолчанию Game). */
  format: GameFormat;
  visibility: GameVisibility;
  status: GameStatus;
  organizer: GameOrganizerDto;""",
), (
    """  priceAmount: number;
  currency: string;
  description?: string | null;
  rules?: string | null;
  visibility: GameVisibility;
  cancellationDeadlineHours?: number | null;
}""",
    """  priceAmount: number;
  currency: string;
  description?: string | null;
  rules?: string | null;
  format?: GameFormat;
  visibility: GameVisibility;
  cancellationDeadlineHours?: number | null;
}""",
), (
    """  description?: string | null;
  rules?: string | null;
  visibility?: GameVisibility;
  cancellationDeadlineHours?: number | null;
}""",
    """  description?: string | null;
  rules?: string | null;
  format?: GameFormat;
  visibility?: GameVisibility;
  cancellationDeadlineHours?: number | null;
}""",
), (
    """  rating?: number | null;
  isOrganizer?: boolean;
  ratingCount?: number;
}""",
    """  rating?: number | null;
  isOrganizer?: boolean;
  ratingCount?: number;
  /** Уровень пользователя в спорте/категории игры (если выбран в профиле). */
  levelName?: string | null;
  /** Надёжность: доля посещённых игр среди отмеченных (0..100), null — нет истории. */
  reliability?: number | null;
}""",
)])

# game form
patch("apps/admin-web/src/pages/player/gameForm.ts", [(
    """import type { GameDto } from '@/api/types';
import type { CreateGamePayload, UpdateGamePayload } from '@/api/types';""",
    """import type { GameDto, GameFormat } from '@/api/types';
import type { CreateGamePayload, UpdateGamePayload } from '@/api/types';""",
), (
    """export interface GameFormState {
  sportId: string;""",
    """export interface GameFormState {
  sportId: string;
  format: GameFormat;""",
), (
    """export const emptyGameForm: GameFormState = {
  sportId: '',""",
    """export const emptyGameForm: GameFormState = {
  sportId: '',
  format: 'Game',""",
), (
    """  return {
    sportId: game.sportId,""",
    """  return {
    sportId: game.sportId,
    format: game.format ?? 'Game',""",
), (
    """  return {
    sportId: state.sportId,
    name: state.name.trim(),""",
    """  return {
    sportId: state.sportId,
    format: state.format,
    name: state.name.trim(),""",
), (
    """  if (state.name.trim() && state.name.trim() !== original.name) payload.name = state.name.trim();""",
    """  if (state.format !== (original.format ?? 'Game')) payload.format = state.format;
  if (state.name.trim() && state.name.trim() !== original.name) payload.name = state.name.trim();""",
)])

# client multipart upload helper
patch("apps/admin-web/src/api/client.ts", [(
    """async function transport<T>(options: TransportOptions): Promise<T> {""",
    """/**
 * Multipart-загрузка файла (фото площадки/профиля). Использует тот же access-token и разбор
 * ProblemDetails, что и JSON-запросы.
 */
export async function uploadFile<T>(path: string, file: File, field = 'file'): Promise<T> {
  const url = `${API_BASE}${path}`;
  const headers: Record<string, string> = {
    Accept: 'application/json',
    'Accept-Language': getLocaleTag(),
  };
  if (accessToken) headers.Authorization = `Bearer ${accessToken}`;
  const form = new FormData();
  form.append(field, file, file.name);

  let response: Response;
  try {
    response = await fetch(url, { method: 'POST', headers, body: form, credentials: 'same-origin' });
  } catch (error) {
    throw new ApiError({
      status: 0,
      code: 'NETWORK_ERROR',
      message: 'Нет связи с API. Проверьте, что backend запущен и адрес API доступен.',
      cause: error,
    });
  }
  if (!response.ok) throw await parseErrorResponse(response);
  return parseResponseBody<T>(response);
}

async function transport<T>(options: TransportOptions): Promise<T> {""",
)])

# endpoints: upload helper + playerApi method
patch("apps/admin-web/src/api/endpoints.ts", [(
    "import { request } from './client';",
    "import { request, uploadFile } from './client';",
), (
    """  updateGame: (gameId: string, payload: UpdateGamePayload): Promise<GameDto> =>
    request<GameDto>(`/games/${gameId}`, { method: 'PUT', body: payload }),""",
    """  updateGame: (gameId: string, payload: UpdateGamePayload): Promise<GameDto> =>
    request<GameDto>(`/games/${gameId}`, { method: 'PUT', body: payload }),
  uploadGamePhoto: async (gameId: string, file: File): Promise<string> => {
    const result = await uploadFile<{ url: string }>(`/games/${gameId}/photo`, file);
    return result.url;
  },""",
)])

# i18n ru
patch("apps/admin-web/src/i18n/ru.ts", [
    ("catalog: 'Каталог игр',", "catalog: 'Каталог',"),
    ("""      title: 'Каталог игр',
      subtitle: 'Найдите игру рядом с вами и запишитесь за пару кликов',""",
     """      title: 'Каталог',
      subtitle: 'Игры, тренировки, отдых и встречи рядом с вами',"""),
    ("""      sport: 'Вид спорта',
      city: 'Город',""",
     """      sport: 'Категория',
      format: 'Формат',
      allFormats: 'Все форматы',
      city: 'Город',"""),
    ("""      loginToJoin: 'Войдите, чтобы записаться',""",
     """      loginToJoin: 'Войдите, чтобы записаться',
      formatGame: 'Игра',
      formatTraining: 'Тренировка',
      formatLeisure: 'Отдых',
      formatMeetup: 'Встреча',"""),
])
patch("apps/admin-web/src/i18n/locales/en.ts", [
    ("'nav.catalog': 'Game catalog',", "'nav.catalog': 'Catalog',"),
    ("'player.catalog.title': 'Game catalog',", "'player.catalog.title': 'Catalog',"),
    ("'player.catalog.subtitle': 'Find a game near you and join in a couple of clicks',",
     "'player.catalog.subtitle': 'Games, training, leisure and meetups near you',\n"
     "  'player.catalog.sport': 'Category',\n"
     "  'player.catalog.format': 'Format',\n"
     "  'player.catalog.allFormats': 'All formats',\n"
     "  'player.catalog.formatGame': 'Game',\n"
     "  'player.catalog.formatTraining': 'Training',\n"
     "  'player.catalog.formatLeisure': 'Leisure',\n"
     "  'player.catalog.formatMeetup': 'Meetup',"),
])
patch("apps/admin-web/src/i18n/locales/ky.ts", [
    ("'nav.catalog': 'Оюндар каталогу',", "'nav.catalog': 'Каталог',"),
    ("'player.catalog.title': 'Оюндар каталогу',", "'player.catalog.title': 'Каталог',"),
    ("'player.catalog.subtitle': 'Жакын жердеги оюнду таап, эки басуу менен жазылыңыз',",
     "'player.catalog.subtitle': 'Жакын жердеги оюндар, машыгуулар, эс алуу жана жолугушуулар',\n"
     "  'player.catalog.sport': 'Категория',\n"
     "  'player.catalog.format': 'Формат',\n"
     "  'player.catalog.allFormats': 'Бардык форматтар',\n"
     "  'player.catalog.formatGame': 'Оюн',\n"
     "  'player.catalog.formatTraining': 'Машыгуу',\n"
     "  'player.catalog.formatLeisure': 'Эс алуу',\n"
     "  'player.catalog.formatMeetup': 'Жолугушуу',"),
])
print("types/form/api/i18n patched")
