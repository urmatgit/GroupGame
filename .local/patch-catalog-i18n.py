from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes()
    bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old, new in pairs:
        if old not in text:
            print("WARN", rel, "->", old[:60])
            continue
        text = text.replace(old, new, 1)
        print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))


patch("apps/admin-web/src/i18n/ru.ts", [
    ("""    map: 'Карта',
    searchingAddress: 'Ищем адрес на карте…',""",
     """    map: 'Карта',
    marker: 'Метка на карте',
    searchingAddress: 'Ищем адрес на карте…',"""),
    ("""      emptyHint: 'Попробуйте изменить фильтры или выбрать другой город.',
      loginToJoin: 'Войдите, чтобы записаться',""",
     """      emptyHint: 'Попробуйте изменить фильтры или выбрать другой город.',
      loginToJoin: 'Войдите, чтобы записаться',
      viewLabel: 'Вид каталога',
      tabList: 'Список',
      tabMap: 'На карте',
      mapFound: 'Найдено игр на карте',
      mapHint: 'Показаны игры из результата поиска по координатам площадок. Нажмите на маркер, чтобы открыть карточку игры.',
      mapEmpty: 'Нечего показать на карте',
      mapEmptyHint: 'У найденных игр не указаны координаты площадок. Попробуйте изменить фильтры.',
      mapNoCoordinates: 'Без координат: {count} — эти игры не показаны на карте.',"""),
])

patch("apps/admin-web/src/i18n/locales/ky.ts", [
    ("'map.map': 'Карта',", "'map.map': 'Карта',\n  'map.marker': 'Картадагы белги',"),
    ("'player.catalog.found': 'Табылган оюндар',",
     "'player.catalog.found': 'Табылган оюндар',\n"
     "  'player.catalog.viewLabel': 'Каталог көрүнүшү',\n"
     "  'player.catalog.tabList': 'Тизме',\n"
     "  'player.catalog.tabMap': 'Картада',\n"
     "  'player.catalog.mapFound': 'Картада табылган оюндар',\n"
     "  'player.catalog.mapHint': 'Издөө жыйынтыгындагы оюндар аянтчалардын координаттары боюнча көрсөтүлдү. Оюн карточкасын ачуу үчүн маркерди басыңыз.',\n"
     "  'player.catalog.mapEmpty': 'Картада көрсөтүүгө эчтеке жок',\n"
     "  'player.catalog.mapEmptyHint': 'Табылган оюндар үчүн аянтчалардын координаттары көрсөтүлгөн эмес. Фильтрлерди өзгөртүп көрүңүз.',\n"
     "  'player.catalog.mapNoCoordinates': 'Координаттары жок: {count} — бул оюндар картада көрсөтүлгөн эмес.',"),
])

patch("apps/admin-web/src/i18n/locales/en.ts", [
    ("'map.map': 'Map',", "'map.map': 'Map',\n  'map.marker': 'Map marker',"),
    ("'player.catalog.found': 'Games found',",
     "'player.catalog.found': 'Games found',\n"
     "  'player.catalog.viewLabel': 'Catalog view',\n"
     "  'player.catalog.tabList': 'List',\n"
     "  'player.catalog.tabMap': 'On the map',\n"
     "  'player.catalog.mapFound': 'Games found on the map',\n"
     "  'player.catalog.mapHint': 'Games from the search results are shown by venue coordinates. Click a marker to open the game card.',\n"
     "  'player.catalog.mapEmpty': 'Nothing to show on the map',\n"
     "  'player.catalog.mapEmptyHint': 'The found games have no venue coordinates. Try changing the filters.',\n"
     "  'player.catalog.mapNoCoordinates': 'Without coordinates: {count} — these games are not shown on the map.',"),
])
print("done")
