from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\i18n\locales\ky.ts")
text = p.read_text(encoding="utf-8")
old = "'player.game.detailsTitle': 'Оюндун чоо-жайы',"
new = "'player.game.detailsTitle': 'Иш-чаранын деталдары',\n" \
      "  'player.game.coverPhoto': 'Аянтчанын сүрөтү',\n" \
      "  'player.game.coverPhotoHint': 'Жайдын сүрөтүн тиркеңиз — ал каталогдо жана карточкада көрүнөт',\n" \
      "  'player.game.uploadPhoto': 'Сүрөт жүктөө',\n" \
      "  'player.game.uploadingPhoto': 'Жүктөлүүдө…',\n" \
      "  'player.game.formatLabel': 'Формат',\n" \
      "  'player.game.participantLevel': 'Деңгээл',\n" \
      "  'player.game.participantReliability': 'Ишенимдүүлүк',\n" \
      "  'player.game.noReliability': 'Тарых жок',"
if old in text:
    text = text.replace(old, new, 1)
    p.write_text(text, encoding="utf-8")
    print("OK ky game keys")
else:
    print("WARN")