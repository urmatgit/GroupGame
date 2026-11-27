from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\pages\player\CatalogPage.test.tsx")
text = p.read_text(encoding="utf-8")
text = text.replace(
  "organizer: { id: 'organizer-1', displayName: 'Организатор', rating: null },",
  "organizer: { id: 'organizer-1', displayName: 'Организатор', photoUrl: null, rating: 0, ratingCount: 0 },")
p.write_text(text, encoding="utf-8")
print("organizer fixed")