#!/usr/bin/env bash
# Обновление Production (mygroupgame.ru) из GitHub Release.
#
#   sudo bash update-prod-from-release.sh
#   sudo bash update-prod-from-release.sh v2026.12.11
#
# Что делает:
#   - находит последний Release с asset groupgame-prod-*.zip;
#   - скачивает ZIP + SHA256, проверяет;
#   - делает дамп GroupeGameBase;
#   - останавливает groupgame-prod-api;
#   - сохраняет wwwroot/uploads;
#   - применяет efbundle (Production: Database:AutoMigrate=false);
#   - обновляет /opt/groupgame/prod/api и /web;
#   - запускает сервис, проверяет health, перезагружает nginx.
set -Eeuo pipefail

APP_USER=groupgame
ROOT=/opt/groupgame
PROD="$ROOT/prod"
API="$PROD/api"
WEB="$PROD/web"
API_PORT=5443
TOKEN_FILE=/etc/groupgame/github-release-token
ENV_FILE=/etc/groupgame/prod-api.env
SERVICE=groupgame-prod-api
BACKUP_DIR=/var/backups/groupgame
REPO=urmatgit/GroupGame
TAG="${1:-}"

log() { printf '\n==> %s\n' "$*"; }
die() { printf '\nERROR: %s\n' "$*" >&2; exit 1; }

[ "$(id -u)" -eq 0 ] || die "запустите от root: sudo bash $0 [tag]"
[ -s "$TOKEN_FILE" ] || die "нет токена $TOKEN_FILE"
TOKEN="$(tr -d '\r\n' < "$TOKEN_FILE")"
[ -n "$TOKEN" ] || die "пустой токен"
[ -f "$ENV_FILE" ] || die "нет $ENV_FILE. Сначала выполните install-prod-vps.sh"
[ -n "$(command -v jq || true)" ] || die "нужен jq"
[ -n "$(command -v python3 || true)" ] || die "нужен python3"

WORK="$(mktemp -d /tmp/groupgame-prod-update.XXXXXX)"
trap 'rm -rf "$WORK"' EXIT
RELEASE_JSON="$WORK/release.json"
HEADERS=(-H "Authorization: Bearer $TOKEN" -H 'Accept: application/vnd.github+json')

if [ -z "$TAG" ]; then
  log "Ищу последний Release с Production-артефактом"
  curl -fsSL --max-time 30 "${HEADERS[@]}" \
    "https://api.github.com/repos/$REPO/releases?per_page=30" -o "$WORK/releases.json"
  TAG="$(jq -r '[.[] | select(.prerelease == false or .prerelease == true) | select(any(.assets[]?.name; test("^groupgame-prod-.*\\.zip$")))] | .[0].tag_name // empty' "$WORK/releases.json")"
else
  log "Использую Release $TAG"
  RELEASE_URL="https://api.github.com/repos/$REPO/releases/tags/$TAG"
  curl -fsSL --max-time 30 "${HEADERS[@]}" "$RELEASE_URL" -o "$RELEASE_JSON" || die "Release $TAG не найден"
fi
[ -n "$TAG" ] || die "не найден ни один Release с groupgame-prod-*.zip"
if [ ! -s "$RELEASE_JSON" ]; then
  curl -fsSL --max-time 30 "${HEADERS[@]}" \
    "https://api.github.com/repos/$REPO/releases/tags/$TAG" -o "$RELEASE_JSON"
fi

ZIP_NAME="$(jq -r '[.assets[]?.name | select(test("^groupgame-prod-.*\\.zip$"))][0] // empty' "$RELEASE_JSON")"
[ -n "$ZIP_NAME" ] || die "в Release $TAG нет groupgame-prod-*.zip"
SHA_NAME="${ZIP_NAME}.sha256"
ZIP_ID="$(jq -r --arg n "$ZIP_NAME" '.assets[] | select(.name==$n) | .id' "$RELEASE_JSON" | head -n1)"
SHA_ID="$(jq -r --arg n "$SHA_NAME" '.assets[] | select(.name==$n) | .id' "$RELEASE_JSON" | head -n1)"
[ -n "$ZIP_ID" ] && [ -n "$SHA_ID" ] || die "в Release $TAG нет $ZIP_NAME и $SHA_NAME"
log "Release $TAG, asset $ZIP_NAME"

curl -fL --retry 2 --max-time 300 "${HEADERS[@]}" -H 'Accept: application/octet-stream' \
  -o "$WORK/$ZIP_NAME" "https://api.github.com/repos/$REPO/releases/assets/$ZIP_ID"
curl -fL --retry 2 --max-time 120 "${HEADERS[@]}" -H 'Accept: application/octet-stream' \
  -o "$WORK/$SHA_NAME" "https://api.github.com/repos/$REPO/releases/assets/$SHA_ID"
sed -i 's/\r$//' "$WORK/$SHA_NAME"
( cd "$WORK" && sha256sum -c "$SHA_NAME" ) || die "SHA256 не совпал"

# Дамп БД
if command -v pg_dump >/dev/null 2>&1; then
  install -d -m 700 "$BACKUP_DIR"
  DB_NAME="$(grep -oP 'Database=\K[^;]+' "$ENV_FILE" | head -n1 || true)"
  if [ -n "$DB_NAME" ]; then
    log "Дамп базы $DB_NAME"
    runuser -u postgres -- pg_dump -Fc "$DB_NAME" > "$BACKUP_DIR/${DB_NAME}_$(date +%Y%m%d_%H%M%S).dump" \
      || die "не удалось сделать дамп БД"
  fi
fi

log "Останавливаю $SERVICE"
systemctl stop "$SERVICE" 2>/dev/null || true

log "Сохраняю uploads"
UPLOADS="$WORK/uploads"
if [ -d "$API/wwwroot/uploads" ]; then
  cp -a "$API/wwwroot/uploads" "$UPLOADS"
fi

log "Распаковываю $ZIP_NAME"
rm -rf "$WORK/release"
mkdir -p "$WORK/release"
python3 - "$WORK/$ZIP_NAME" "$WORK/release" <<'PY'
import os
import shutil
import sys
import zipfile

zip_path, dest = sys.argv[1], sys.argv[2]
with zipfile.ZipFile(zip_path) as archive:
    for info in archive.infolist():
        name = info.filename.replace("\\", "/").lstrip("/")
        if not name or name.endswith("/"):
            continue
        parts = [part for part in name.split("/") if part not in ("", ".")]
        if any(part == ".." for part in parts):
            raise SystemExit(f"unsafe path in zip: {name}")
        target = os.path.join(dest, *parts)
        os.makedirs(os.path.dirname(target), exist_ok=True)
        with archive.open(info) as source, open(target, "wb") as output:
            shutil.copyfileobj(source, output)
PY

[ -f "$WORK/release/api/GroupGame.Api" ] || die "в релизе нет api/GroupGame.Api"
[ -f "$WORK/release/web/index.html" ] || die "в релизе нет web/index.html"
[ -f "$WORK/release/efbundle" ] || die "в production-релизе нет efbundle"

# Заменяем api/web, сохраняя uploads
rm -rf "$API" "$WEB"
mkdir -p "$PROD"
cp -a "$WORK/release/api" "$API"
cp -a "$WORK/release/web" "$WEB"
install -d -o "$APP_USER" -g "$APP_USER" -m 750 "$API/wwwroot" "$API/.local"
if [ -d "$UPLOADS" ]; then
  rm -rf "$API/wwwroot/uploads"
  cp -a "$UPLOADS" "$API/wwwroot/uploads"
fi
chmod +x "$API/GroupGame.Api"

# Kestrel только loopback HTTP, TLS на nginx.
python3 - "$API" "$API_PORT" <<'PY'
import json
import os
import sys

api_dir, port = sys.argv[1], sys.argv[2]
for name in ("appsettings.json", "appsettings.Production.json"):
    path = os.path.join(api_dir, name)
    if not os.path.exists(path):
        continue
    with open(path, encoding="utf-8") as handle:
        data = json.load(handle)
    kestrel = data.setdefault("Kestrel", {})
    endpoints = kestrel.setdefault("Endpoints", {})
    endpoints.setdefault("Https", {})["Url"] = f"http://127.0.0.1:{port}"
    kestrel.pop("Certificates", None)
    data.setdefault("Https", {})["Enforce"] = False
    with open(path, "w", encoding="utf-8") as handle:
        json.dump(data, handle, indent=2, ensure_ascii=False)
        handle.write("\n")
PY

chown -R "$APP_USER:$APP_USER" "$API"
chown -R "$APP_USER:www-data" "$WEB"
chmod 755 "$ROOT" "$PROD"
chmod -R g+rX "$WEB"
install -d -o "$APP_USER" -g "$APP_USER" -m 775 "$API/wwwroot/uploads"
chown -R "$APP_USER:$APP_USER" "$API/wwwroot"
chmod -R u+rwX,g+rwX "$API/wwwroot"

log "Проверяю Billing secret в env"
if [ -s "$ENV_FILE" ] && ! grep -q '^Billing__WebhookSecret=' "$ENV_FILE"; then
  printf 'Billing__WebhookSecret=%s\n' "$(openssl rand -hex 32)" >> "$ENV_FILE"
  chown root:groupgame "$ENV_FILE" 2>/dev/null || true
  chmod 640 "$ENV_FILE"
fi

log "Применяю миграции efbundle"
(
  # Безопасно читаем env-файл, не выполняя его как shell-скрипт.
  while IFS= read -r line; do
    case "$line" in ''|\#*) continue;; esac
    key="${line%%=*}"
    value="${line#*=}"
    case "$value" in
      \'*\') value="${value:1:${#value}-2}" ;;
      \"*\") value="${value:1:${#value}-2}" ;;
    esac
    export "$key=$value"
  done < "$ENV_FILE"
  cd "$PROD"
  install -m 755 "$WORK/release/efbundle" "$PROD/efbundle"
  "$PROD/efbundle" || exit 1
) || die "efbundle не применился — сервис не запущен"

log "Запускаю $SERVICE"
systemctl start "$SERVICE"
HEALTH_OK=0
for _ in $(seq 1 40); do
  if curl -fsS --max-time 3 "http://127.0.0.1:${API_PORT}/health/ready" >/dev/null 2>&1; then
    HEALTH_OK=1; break
  fi
  sleep 2
done
[ "$HEALTH_OK" -eq 1 ] || {
  systemctl --no-pager --lines=80 status "$SERVICE" >&2 || true
  die "Production API не поднялся после обновления"
}

if command -v nginx >/dev/null 2>&1 && nginx -t >/dev/null 2>&1; then
  systemctl reload nginx || true
fi

log "Готово: Production обновлён до $TAG"
[ -f "$PROD/VERSION" ] && cat "$PROD/VERSION"
curl -fsS "http://127.0.0.1:${API_PORT}/api/system/info" | jq . || true
