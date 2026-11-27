from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\README.md")
text = p.read_text(encoding="utf-8")
anchor = "![Полноэкранный просмотр фото](docs/screenshots/60-web-game-gallery-fullscreen.png)"
add = anchor + "\n\n![Мобильная галерея фото площадки](docs/screenshots/61-mobile-game-gallery.png)\n\n![Полноэкранный просмотр со стрелками на мобильном](docs/screenshots/62-mobile-game-gallery-fullscreen.png)"
if "61-mobile-game-gallery" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    p.write_text(text, encoding="utf-8")
    print("README mobile gallery screenshots")
else:
    print("WARN README mobile gallery")