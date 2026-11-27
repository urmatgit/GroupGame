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

patch("apps/admin-web/src/i18n/ru.ts", [(
    "      makeCover: 'Сделать обложкой',",
    "      makeCover: 'Сделать обложкой',\n      previousPhoto: 'Предыдущее фото',\n      nextPhoto: 'Следующее фото',",
)])
patch("apps/admin-web/src/i18n/locales/en.ts", [(
    "'player.game.makeCover': 'Set as cover',",
    "'player.game.makeCover': 'Set as cover',\n  'player.game.previousPhoto': 'Previous photo',\n  'player.game.nextPhoto': 'Next photo',",
)])
patch("apps/admin-web/src/i18n/locales/ky.ts", [(
    "'player.game.makeCover': 'Обложка кылуу',",
    "'player.game.makeCover': 'Обложка кылуу',\n  'player.game.previousPhoto': 'Мурунку сүрөт',\n  'player.game.nextPhoto': 'Кийинки сүрөт',",
)])
# CSS arrows/counter
p = root / "apps/admin-web/src/styles/player.css"
text = p.read_text(encoding="utf-8")
anchor = ".rich-text {"
add = """.image-fullscreen__nav {
  position: absolute;
  top: 50%;
  transform: translateY(-50%);
  z-index: 2;
  width: 64px;
  height: 88px;
  border: 0;
  border-radius: 12px;
  background: rgba(15, 23, 42, 0.55);
  color: #fff;
  font-size: 54px;
  line-height: 1;
  cursor: pointer;
}

.image-fullscreen__nav--prev { left: 24px; }
.image-fullscreen__nav--next { right: 24px; }

.image-fullscreen__nav:hover {
  background: rgba(15, 23, 42, 0.85);
}

.image-fullscreen__counter {
  position: absolute;
  bottom: 24px;
  left: 50%;
  transform: translateX(-50%);
  padding: 4px 12px;
  border-radius: 999px;
  background: rgba(15, 23, 42, 0.7);
  color: #fff;
  font-size: 13px;
}

.rich-text {"""
if ".image-fullscreen__nav" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    p.write_text(text, encoding="utf-8")
    print("OK arrows CSS")
else:
    print("WARN arrows CSS")
print("done")