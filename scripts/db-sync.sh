#!/usr/bin/env bash
# Копия рабочей БД GroupeGameBase -> тестовой GroupeGameBaseTest (Ubuntu/Linux).
#
#   sudo -u groupgame /opt/groupgame/scripts/db-sync.sh
#   ./scripts/db-sync.sh --source GroupeGameBase --target GroupeGameBaseTest --keep-dump
#
# ВНИМАНИЕ: целевая БД ПЕРЕСОЗДАЁТСЯ (DROP/CREATE) и полностью заменяется данными источника.
# Разрешены только имена тестовых БД (содержат «Test»); Production-база как цель запрещена.
# Пароль — PGPASSWORD или ~/.pgpass (не в скрипте!). Нужны права CREATEDB на сервере.
set -euo pipefail

SRC="${GROUPGAME_SYNC_SOURCE:-GroupeGameBase}"
TGT="${GROUPGAME_SYNC_TARGET:-GroupeGameBaseTest}"
HOST="${GROUPGAME_PG_HOST:-127.0.0.1}"
PORT="${GROUPGAME_PG_PORT:-5432}"
PG_USER="${GROUPGAME_PG_USER:-postgres}"
OUT="${GROUPGAME_BACKUP_DIR:-/var/backups/groupgame}"
PG_BIN="${GROUPGAME_PG_BIN:-}"
KEEP_DUMP=0

usage() {
  cat <<'EOF'
Использование: db-sync.sh [--source SRC] [--target TGT] [--host H] [--port P] [--user U]
                           [--out DIR] [--pg-bin DIR] [--keep-dump]

Цель обязана содержать «Test». Пароль — PGPASSWORD или ~/.pgpass.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --source) SRC="$2"; shift 2 ;;
    --target) TGT="$2"; shift 2 ;;
    --host) HOST="$2"; shift 2 ;;
    --port) PORT="$2"; shift 2 ;;
    --user) PG_USER="$2"; shift 2 ;;
    --out) OUT="$2"; shift 2 ;;
    --pg-bin) PG_BIN="$2"; shift 2 ;;
    --keep-dump) KEEP_DUMP=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *) echo "Неизвестный аргумент: $1" >&2; usage >&2; exit 2 ;;
  esac
done

[[ "$SRC" != "$TGT" ]] || { echo "Источник и цель совпадают." >&2; exit 2; }
[[ "$SRC" =~ ^[A-Za-z0-9_]+$ && "$TGT" =~ ^[A-Za-z0-9_]+$ ]] || {
  echo "Имена баз: только латиница, цифры и _." >&2; exit 2; }
[[ "$TGT" =~ Test ]] || {
  echo "Цель должна быть тестовой БД (содержать Test), получено: $TGT." >&2; exit 2; }
[[ "$SRC" =~ Test ]] && echo "ВНИМАНИЕ: источник $SRC похож на тестовую базу." >&2 || true

if [[ -n "$PG_BIN" ]]; then
  export PATH="$PG_BIN:$PATH"
fi
for tool in pg_dump pg_restore psql; do
  command -v "$tool" >/dev/null 2>&1 || {
    echo "Не найден $tool. Установите postgresql-client или укажите --pg-bin." >&2; exit 1; }
done

umask 077
mkdir -p "$OUT" || { echo "Не удалось создать каталог: $OUT" >&2; exit 1; }
LOG="$OUT/sync.log"
log() { local line; line="$(date '+%Y-%m-%d %H:%M:%S') $*"; echo "$line" | tee -a "$LOG" >&2; }

ts="$(date '+%Y%m%d-%H%M%S')"
DUMP="$OUT/sync-${SRC}-to-${TGT}-${ts}.dump"
cleanup() {
  if [[ "$KEEP_DUMP" -eq 0 ]]; then rm -f "$DUMP"; fi
}
trap cleanup EXIT

psql_db() { # psql_db <database> <sql>
  psql -h "$HOST" -p "$PORT" -U "$PG_USER" -d "$1" -v ON_ERROR_STOP=1 -t -A -c "$2"
}

log "=== Синхронизация ${SRC} -> ${TGT} ==="

# 1. Контрольные значения источника.
src_users="$(psql_db "$SRC" 'SELECT count(*) FROM "Users"')"
src_migrations="$(psql_db "$SRC" 'SELECT count(*) FROM "__EFMigrationsHistory"')"
log "Источник: Users=${src_users}, migrations=${src_migrations}"

# 2. Дамп источника.
log "pg_dump: ${SRC} -> ${DUMP}"
pg_dump -h "$HOST" -p "$PORT" -U "$PG_USER" -d "$SRC" \
  -Fc --no-owner --no-privileges -f "$DUMP" 2>>"$LOG"
[[ -s "$DUMP" ]] || { log "ОШИБКА: пустой дамп"; exit 1; }
log "Дамп готов: $(du -m "$DUMP" | awk '{print $1}') МБ"

# 3. Пересоздаём тестовую БД.
log "Пересоздаю ${TGT} ..."
psql_db postgres "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '${TGT}' AND pid <> pg_backend_pid()" >/dev/null
psql_db postgres "DROP DATABASE IF EXISTS \"${TGT}\" WITH (FORCE)" >/dev/null
psql_db postgres "CREATE DATABASE \"${TGT}\"" >/dev/null

# 4. Восстанавливаем дамп.
log "pg_restore -> ${TGT} ..."
pg_restore -h "$HOST" -p "$PORT" -U "$PG_USER" -d "$TGT" \
  --no-owner --no-privileges --exit-on-error "$DUMP" 2>>"$LOG"

# 5. Проверка полноты.
tgt_users="$(psql_db "$TGT" 'SELECT count(*) FROM "Users"')"
tgt_migrations="$(psql_db "$TGT" 'SELECT count(*) FROM "__EFMigrationsHistory"')"
log "Цель: Users=${tgt_users}, migrations=${tgt_migrations}"
[[ "$tgt_users" == "$src_users" ]] || { log "ОШИБКА: Users не совпадают (${src_users} != ${tgt_users})"; exit 1; }
[[ "$tgt_migrations" == "$src_migrations" ]] || { log "ОШИБКА: migrations не совпадают"; exit 1; }

log "OK: ${SRC} -> ${TGT} синхронизированы (Users=${tgt_users})."
if [[ "$KEEP_DUMP" -eq 1 ]]; then
  log "Промежуточный дамп сохранён: ${DUMP}"
fi
echo "Если с тестовой БД работал Development-API — перезапустите его." >&2
