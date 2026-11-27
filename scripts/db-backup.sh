#!/usr/bin/env bash
# Ежедневный бэкап PostgreSQL (Ubuntu/Linux): pg_dump -Fc + проверка + ротация.
#
#   sudo -u groupgame /opt/groupgame/scripts/db-backup.sh
#   GROUPGAME_DB=GroupeGameBase ./scripts/db-backup.sh
#   ./scripts/db-backup.sh --db GroupeGameBase --out /var/backups/groupgame --retention 14
#
# Параметры/переменные окружения:
#   GROUPGAME_PG_HOST (127.0.0.1), GROUPGAME_PG_PORT (5432), GROUPGAME_PG_USER (postgres),
#   GROUPGAME_DB (GroupeGameBase), GROUPGAME_BACKUP_DIR (/var/backups/groupgame),
#   GROUPGAME_BACKUP_RETENTION_DAYS (14). Пароль — PGPASSWORD или ~/.pgpass (не в скрипте!).
#
# Дампы: <DB>-<timestamp>.dump в каталоге бэкапов, лог backup.log, права 600 (umask 077).
# Ротация: файлы старше retention дней удаляются. Целостность проверяется pg_restore -l.
set -euo pipefail

HOST="${GROUPGAME_PG_HOST:-127.0.0.1}"
PORT="${GROUPGAME_PG_PORT:-5432}"
PG_USER="${GROUPGAME_PG_USER:-postgres}"
DB="${GROUPGAME_DB:-GroupeGameBase}"
OUT="${GROUPGAME_BACKUP_DIR:-/var/backups/groupgame}"
RETENTION="${GROUPGAME_BACKUP_RETENTION_DAYS:-14}"
PG_BIN="${GROUPGAME_PG_BIN:-}"

usage() {
  cat <<'EOF'
Использование: db-backup.sh [--db NAME[,NAME]] [--out DIR] [--retention DAYS]
                            [--host H] [--port P] [--user U] [--pg-bin DIR]

Пароль PostgreSQL задаётся через PGPASSWORD или ~/.pgpass.
По умолчанию: GroupeGameBase, /var/backups/groupgame, retention 14 дней.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --db) DB="$2"; shift 2 ;;
    --out) OUT="$2"; shift 2 ;;
    --retention) RETENTION="$2"; shift 2 ;;
    --host) HOST="$2"; shift 2 ;;
    --port) PORT="$2"; shift 2 ;;
    --user) PG_USER="$2"; shift 2 ;;
    --pg-bin) PG_BIN="$2"; shift 2 ;;
    -h|--help) usage; exit 0 ;;
    *) echo "Неизвестный аргумент: $1" >&2; usage >&2; exit 2 ;;
  esac
done

[[ "$RETENTION" =~ ^[0-9]+$ ]] || { echo "Retention должен быть числом дней." >&2; exit 2; }

if [[ -n "$PG_BIN" ]]; then
  export PATH="$PG_BIN:$PATH"
fi
for tool in pg_dump pg_restore; do
  command -v "$tool" >/dev/null 2>&1 || {
    echo "Не найден $tool. Установите postgresql-client или укажите --pg-bin." >&2; exit 1; }
done

# Дампы содержат персональные данные: доступ только владельцу.
umask 077
mkdir -p "$OUT" || { echo "Не удалось создать каталог бэкапов: $OUT" >&2; exit 1; }
[[ -w "$OUT" ]] || { echo "Нет прав на запись в $OUT (запустите от groupgame/postgres)." >&2; exit 1; }

LOG="$OUT/backup.log"
log() { local line; line="$(date '+%Y-%m-%d %H:%M:%S') $*"; echo "$line" | tee -a "$LOG" >&2; }

# Имя БД — только латиница/цифры/_, чтобы не ломать пути и SQL.
validate_db() {
  [[ "$1" =~ ^[A-Za-z0-9_]+$ ]] || { echo "Некорректное имя базы: $1" >&2; exit 2; }
}

IFS=',' read -r -a databases <<< "$DB"
if [[ ${#databases[@]} -eq 0 ]]; then
  echo "Не указана база для бэкапа." >&2
  exit 2
fi

FAILED=0
log "=== Бэкап: $DB ==="
for raw_db in "${databases[@]}"; do
  db="$(echo "$raw_db" | xargs)"
  [[ -z "$db" ]] && continue
  validate_db "$db"
  ts="$(date '+%Y%m%d-%H%M%S')"
  file="$OUT/${db}-${ts}.dump"
  tmp="${file}.part"
  log "pg_dump: ${db} -> ${file}"
  if ! pg_dump -h "$HOST" -p "$PORT" -U "$PG_USER" -d "$db" \
      -Fc --no-owner --no-privileges -f "$tmp" 2>>"$LOG"; then
    rm -f "$tmp"
    log "ОШИБКА: pg_dump для ${db}"
    FAILED=1
    continue
  fi
  if ! pg_restore -l "$tmp" >/dev/null 2>>"$LOG"; then
    rm -f "$tmp"
    log "ОШИБКА: дамп ${db} не читается pg_restore"
    FAILED=1
    continue
  fi
  mv "$tmp" "$file"
  size_mb="$(du -m "$file" | awk '{print $1}')"
  log "OK: ${db} (~${size_mb} МБ) — целостность подтверждена"

  # Ротация старых дампов этой базы (mtime, а не имя — часовой пояс не важен).
  while IFS= read -r old; do
    [[ -n "$old" ]] || continue
    rm -f "$old"
    log "Ротация: удалён $(basename "$old")"
  done < <(find "$OUT" -maxdepth 1 -type f -name "${db}-*.dump" -mtime +"$RETENTION" -print 2>/dev/null)
done

if [[ "$FAILED" -ne 0 ]]; then
  log "=== Бэкап завершён с ошибками ==="
  exit 1
fi
log "=== Готово: $DB, каталог $OUT ==="
