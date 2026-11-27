from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\pages\player\CatalogPage.test.tsx")
text = p.read_bytes().decode("utf-8")
text = text.replace("screen.getByRole('tab', { name: ru.player.catalog.tabList })", "screen.getByRole('tab', { name: new RegExp(ru.player.catalog.tabList) })")
text = text.replace("screen.getByRole('tab', { name: ru.player.catalog.tabMap })", "screen.getByRole('tab', { name: new RegExp(ru.player.catalog.tabMap) })")
p.write_bytes(text.encode("utf-8"))
print("test name queries fixed")