from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")
p = root / "apps/mobile/src/i18n/ru.ts"
text = p.read_text(encoding="utf-8")
text = text.replace("    feed: 'Лента',", "    feed: 'Каталог',")
text = text.replace("    title: 'Лента игр',\n    subtitle: 'Ближайшие игры в вашем городе',", "    title: 'Каталог',\n    subtitle: 'Игры, тренировки, отдых и встречи рядом с вами',")
p.write_text(text, encoding="utf-8")
for rel, feed, title, subtitle in [
    ("apps/mobile/src/i18n/locales/en.ts", "Feed", "Game feed", "Upcoming games in your city"),
    ("apps/mobile/src/i18n/locales/ky.ts", "Тасма", "Оюндар тасмасы", "Шаарыңыздагы жакынкы оюндар"),
]:
    p = root / rel
    text = p.read_text(encoding="utf-8")
    text = text.replace(f"  'tabs.feed': '{feed}',", "  'tabs.feed': 'Каталог'," if rel.endswith("ky.ts") else "  'tabs.feed': 'Catalog',")
    text = text.replace(f"  'feed.title': '{title}',", "  'feed.title': 'Каталог'," if rel.endswith("ky.ts") else "  'feed.title': 'Catalog',")
    text = text.replace(f"  'feed.subtitle': '{subtitle}',", "  'feed.subtitle': 'Игры, тренировки, отдых и встречи рядом'," if rel.endswith("ky.ts") else "  'feed.subtitle': 'Games, training, leisure and meetups near you',")
    p.write_text(text, encoding="utf-8")
print("mobile titles updated")