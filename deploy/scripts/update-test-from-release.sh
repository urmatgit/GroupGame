#!/usr/bin/env bash
# Обновление Test-контура Group Game из GitHub Release без SSH.
#
#   sudo bash update-test-from-release.sh
#   sudo bash update-test-from-release.sh v2026.12.01
#
# Что делает:
#   - берёт последний (или указанный) GitHub Release;
#   - скачивает groupgame-test-<version>.zip + .sha256 через API;
#   - проверяет SHA256;
#   - останавливает groupgame-test-api;
#   - сохраняет wwwroot/uploads;
#   - распаковывает api/web в /opt/groupgame/test;
#   - чинит Kestrel endpoint в appsettings (HTTP loopback);
#   - запускает сервис, проверяет health, перезагружает nginx.
set -Eeuo pipefail

APP_USER=groupgame
ROOT=/opt/groupgame
TEST="$ROOT/test"
API="$TEST/api"
WEB="$TEST/web"
API_PORT=5444
ENV_FILE=/etc/groupgame/test-api.env
TOKEN_FILE=/etc/groupgame/github-release-token
REPO=urmatgit/GroupGame
TAG="${1:-}"

log() { printf '\n==> %s\n' "$*"; }
die() { printf '\nERROR: %s\n' "$*" >&2; exit 1; }

[ "$(id -u)" -eq 0 ] || die "запустите от root: sudo bash $0 [tag]"
[ -s "$TOKEN_FILE" ] || die "нет токена $TOKEN_FILE"
TOKEN="$(tr -d '\r\n' < "$TOKEN_FILE")"
[ -n "$TOKEN" ] || die "пустой токен $TOKEN_FILE"

WORK="$(mktemp -d /tmp/groupgame-update.XXXXXX)"
trap 'rm -rf "$WORK"' EXIT
RELEASE_JSON="$WORK/release.json"

if [ -z "$TAG" ]; then
  API_URL="https://api.github.com/repos/$REPO/releases/latest"
else
  API_URL="https://api.github.com/repos/$REPO/releases/tags/$TAG"
fi

log "Получаю release: ${TAG:-latest}"
HTTP="$(curl -sS -L --max-time 30 -o "$RELEASE_JSON" -w '%{http_code}' \
  -H "Authorization: Bearer $TOKEN" -H 'Accept: application/vnd.github+json' "$API_URL" || true)"
[ "$HTTP" = "200" ] || die "GitHub API вернул $HTTP. Проверьте тег/токен/Release."

TAG="$(jq -r '.tag_name' "$RELEASE_JSON")"
ZIP_NAME="$(jq -r '[.assets[]?.name | select(test("^groupgame-test-.*\\.zip$"))][0] // empty' "$RELEASE_JSON")"
[ -n "$ZIP_NAME" ] || die "в Release $TAG нет groupgame-test-*.zip"
SHA_NAME="${ZIP_NAME}.sha256"
ZIP_ID="$(jq -r --arg n "$ZIP_NAME" '.assets[] | select(.name==$n) | .id // empty' "$RELEASE_JSON" | head -n1)"
SHA_ID="$(jq -r --arg n "$SHA_NAME" '.assets[] | select(.name==$n) | .id // empty' "$RELEASE_JSON" | head -n1)"
[ -n "$ZIP_ID" ] && [ -n "$SHA_ID" ] || die "в Release $TAG нет $ZIP_NAME и $SHA_NAME"
log "Release $TAG, asset $ZIP_NAME"

curl -fL --retry 2 --max-time 300 -H "Authorization: Bearer $TOKEN" \
  -H 'Accept: application/octet-stream' \
  -o "$WORK/$ZIP_NAME" "https://api.github.com/repos/$REPO/releases/assets/$ZIP_ID"
curl -fL --retry 2 --max-time 120 -H "Authorization: Bearer $TOKEN" \
  -H 'Accept: application/octet-stream' \
  -o "$WORK/$SHA_NAME" "https://api.github.com/repos/$REPO/releases/assets/$SHA_ID"

log "Проверяю SHA256"
sed -i 's/\r$//' "$WORK/$SHA_NAME"
( cd "$WORK" && sha256sum -c "$SHA_NAME" )

log "Проверяю secret/env Test"
[ -s "$ENV_FILE" ] || die "нет $ENV_FILE"
# A CRLF updater could leave trailing \r in values; clean lines before reading secrets.
sed -i 's/\r$//' "$ENV_FILE"
ensure_env_key() {
  local key="$1" value="$2"
  if ! grep -q "^${key}=" "$ENV_FILE"; then
    printf '%s=%s\n' "$key" "$value" >> "$ENV_FILE"
    chown root:groupgame "$ENV_FILE" 2>/dev/null || true
    chmod 640 "$ENV_FILE"
  fi
}
ensure_env_key "Billing__WebhookSecret" "$(openssl rand -hex 32)"
if ! grep -q '^Seed__AdminEmail=' "$ENV_FILE"; then
  ensure_env_key "Seed__AdminEmail" "admin@groupgame.local"
fi
if ! grep -q '^Seed__AdminPassword=' "$ENV_FILE"; then
  TEST_ADMIN_PASSWORD="$(openssl rand -base64 24 | tr -d '\n/+= ')"
  ensure_env_key "Seed__AdminPassword" "$TEST_ADMIN_PASSWORD"
fi
# Always keep the server-side credentials file in sync with the env values actually used by the API.
TEST_ADMIN_EMAIL="$(grep '^Seed__AdminEmail=' "$ENV_FILE" | head -n1 | cut -d= -f2- | tr -d '\r')"
TEST_ADMIN_PASSWORD="$(grep '^Seed__AdminPassword=' "$ENV_FILE" | head -n1 | cut -d= -f2- | tr -d '\r')"
if [ -n "$TEST_ADMIN_EMAIL" ] && [ -n "$TEST_ADMIN_PASSWORD" ]; then
  printf 'TEST_ADMIN_EMAIL=%s\nTEST_ADMIN_PASSWORD=%s\n' \
    "$TEST_ADMIN_EMAIL" "$TEST_ADMIN_PASSWORD" > /root/groupgame-test-credentials.txt
  chmod 600 /root/groupgame-test-credentials.txt
fi

log "Сохраняю uploads"
UPLOADS="$WORK/uploads"
if [ -d "$API/wwwroot/uploads" ]; then
  cp -a "$API/wwwroot/uploads" "$UPLOADS"
fi

log "Останавливаю groupgame-test-api"
systemctl stop groupgame-test-api 2>/dev/null || true

log "Распаковываю $ZIP_NAME"
rm -rf "$TEST"
mkdir -p "$TEST"
python3 - "$WORK/$ZIP_NAME" "$TEST" <<'PY'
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

[ -f "$API/GroupGame.Api" ] || die "в релизе нет api/GroupGame.Api"
[ -f "$WEB/index.html" ] || die "в релизе нет web/index.html"
chmod +x "$API/GroupGame.Api"
install -d -o "$APP_USER" -g "$APP_USER" -m 750 "$API/wwwroot" "$API/.local"

if [ -d "$UPLOADS" ]; then
  rm -rf "$API/wwwroot/uploads"
  cp -a "$UPLOADS" "$API/wwwroot/uploads"
fi

# Kestrel снаружи nginx: HTTP loopback, без PFX/Windows-сертификата.
python3 - "$API" "$API_PORT" <<'PY'
import json
import os
import sys

api_dir, port = sys.argv[1], sys.argv[2]
for name in ("appsettings.json", "appsettings.Test.json"):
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

# Если web собран с absolute API URL — нормализуем на /api.
python3 - "$WEB" <<'PY'
import glob
import os
import re
import sys

web_dir = sys.argv[1]
pattern = re.compile(r"https?://\d{1,3}(?:\.\d{1,3}){3}(?::\d+)?(?:/api)?")
for path in glob.glob(os.path.join(web_dir, "assets", "*.js")):
    with open(path, encoding="utf-8") as handle:
        content = handle.read()
    updated = pattern.sub("/api", content)
    if updated != content:
        with open(path, "w", encoding="utf-8") as handle:
            handle.write(updated)
PY

chown -R "$APP_USER:$APP_USER" "$API"
chown -R "$APP_USER:www-data" "$WEB"
chmod 755 "$ROOT" "$TEST"
chmod -R g+rX "$WEB"
# Загрузки должны быть записываемы сервисом groupgame
install -d -o "$APP_USER" -g "$APP_USER" -m 775 "$API/wwwroot/uploads"
chown -R "$APP_USER:$APP_USER" "$API/wwwroot"
chmod -R u+rwX,g+rwX "$API/wwwroot"

log "Запускаю groupgame-test-api"
systemctl start groupgame-test-api
HEALTH_OK=0
for _ in $(seq 1 30); do
  if curl -fsS --max-time 3 "http://127.0.0.1:${API_PORT}/health/ready" >/dev/null 2>&1; then
    HEALTH_OK=1; break
  fi
  sleep 2
done
[ "$HEALTH_OK" -eq 1 ] || {
  systemctl --no-pager --lines=60 status groupgame-test-api >&2 || true
  die "Test API не поднялся после обновления"
}

if command -v nginx >/dev/null 2>&1 && nginx -t >/dev/null 2>&1; then
  systemctl reload nginx || true
fi

log "Готово: Test обновлён до $TAG"
echo "Тестовый администратор: /root/groupgame-test-credentials.txt"
