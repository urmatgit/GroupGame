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

# i18n ru
patch("apps/admin-web/src/i18n/ru.ts", [(
    """    create: {
      title: 'Создать игру',
      subtitle: 'Организуйте собственную игру и пригласите участников',
      sport: 'Вид спорта',""",
    """    create: {
      title: 'Создать событие',
      subtitle: 'Игра, тренировка, пикник или встреча — пригласите участников',
      format: 'Формат',
      sport: 'Категория',""",
), (
    """      description: 'Описание',
      rules: 'Правила',
      visibility: 'Видимость',""",
    """      description: 'Описание',
      descriptionHint: 'Можно оформить текст: **жирный**, *курсив*, ## заголовок, - список, [ссылка](https://...)',
      descriptionPreview: 'Предпросмотр описания',
      rules: 'Правила',
      visibility: 'Видимость',""",
), (
    """      detailsTitle: 'Детали игры',
      organizer: 'Организатор',""",
    """      detailsTitle: 'Детали события',
      organizer: 'Организатор',""",
), (
    """      description: 'Описание',
      rules: 'Правила',
      participants: 'Участники',""",
    """      description: 'Описание',
      rules: 'Правила',
      coverPhoto: 'Фото площадки',
      coverPhotoHint: 'Прикрепите фотографию места — она появится в каталоге и карточке события',
      uploadPhoto: 'Загрузить фото',
      uploadingPhoto: 'Загрузка…',
      formatLabel: 'Формат',
      participantLevel: 'Уровень',
      participantReliability: 'Надёжность',
      noReliability: 'Нет истории',
      participants: 'Участники',""",
)])
# en/ky flat equivalents
patch("apps/admin-web/src/i18n/locales/en.ts", [(
    "'player.create.sport': 'Sport',",
    "'player.create.sport': 'Category',\n"
    "  'player.create.format': 'Format',\n"
    "  'player.create.title': 'Create event',\n"
    "  'player.create.subtitle': 'A game, training, picnic or meetup — invite participants',\n"
    "  'player.create.descriptionHint': 'Formatting: **bold**, *italic*, ## heading, - list, [link](https://...)',\n"
    "  'player.create.descriptionPreview': 'Description preview',",
), (
    "'player.game.detailsTitle': 'Game details',",
    "'player.game.detailsTitle': 'Event details',\n"
    "  'player.game.coverPhoto': 'Venue photo',\n"
    "  'player.game.coverPhotoHint': 'Attach a photo of the place — it will appear in the catalog and event card',\n"
    "  'player.game.uploadPhoto': 'Upload photo',\n"
    "  'player.game.uploadingPhoto': 'Uploading…',\n"
    "  'player.game.formatLabel': 'Format',\n"
    "  'player.game.participantLevel': 'Level',\n"
    "  'player.game.participantReliability': 'Reliability',\n"
    "  'player.game.noReliability': 'No history',",
)])
patch("apps/admin-web/src/i18n/locales/ky.ts", [(
    "'player.create.sport': 'Спорт түрү',",
    "'player.create.sport': 'Категория',\n"
    "  'player.create.format': 'Формат',\n"
    "  'player.create.title': 'Иш-чара түзүү',\n"
    "  'player.create.subtitle': 'Оюн, машыгуу, пикник же жолугушуу — катышуучуларды чакырыңыз',\n"
    "  'player.create.descriptionHint': 'Форматтоо: **калың**, *курсив*, ## аталыш, - тизме, [шилтеме](https://...)',\n"
    "  'player.create.descriptionPreview': 'Сүрөттөмөнүн алдын ала көрүнүшү',",
), (
    "'player.game.detailsTitle': 'Оюн деталдары',",
    "'player.game.detailsTitle': 'Иш-чаранын деталдары',\n"
    "  'player.game.coverPhoto': 'Аянтчанын сүрөтү',\n"
    "  'player.game.coverPhotoHint': 'Жайдын сүрөтүн тиркеңиз — ал каталогдо жана карточкада көрүнөт',\n"
    "  'player.game.uploadPhoto': 'Сүрөт жүктөө',\n"
    "  'player.game.uploadingPhoto': 'Жүктөлүүдө…',\n"
    "  'player.game.formatLabel': 'Формат',\n"
    "  'player.game.participantLevel': 'Деңгээл',\n"
    "  'player.game.participantReliability': 'Ишенимдүүлүк',\n"
    "  'player.game.noReliability': 'Тарых жок',",
)])
print("i18n patched")
