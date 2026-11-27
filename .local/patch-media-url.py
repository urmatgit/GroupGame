from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    text = p.read_text(encoding="utf-8")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:50]); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_text(text, encoding="utf-8")

patch("apps/admin-web/src/components/ui/Avatar.tsx", [
 ("import { initials } from '@/lib/format';", "import { initials } from '@/lib/format';\nimport { resolveMediaUrl } from '@/lib/media';"),
 ("  if (photoUrl) {\n    return (\n      <img\n        src={photoUrl}", "  const resolved = resolveMediaUrl(photoUrl);\n  if (resolved) {\n    return (\n      <img\n        src={resolved}"),
])
patch("apps/admin-web/src/pages/player/GameTile.tsx", [
 ("import { gameStatusLabel, gameStatusTone, isOrganizerOf } from './playerUtils';", "import { gameStatusLabel, gameStatusTone, isOrganizerOf } from './playerUtils';\nimport { resolveMediaUrl } from '@/lib/media';"),
 ("src={game.coverImageUrl}", "src={resolveMediaUrl(game.coverImageUrl) ?? undefined}"),
])
patch("apps/admin-web/src/pages/player/PlayerGamePage.tsx", [
 ("<img className=\"player-game__cover\" src={game.coverImageUrl}", "<img className=\"player-game__cover\" src={resolveMediaUrl(game.coverImageUrl) ?? undefined}"),
 ("import { formatDateTime, formatDuration, formatMoney } from '@/lib/format';", "import { formatDateTime, formatDuration, formatMoney } from '@/lib/format';\nimport { resolveMediaUrl } from '@/lib/media';"),
])
patch("apps/mobile/src/components/ui/Avatar.tsx", [
 ("import { colors, radius, sizes } from '@/design/tokens';", "import { colors, radius, sizes } from '@/design/tokens';\nimport { resolveMediaUrl } from '@/lib/media';"),
 ("  const fontSize = Math.max(11, Math.round(size * 0.38));", "  const fontSize = Math.max(11, Math.round(size * 0.38));\n  const resolvedPhoto = resolveMediaUrl(photoUrl);"),
 ("      {photoUrl && !failed ? (\n        <Image\n          source={{ uri: photoUrl }}", "      {resolvedPhoto && !failed ? (\n        <Image\n          source={{ uri: resolvedPhoto }}"),
])
patch("apps/mobile/src/components/domain/GameCard.tsx", [
 ("import { formatGameWhen, formatMoney, formatRating } from '@/lib/datetime';", "import { formatGameWhen, formatMoney, formatRating } from '@/lib/datetime';\nimport { resolveMediaUrl } from '@/lib/media';"),
 ("<Image source={{ uri: game.coverImageUrl }} style={styles.cover} resizeMode=\"cover\" />", "<Image source={{ uri: resolveMediaUrl(game.coverImageUrl) ?? '' }} style={styles.cover} resizeMode=\"cover\" />"),
])
# Vite proxy for uploads
p = root / "apps/admin-web/vite.config.ts"
text = p.read_text(encoding="utf-8")
if "'/uploads'" not in text:
    text = text.replace("""      '/api': {
        target: 'https://127.0.0.1:5443',
        changeOrigin: true,
        secure: false,
      },""", """      '/api': {
        target: 'https://127.0.0.1:5443',
        changeOrigin: true,
        secure: false,
      },
      '/uploads': {
        target: 'https://127.0.0.1:5443',
        changeOrigin: true,
        secure: false,
      },""")
    p.write_text(text, encoding="utf-8")
    print("OK vite uploads proxy")
print("media patched")