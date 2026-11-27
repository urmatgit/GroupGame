from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\docs\DEPLOYMENT.md")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
old = "Готовые systemd-юниты: `deploy/systemd/groupgame-db-backup.{service,timer}` и (опционально)\n`deploy/systemd/groupgame-db-sync.{service,timer}`; пример env-файла —\n`deploy/groupgame-db.env.example`."
new = ("Готовые systemd-юниты: `deploy/systemd/groupgame-db-backup.{service,timer}` и (опционально)\n"
       "`deploy/systemd/groupgame-db-sync.{service,timer}`; пример env-файла —\n"
       "`deploy/groupgame-db.env.example`. Скопируйте на сервер `scripts/db-backup.sh`, `scripts/db-sync.sh`\n"
       "и каталог `deploy/` (или клонируйте репозиторий в `/opt/groupgame`). Нужен пакет\n"
       "`postgresql-client` (обычно уже установлен вместе с сервером PostgreSQL).")
if old in text:
    text = text.replace(old, new, 1)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK copy note")
else:
    print("WARN anchor")