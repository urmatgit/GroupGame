from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    text = p.read_text(encoding="utf-8")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:70].replace("\n"," ")); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_text(text, encoding="utf-8")

# types
patch("apps/admin-web/src/api/types.ts", [(
    "export interface GameDto {",
    "export interface GamePhotoDto {\n  id: string;\n  url: string;\n  isCover: boolean;\n}\n\nexport interface GameDto {",
), (
    "  coverImageUrl?: string | null;",
    "  coverImageUrl?: string | null;\n  /** Фото площадки (обложка + галерея). */\n  photos?: GamePhotoDto[];",
)])

# endpoints
patch("apps/admin-web/src/api/endpoints.ts", [(
    "  uploadGamePhoto: async (gameId: string, file: File): Promise<string> => {\n    const result = await uploadFile<{ url: string }>(`/games/${gameId}/photo`, file);\n    return result.url;\n  },",
    "  uploadGamePhoto: async (gameId: string, file: File): Promise<string> => {\n    const result = await uploadFile<{ url: string }>(`/games/${gameId}/photo`, file);\n    return result.url;\n  },\n  setGameCover: async (gameId: string, photoId: string): Promise<string> => {\n    const result = await request<{ url: string }>(`/games/${gameId}/photos/${photoId}/cover`, { method: 'POST' });\n    return result.url;\n  },\n  deleteGamePhoto: (gameId: string, photoId: string): Promise<void> =>\n    request<void>(`/games/${gameId}/photos/${photoId}`, { method: 'DELETE' }),",
)])

# PlayerGamePage gallery/upload
patch("apps/admin-web/src/pages/player/PlayerGamePage.tsx", [
    ("import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';", "import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';"),
    ("  const [ratingsOpen, setRatingsOpen] = useState(false);", "  const [ratingsOpen, setRatingsOpen] = useState(false);\n  const [photoPreview, setPhotoPreview] = useState<string | null>(null);"),
    ("""  const uploadPhotoMutation = useMutation({
    mutationFn: (file: File) => playerApi.uploadGamePhoto(id, file),
    onSuccess: async () => {
      toast.success(ru.toast.saved);
      await invalidateGame();
    },
    onError: (error) =>
      toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });""",
     """  const uploadPhotoMutation = useMutation({
    mutationFn: async (files: File[]) => {
      for (const file of files) await playerApi.uploadGamePhoto(id, file);
    },
    onSuccess: async () => {
      toast.success(ru.toast.saved);
      await invalidateGame();
    },
    onError: (error) =>
      toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });
  const coverMutation = useMutation({
    mutationFn: (photoId: string) => playerApi.setGameCover(id, photoId),
    onSuccess: async () => {
      toast.success(ru.toast.saved);
      await invalidateGame();
    },
    onError: (error) =>
      toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });
  const deletePhotoMutation = useMutation({
    mutationFn: (photoId: string) => playerApi.deleteGamePhoto(id, photoId),
    onSuccess: async () => {
      toast.success(ru.toast.saved);
      await invalidateGame();
    },
    onError: (error) =>
      toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });"""),
    ("""            <input
              type="file"
              accept="image/jpeg,image/png,image/webp,image/gif"
              onChange={(event) => {
                const file = event.target.files?.[0];
                if (file) uploadPhotoMutation.mutate(file);
                event.target.value = '';
              }}
              disabled={uploadPhotoMutation.isPending}
            />""",
     """            <input
              type="file"
              multiple
              accept="image/jpeg,image/png,image/webp,image/gif"
              onChange={(event) => {
                const files = Array.from(event.target.files ?? []);
                if (files.length) uploadPhotoMutation.mutate(files);
                event.target.value = '';
              }}
              disabled={uploadPhotoMutation.isPending}
            />"""),
    ("""      {game.status === 'Cancelled' ? (
        <ErrorBanner error={new Error(ru.player.game.cancelledBanner)} />
      ) : null}""",
     """      {(game.photos ?? []).length > 0 ? (
        <div className="game-gallery" aria-label={ru.player.game.coverPhoto}>
          {(game.photos ?? []).map((photo) => (
            <div key={photo.id} className={`game-gallery__item${photo.isCover ? ' game-gallery__item--cover' : ''}`}>
              <button
                type="button"
                className="game-gallery__image-button"
                onClick={() => setPhotoPreview(resolveMediaUrl(photo.url))}
                aria-label={ru.player.game.openPhoto}
              >
                <img src={resolveMediaUrl(photo.url) ?? undefined} alt={game.venueName ?? game.name} loading="lazy" />
              </button>
              {photo.isCover ? <span className="game-gallery__cover-label">{ru.player.game.coverLabel}</span> : null}
              {isOrganizer ? (
                <div className="game-gallery__actions">
                  {!photo.isCover ? (
                    <button type="button" className="link-button" onClick={() => coverMutation.mutate(photo.id)}>
                      {ru.player.game.makeCover}
                    </button>
                  ) : null}
                  <button type="button" className="link-button link-button--danger" onClick={() => deletePhotoMutation.mutate(photo.id)}>
                    {ru.common.delete}
                  </button>
                </div>
              ) : null}
            </div>
          ))}
        </div>
      ) : null}

      {photoPreview ? (
        <div className="image-fullscreen" role="dialog" aria-modal="true" onClick={() => setPhotoPreview(null)}>
          <button type="button" className="image-fullscreen__close" onClick={() => setPhotoPreview(null)} aria-label={ru.common.close}>
            ×
          </button>
          <img src={photoPreview} alt={game.venueName ?? game.name} />
        </div>
      ) : null}

      {game.status === 'Cancelled' ? (
        <ErrorBanner error={new Error(ru.player.game.cancelledBanner)} />
      ) : null}"""),
])

# i18n labels
patch("apps/admin-web/src/i18n/ru.ts", [(
    "      uploadPhoto: 'Загрузить фото',",
    "      uploadPhoto: 'Добавить фото',",
), (
    "      uploadingPhoto: 'Загрузка…',",
    "      uploadingPhoto: 'Загрузка…',\n      openPhoto: 'Открыть фото на весь экран',\n      coverLabel: 'Обложка',\n      makeCover: 'Сделать обложкой',",
)])
patch("apps/admin-web/src/i18n/locales/en.ts", [(
    "'player.game.uploadingPhoto': 'Uploading…',",
    "'player.game.uploadingPhoto': 'Uploading…',\n  'player.game.openPhoto': 'Open photo full screen',\n  'player.game.coverLabel': 'Cover',\n  'player.game.makeCover': 'Set as cover',",
)])
patch("apps/admin-web/src/i18n/locales/ky.ts", [(
    "'player.game.uploadingPhoto': 'Жүктөлүүдө…',",
    "'player.game.uploadingPhoto': 'Жүктөлүүдө…',\n  'player.game.openPhoto': 'Сүрөттү толук экранда ачуу',\n  'player.game.coverLabel': 'Обложка',\n  'player.game.makeCover': 'Обложка кылуу',",
)])
print("web gallery patched")
