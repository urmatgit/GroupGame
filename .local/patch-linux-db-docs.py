from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")
p = root / "docs" / "DEPLOYMENT.md"
raw = p.read_bytes()
bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")

start = text.index("## 9. Бэкапы и синхронизация баз данных")
end = text.index("## 10. Частые проблемы")
new_section = r"""## 9. Бэкапы и синхронизация баз данных

### 9.1. Linux (Ubuntu) — основной вариант для сервера

Скрипты (bash, без PowerShell):

| Скрипт | Назначение |
|---|---|
| `scripts/db-backup.sh` | ежедневный `pg_dump -Fc` + проверка `pg_restore -l` + ротация + лог |
| `scripts/db-sync.sh` | копия `GroupeGameBase` → `GroupeGameBaseTest` (DROP/CREATE + restore + сверка) |

Готовые systemd-юниты: `deploy/systemd/groupgame-db-backup.{service,timer}` и (опционально)
`deploy/systemd/groupgame-db-sync.{service,timer}`; пример env-файла —
`deploy/groupgame-db.env.example`.

**Установка на сервере** (пусть репозиторий/артефакты лежат в `/opt/groupgame`):

```bash
# 1. каталоги и права
sudo install -d -o groupgame -g groupgame -m 750 /var/backups/groupgame /etc/groupgame

# 2. пароль и параметры (файл не в git!)
sudo install -o root -g groupgame -m 640 \
  /opt/groupgame/deploy/groupgame-db.env.example /etc/groupgame/db-maintenance.env
sudo nano /etc/groupgame/db-maintenance.env        # PGPASSWORD=..., GROUPGAME_PG_USER=groupgame_prod

# 3. systemd-таймер ежедневного бэкапа (03:00)
sudo cp /opt/groupgame/deploy/systemd/groupgame-db-backup.service \
        /opt/groupgame/deploy/systemd/groupgame-db-backup.timer /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now groupgame-db-backup.timer
systemctl list-timers | grep groupgame

# 4. проверить и запустить вручную
sudo systemctl start groupgame-db-backup.service
journalctl -u groupgame-db-backup.service -n 50 --no-pager
ls -lh /var/backups/groupgame/
```

Ручной запуск без systemd:

```bash
sudo -u groupgame /opt/groupgame/scripts/db-backup.sh \
  --db GroupeGameBase --out /var/backups/groupgame --retention 14
```

Параметры скрипта: `--db NAME[,NAME]`, `--out DIR`, `--retention DAYS`, `--host`, `--port`,
`--user`, `--pg-bin DIR`; переменные окружения: `GROUPGAME_PG_HOST`, `GROUPGAME_PG_PORT`,
`GROUPGAME_PG_USER`, `GROUPGAME_DB`, `GROUPGAME_BACKUP_DIR`, `GROUPGAME_BACKUP_RETENTION_DAYS`.
Пароль — только `PGPASSWORD`/`~/.pgpass` (или env-файл systemd), в репозиторий не попадает.

**Вариант с cron (если systemd не используется):**

```cron
# /etc/cron.d/groupgame-backup
0 3 * * * groupgame . /etc/groupgame/db-maintenance.env; /opt/groupgame/scripts/db-backup.sh >> /var/log/groupgame-backup.log 2>&1
```

Дампы имеют права `600`, храните их **вне сервера** (S3/другой хост через `rsync`/`scp`) и
периодически проверяйте восстановление. Retention по умолчанию 14 дней.

### 9.2. Windows (локальная разработка)

На Windows-машине те же задачи выполняют PowerShell-скрипты:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1 -InstallTask   # 03:00
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-sync.ps1
```

Бэкапы — в `.local\backups` (git-ignored), лог `backup.log`; задача Task Scheduler работает в
режиме «Interactive only», для сервера используйте Linux-вариант из 9.1.

### 9.3. Копия Production → Test (`GroupeGameBase` → `GroupeGameBaseTest`)

```bash
# вручную (целевая БД пересоздаётся!)
sudo -u groupgame /opt/groupgame/scripts/db-sync.sh \
  --source GroupeGameBase --target GroupeGameBaseTest

# сохранить промежуточный дамп
... --keep-dump
```

Скрипт делает дамп источника, завершает соединения, делает `DROP/CREATE` тестовой БД,
восстанавливает данные и сверяет `Users`/`__EFMigrationsHistory`. **Защита:** цель обязана
содержать `Test` — перезаписать Production-БД этим скриптом нельзя.

Ежедневно по расписанию (опционально, только для dev/test-контура):

```bash
sudo cp /opt/groupgame/deploy/systemd/groupgame-db-sync.service \
        /opt/groupgame/deploy/systemd/groupgame-db-sync.timer /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now groupgame-db-sync.timer      # 04:00
```

Не включайте sync-таймер на production-сервере, если рядом нет тестового контура.

### 9.4. Восстановление из бэкапа

```bash
# пересоздать БД (внимание: данные текущей БД теряются) и восстановить
sudo -u postgres psql -c 'DROP DATABASE IF EXISTS "GroupeGameBase" WITH (FORCE)'
sudo -u postgres psql -c 'CREATE DATABASE "GroupeGameBase" OWNER groupgame_prod'
sudo -u groupgame pg_restore -h 127.0.0.1 -U groupgame_prod -d GroupeGameBase \
  --no-owner --no-privileges /var/backups/groupgame/GroupeGameBase-<timestamp>.dump
```

После восстановления проверьте `/health/ready`, вход администратора и каталог игр.

"""
text = text[:start] + new_section + text[end:]
p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("OK DEPLOYMENT §9 rewritten")

# checklist: ежедневный бэкап (Linux-команда)
text = p.read_bytes().decode("utf-8").replace("\r\n", "\n")
text = text.replace(
    "- [ ] Ежедневный бэкап PostgreSQL настроен и проверен (`scripts\\db-backup.ps1 -InstallTask` / cron, retention, копия вне сервера)",
    "- [ ] Ежедневный бэкап PostgreSQL настроен и проверен (`groupgame-db-backup.timer` / cron, retention, копия вне сервера)")
p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("OK checklist")

# ---------------------------------------------------------------- README
r = root / "README.md"
raw = r.read_bytes()
rbom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if rbom else "utf-8").replace("\r\n", "\n")
start = text.index("#### Бэкапы и копия БД")
end = text.index("### 1.1 Режимы запуска (Development / Test / Production)")
new_readme = r"""#### Бэкапы и копия БД

**Linux/Ubuntu (сервер):**

```bash
# ежедневный бэкап (pg_dump -Fc + проверка + ротация) → /var/backups/groupgame
sudo -u groupgame /opt/groupgame/scripts/db-backup.sh

# установить/включить ежедневный таймер (03:00)
sudo cp deploy/systemd/groupgame-db-backup.* /etc/systemd/system/
sudo systemctl daemon-reload && sudo systemctl enable --now groupgame-db-backup.timer
systemctl list-timers | grep groupgame

# копия Production-БД в тестовую: GroupeGameBase → GroupeGameBaseTest (цель перезаписывается)
sudo -u groupgame /opt/groupgame/scripts/db-sync.sh
```

**Windows (локальная разработка):** `scripts\db-backup.ps1`, `scripts\db-backup.ps1 -InstallTask`,
`scripts\db-sync.ps1` (бэкапы в `.local\backups`). Подробно, включая env-файл, cron и
восстановление — [`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md) §9.

"""
text = text[:start] + new_readme + text[end:]
r.write_bytes((("\ufeff" if rbom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("OK README backups")

# ---------------------------------------------------------------- TZ v4
tz = root / "Docs_source" / "Group_Game_Единое_ТЗ_для_ИИ_v4.md"
raw = tz.read_bytes()
tbom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if tbom else "utf-8").replace("\r\n", "\n")
repls = [
    ("`scripts\\db-backup.ps1`, Task Scheduler/cron,", "`scripts/db-backup.sh`, systemd-таймер/cron,"),
    ("  `GroupeGameBase` → `GroupeGameBaseTest` (`scripts\\db-sync.ps1`) — при необходимости или по расписанию",
     "  `GroupeGameBase` → `GroupeGameBaseTest` (`scripts/db-sync.sh`) — при необходимости или по расписанию"),
    ("powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-backup.ps1 [-InstallTask]\n"
     "powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-sync.ps1",
     "sudo -u groupgame /opt/groupgame/scripts/db-backup.sh          # ежедневный бэкап (systemd timer)\n"
     "sudo -u groupgame /opt/groupgame/scripts/db-sync.sh            # GroupeGameBase -> GroupeGameBaseTest\n"
     "# Windows (локальная разработка): scripts\\db-backup.ps1 / scripts\\db-sync.ps1"),
]
for old, new in repls:
    if old in text:
        text = text.replace(old, new, 1)
        print("OK TZ:", old[:50])
    else:
        print("WARN TZ:", old[:50])
tz.write_bytes((("\ufeff" if tbom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("done")
