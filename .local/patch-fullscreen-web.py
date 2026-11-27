from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")
p = root / "apps/admin-web/src/pages/player/PlayerGamePage.tsx"
raw = p.read_bytes()
bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")

def repl(old,new):
    global text
    if old not in text:
        print("WARN", old[:70].replace("\n"," "))
        return
    text = text.replace(old,new,1); print("OK")

repl("import { useMemo, useState } from 'react';", "import { useEffect, useMemo, useState } from 'react';")
repl("  const [photoPreview, setPhotoPreview] = useState<string | null>(null);", "  const [photoPreviewIndex, setPhotoPreviewIndex] = useState<number | null>(null);")
repl("""  const uploadPhotoMutation = useMutation({""", """  const photos = game?.photos ?? [];
  const previewPhoto = photoPreviewIndex === null ? null : photos[photoPreviewIndex] ?? null;

  useEffect(() => {
    if (photoPreviewIndex === null) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setPhotoPreviewIndex(null);
      if (event.key === 'ArrowLeft' && photos.length > 1) {
        setPhotoPreviewIndex((current) => (current === null ? null : (current - 1 + photos.length) % photos.length));
      }
      if (event.key === 'ArrowRight' && photos.length > 1) {
        setPhotoPreviewIndex((current) => (current === null ? null : (current + 1) % photos.length));
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [photoPreviewIndex, photos.length]);

  const uploadPhotoMutation = useMutation({""")
repl("""          {(game.photos ?? []).map((photo) => (""", """          {(game.photos ?? []).map((photo, index) => (""")
repl("""                onClick={() => setPhotoPreview(resolveMediaUrl(photo.url))}""", """                onClick={() => setPhotoPreviewIndex(index)}""")
repl("""      {photoPreview ? (
        <div className="image-fullscreen" role="dialog" aria-modal="true" onClick={() => setPhotoPreview(null)}>
          <button type="button" className="image-fullscreen__close" onClick={() => setPhotoPreview(null)} aria-label={ru.common.close}>
            ×
          </button>
          <img src={photoPreview} alt={game.venueName ?? game.name} />
        </div>
      ) : null}""",
"""      {previewPhoto ? (
        <div className="image-fullscreen" role="dialog" aria-modal="true" onClick={() => setPhotoPreviewIndex(null)}>
          <button type="button" className="image-fullscreen__close" onClick={() => setPhotoPreviewIndex(null)} aria-label={ru.common.close}>
            ×
          </button>
          {photos.length > 1 ? (
            <>
              <button
                type="button"
                className="image-fullscreen__nav image-fullscreen__nav--prev"
                aria-label={ru.player.game.previousPhoto}
                onClick={(event) => {
                  event.stopPropagation();
                  setPhotoPreviewIndex((current) =>
                    current === null ? null : (current - 1 + photos.length) % photos.length,
                  );
                }}
              >
                ‹
              </button>
              <button
                type="button"
                className="image-fullscreen__nav image-fullscreen__nav--next"
                aria-label={ru.player.game.nextPhoto}
                onClick={(event) => {
                  event.stopPropagation();
                  setPhotoPreviewIndex((current) =>
                    current === null ? null : (current + 1) % photos.length,
                  );
                }}
              >
                ›
              </button>
            </>
          ) : null}
          <img
            src={resolveMediaUrl(previewPhoto.url) ?? undefined}
            alt={game.venueName ?? game.name}
            onClick={(event) => event.stopPropagation()}
          />
          <span className="image-fullscreen__counter">
            {(photoPreviewIndex ?? 0) + 1} / {photos.length}
          </span>
        </div>
      ) : null}""")

p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("web fullscreen arrows patched")
