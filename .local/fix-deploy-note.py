from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\docs\DEPLOYMENT.md")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
old = "Скрипт делает дамп источника, завершает соединения, делает `DROP/CREATE` тестовой БД,\nвосстанавливает данные и сверяет `Users`/`__EFMigrationsHistory`."
new = ("Скрипт делает дамп источника, завершает соединения, делает `DROP/CREATE` тестовой БД,\n"
       "восстанавливает данные и сверяет `Users`/`__EFMigrationsHistory`. Учётной записи\n"
       "`GROUPGAME_PG_USER` нужны права `CREATEDB` (обычно используется `postgres` или отдельная\n"
       "роль с `CREATEDB`); бэкапу достаточно прав на чтение БД.")
if old in text:
    text = text.replace(old, new, 1)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK note")
else:
    print("WARN note anchor")