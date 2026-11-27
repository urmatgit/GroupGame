from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    text = p.read_text(encoding="utf-8")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:60]); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_text(text, encoding="utf-8")

patch("apps/mobile/src/i18n/ru.ts", [(
    "    freeOnly: 'Только бесплатные',",
    "    freeOnly: 'Только бесплатные',\n    format: 'Формат',\n    allFormats: 'Все форматы',",
), (
    "  participants: {\n    title: 'Участники',",
    "  formats: {\n    Game: 'Игра',\n    Training: 'Тренировка',\n    Leisure: 'Отдых',\n    Meetup: 'Встреча',\n  },\n  participants: {\n    title: 'Участники',\n    level: 'Уровень',\n    reliability: 'Надёжность',",
)])
patch("apps/mobile/src/i18n/locales/en.ts", [(
    "'filters.sortStartAt': 'By start time',",
    "'filters.sortStartAt': 'By start time',\n  'filters.format': 'Format',\n  'filters.allFormats': 'All formats',\n  'formats.Game': 'Game',\n  'formats.Training': 'Training',\n  'formats.Leisure': 'Leisure',\n  'formats.Meetup': 'Meetup',",
), (
    "'participants.organizerBadge': 'Organizer',",
    "'participants.organizerBadge': 'Organizer',\n  'participants.level': 'Level',\n  'participants.reliability': 'Reliability',",
)])
patch("apps/mobile/src/i18n/locales/ky.ts", [(
    "'filters.sortStartAt': 'Башталуу убактысы боюнча',",
    "'filters.sortStartAt': 'Башталуу убактысы боюнча',\n  'filters.format': 'Формат',\n  'filters.allFormats': 'Бардык форматтар',\n  'formats.Game': 'Оюн',\n  'formats.Training': 'Машыгуу',\n  'formats.Leisure': 'Эс алуу',\n  'formats.Meetup': 'Жолугушуу',",
), (
    "'participants.organizerBadge': 'Уюштуруучу',",
    "'participants.organizerBadge': 'Уюштуруучу',\n  'participants.level': 'Деңгээл',\n  'participants.reliability': 'Ишенимдүүлүк',",
)])
print("mobile i18n patched")