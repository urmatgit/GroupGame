from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

# TZ v4: registry CR-31 + §10 bullet
p = root / "Docs_source" / "Group_Game_Единое_ТЗ_для_ИИ_v4.md"
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
cr30 = "| CR-30 | Публикация в Google Play / App Store | Требуется собственный keystore/подпись, иконки store, EAS/CI-подпись; в репозитории только ручная debug-подпись APK | 🔜 |"
cr31 = cr30 + "\n| CR-31 | Каталог игр: список и карта | Две вкладки: «Список» (по умолчанию, текущий вид) и «На карте» — найденные игры на карте по координатам площадок; клик по маркеру открывает карточку игры; игры без координат не отображаются на карте (пояснение пользователю) | ✅ |"
if "CR-31" not in text and cr30 in text:
    text = text.replace(cr30, cr31, 1)
    print("OK CR-31")
else:
    print("WARN CR-31")
cat_anchor = """- Каталог по умолчанию фильтруется по городу пользователя (`User.CityId`); выбор города доступен
  в фильтрах и настройках."""
cat_add = cat_anchor + """
- Каталог имеет две вкладки: **«Список»** (по умолчанию, текущий вид) и **«На карте»** — игры из
  результата поиска отображаются на карте площадок по координатам; клик по маркеру открывает
  карточку игры; игры без координат на карту не выводятся (показывается пояснение)."""
if "«На карте»" not in text and cat_anchor in text:
    text = text.replace(cat_anchor, cat_add, 1)
    print("OK TZ catalog map")
else:
    print("WARN TZ catalog map")
p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# README: feature description
r = root / "README.md"
raw = r.read_bytes(); rb = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if rb else "utf-8").replace("\r\n", "\n")
old = """Каталог с фильтрами (город, спорт, уровень, даты, время, цена/бесплатно, свободные места, площадка,
статус, гео-радиус) и сортировкой в PostgreSQL; сервер сам считает занятость и статус набора."""
new = """Каталог с фильтрами (город, спорт, уровень, даты, время, цена/бесплатно, свободные места, площадка,
статус, гео-радиус) и сортировкой в PostgreSQL; сервер сам считает занятость и статус набора.
Две вкладки каталога: **«Список»** (по умолчанию) и **«На карте»** — найденные игры на карте по
координатам площадок, клик по маркеру открывает карточку игры."""
if "«На карте»" not in text and old in text:
    text = text.replace(old, new, 1)
    r.write_bytes((("\ufeff" if rb else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK README catalog map")
else:
    print("WARN README catalog map")
print("done")