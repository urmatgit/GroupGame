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

patch("apps/admin-web/src/i18n/locales/en.ts", [
 ("'player.catalog.subtitle': 'Find a game near you and sign up in a couple of clicks',",
  "'player.catalog.subtitle': 'Games, training, leisure and meetups near you',"),
 ("'player.catalog.sport': 'Sport',",
  "'player.catalog.sport': 'Category',\n"
  "  'player.catalog.format': 'Format',\n"
  "  'player.catalog.allFormats': 'All formats',\n"
  "  'player.catalog.formatGame': 'Game',\n"
  "  'player.catalog.formatTraining': 'Training',\n"
  "  'player.catalog.formatLeisure': 'Leisure',\n"
  "  'player.catalog.formatMeetup': 'Meetup',"),
])
patch("apps/admin-web/src/i18n/locales/ky.ts", [
 ("'player.catalog.subtitle': 'Жаныңыздагы оюнду таап, эки басуу менен жазылыңыз',",
  "'player.catalog.subtitle': 'Жакын жердеги оюндар, машыгуулар, эс алуу жана жолугушуулар',"),
 ("'player.catalog.sport': 'Спорт түрү',",
  "'player.catalog.sport': 'Категория',\n"
  "  'player.catalog.format': 'Формат',\n"
  "  'player.catalog.allFormats': 'Бардык форматтар',\n"
  "  'player.catalog.formatGame': 'Оюн',\n"
  "  'player.catalog.formatTraining': 'Машыгуу',\n"
  "  'player.catalog.formatLeisure': 'Эс алуу',\n"
  "  'player.catalog.formatMeetup': 'Жолугушуу',"),
])
print("done")