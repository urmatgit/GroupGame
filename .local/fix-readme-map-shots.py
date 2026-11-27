from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\README.md")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
anchor = """### Личные залы и бронирование времени"""
add = """### Каталог игр на карте

![Вкладка «На карте» — игры из результата поиска на карте площадок](docs/screenshots/51-web-catalog-map-tab.png)

![Выбор маркера — карточка игры](docs/screenshots/52-web-catalog-map-selected.png)

### Личные залы и бронирование времени"""
if "51-web-catalog-map-tab.png" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK README screenshots")
else:
    print("WARN README screenshots")