from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\src\GroupGame.Application\Features\Games\GameQueries.cs")
text = p.read_text(encoding="utf-8")
text = text.replace("await _db.GameAttendance.AsNoTracking()", "await _db.GameAttendances.AsNoTracking()")
p.write_text(text, encoding="utf-8")
print("fixed GameAttendances")