from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")


def patch(rel, pairs):
    path = root / rel
    raw = path.read_bytes()
    bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for i, (old, new) in enumerate(pairs, 1):
        old_n = old.replace("\r\n", "\n")
        new_n = new.replace("\r\n", "\n")
        if old_n not in text:
            print(f"WARN {rel} #{i}: NOT FOUND -> {old_n[:80]!r}")
            continue
        text = text.replace(old_n, new_n, 1)
        print(f"OK {rel} #{i}")
    path.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))


# ---------------------------------------------------------------- DEPLOYMENT
deploy_section = """---
## 9. Бэкапы и синхронизация баз данных

### 9.1. Ежедневный бэкап

Скрипт `scripts\\db-backup.ps1` делает `pg_dump -Fc` (custom-format) базы в `.local\\backups`,
проверяет целостность через `pg_restore -l`, ведёт `backup.log` и удаляет дампы старше
`-RetentionDays` (по умолчанию 14 дней).

```powershell
# разовый бэкап Production-БД
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-backup.ps1

# бэкап нескольких БД (например, prod + test)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-backup.ps1 `
    -Database GroupeGameBase,GroupeGameBaseTest

# ежедневная задача Windows Task Scheduler (03:00)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-backup.ps1 -InstallTask

# удалить задачу
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-backup.ps1 -UninstallTask
```

Параметры: `-Database`, `-OutputDir` (по умолчанию `.local\\backups`), `-RetentionDays`,
`-PgBin` (если PostgreSQL не в стандартном пути), `-Time` (время задачи, по умолчанию `03:00`).

> На Windows задача создаётся в режиме «Interactive only» (выполняется, когда пользователь
> залогинен). Для сервера настройте «Run whether user is logged on or not» / запуск от сервисной
> учётной записи или используйте `cron` на Linux.

**Ubuntu (cron) для Production-БД:**

```bash
# /etc/cron.d/groupgame-backup
0 3 * * * postgres PGPASSWORD='<пароль>' pg_dump -h 127.0.0.1 -U groupgame_prod \
  -Fc --no-owner --no-privileges -f /var/backups/groupgame/GroupeGameBase-$(date +\\%F-\\%H\\%M).dump GroupeGameBase
15 3 * * * postgres find /var/backups/groupgame -name 'GroupeGameBase-*.dump' -mtime +14 -delete
```

Копии храните **вне сервера** (S3/другой хост, `rsync`/`scp`) и регулярно проверяйте восстановление.

**Восстановление:**

```powershell
pg_restore -h 127.0.0.1 -U postgres -d GroupeGameBase --clean --if-exists `
    --no-owner --no-privileges .local\\backups\\GroupeGameBase-<timestamp>.dump
```

### 9.2. Копия Production → Test (`GroupeGameBase` → `GroupeGameBaseTest`)

Скрипт `scripts\\db-sync.ps1` делает дамп `GroupeGameBase`, пересоздаёт `GroupeGameBaseTest`
(DROP/CREATE), восстанавливает данные и сверяет количество пользователей/миграций.

```powershell
# ручная синхронизация (целевая БД перезаписывается!)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-sync.ps1

# сохранить промежуточный дамп
... -KeepDump

# ежедневная задача (04:00) — только для dev/test-контура
... -InstallTask
```

Правила безопасности: цель **обязана** содержать `Test` (Production-базу перезаписать нельзя),
источник и цель не могут совпадать. После синхронизации, если с `GroupeGameBaseTest` работал
Development-API, перезапустите его: `scripts\\run-api.ps1 -Mode Development`.

**Ubuntu (аналог, dev-контур):**

```bash
pg_dump -h 127.0.0.1 -U groupgame_prod -Fc --no-owner --no-privileges GroupeGameBase > /tmp/prod.dump
psql -h 127.0.0.1 -U postgres -d postgres -c 'DROP DATABASE IF EXISTS "GroupeGameBaseTest"'
psql -h 127.0.0.1 -U postgres -d postgres -c 'CREATE DATABASE "GroupeGameBaseTest"'
pg_restore -h 127.0.0.1 -U postgres -d GroupeGameBaseTest --no-owner --no-privileges /tmp/prod.dump
```

---

"""
patch("docs/DEPLOYMENT.md", [(
    "---\n\n## 9. Частые проблемы",
    deploy_section + "## 10. Частые проблемы",
)])

# checklist: добавить ежедневный бэкап
patch("docs/DEPLOYMENT.md", [(
    "- [ ] Бэкапы PostgreSQL настроены и проверены",
    "- [ ] Ежедневный бэкап PostgreSQL настроен и проверен (`scripts\\db-backup.ps1 -InstallTask` / cron, retention, копия вне сервера)",
)])

# ---------------------------------------------------------------- README
readme_section = """#### Бэкапы и копия БД

```powershell
# ежедневный бэкап PostgreSQL (pg_dump -Fc + проверка + ротация 14 дней) → .local\\backups
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-backup.ps1
# поставить ежедневную задачу Windows (03:00) / удалить
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-backup.ps1 -InstallTask
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-backup.ps1 -UninstallTask

# копия Production-БД в тестовую: GroupeGameBase → GroupeGameBaseTest (цель перезаписывается)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-sync.ps1
```

Бэкапы складываются в `.local\\backups` (git-ignored), лог — `backup.log`; синхронизация проверяет
совпадение количества пользователей/миграций. Подробно, включая cron для Ubuntu и восстановление —
[`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md) §9.

### 1.1 Режимы запуска (Development / Test / Production)"""
patch("README.md", [(
    "### 1.1 Режимы запуска (Development / Test / Production)",
    readme_section,
)])

# ---------------------------------------------------------------- TZ v4
tz = root / "Docs_source" / "Group_Game_Единое_ТЗ_для_ИИ_v4.md"
raw = tz.read_bytes()
bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")

pair = (
    "- **Эксплуатация:** резервное копирование PostgreSQL и проверка восстановления; конфигурация",
    "- **Эксплуатация:** ежедневный бэкап PostgreSQL (`scripts\\db-backup.ps1`, Task Scheduler/cron,\n"
    "  ротация, копия вне сервера) и проверка восстановления; копия Production-БД в тестовую\n"
    "  `GroupeGameBase` → `GroupeGameBaseTest` (`scripts\\db-sync.ps1`) — при необходимости или по расписанию\n"
    "  (destructive: цель пересоздаётся, только БД с «Test»); конфигурация",
)
if pair[0] in text:
    text = text.replace(pair[0], pair[1], 1)
    print("OK TZ §26 backup")
else:
    print("WARN TZ §26 backup")

# §28 commands: add db-backup/db-sync after tests commands
anchor = "powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\test.ps1 -Unit\n"
add = anchor + """
# бэкап и синхронизация БД
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-backup.ps1 [-InstallTask]
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-sync.ps1
"""
if "File scripts\\db-backup.ps1 [-InstallTask]" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    print("OK TZ §28 commands")
else:
    print("WARN TZ §28 commands")

tz.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("done")
