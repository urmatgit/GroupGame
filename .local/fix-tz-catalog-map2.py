from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\Docs_source\Group_Game_Единое_ТЗ_для_ИИ_v4.md")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
anchor = "- Каталог по умолчанию фильтруется по городу пользователя (`User.CityId`); выбор города доступен\n  в фильтрах и настройках."
add = anchor + "\n- Каталог имеет две вкладки: **«Список»** (по умолчанию, текущий вид) и **«На карте»** — игры из\n  результата поиска отображаются на карте площадок по координатам; клик по маркеру открывает\n  карточку игры; игры без координат на карту не выводятся (показывается пояснение)."
if "имеет две вкладки" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK TZ catalog map")
else:
    print("WARN TZ catalog map")