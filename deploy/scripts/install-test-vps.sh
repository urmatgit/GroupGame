#!/usr/bin/env bash
# Установка ТОЛЬКО готового Test-релиза Group Game на VPS (без сборки и без SSH).
#
#   sudo bash install-test-vps.sh test.mygroupgame.ru
#   sudo bash install-test-vps.sh test.mygroupgame.ru v2026.11.30 2026.11.30
#
# Что делает:
#   1. ставит/запускает PostgreSQL, создаёт GroupeGameBaseTest;
#   2. скачивает groupgame-test-<version>.zip через GitHub API (Bearer token);
#   3. проверяет SHA256, распаковывает api/web/deploy в /opt/groupgame/test;
#   4. генерирует env/JWT, ставит systemd groupgame-test-api;
#   5. выпускает TLS Let's Encrypt и настраивает nginx на указанный домен;
#   6. запускает и проверяет health/test API.
#
# Ничего не собирает: требуется только скачать ~65 МБ и распаковать.
# Токен: /etc/groupgame/github-release-token (fine-grained, Contents: Read).
set -Eeuo pipefail

DOMAIN="${1:-test.mygroupgame.ru}"
TAG="${2:-v2026.11.30}"
VERSION="${3:-2026.11.30}"
DOMAIN="${DOMAIN#http://}"
DOMAIN="${DOMAIN#https://}"
DOMAIN="${DOMAIN%%/*}"

APP_USER=groupgame
ROOT=/opt/groupgame
TEST="$ROOT/test"
API="$TEST/api"
WEB="$TEST/web"
API_PORT=5444
DB_NAME=GroupeGameBaseTest
DB_USER=groupgame_test
ENV_FILE=/etc/groupgame/test-api.env
TOKEN_FILE=/etc/groupgame/github-release-token
REPO=urmatgit/GroupGame
CERTBOT_EMAIL="${CERTBOT_EMAIL:-admin@$DOMAIN}"
SMTP_PROVIDER="${SMTP_PROVIDER:-Dev}"
SMTP_HOST="${SMTP_HOST:-}"
SMTP_PORT="${SMTP_PORT:-587}"
SMTP_USER="${SMTP_USER:-}"
SMTP_PASSWORD="${SMTP_PASSWORD:-}"
SMTP_FROM="${SMTP_FROM:-no-reply@$DOMAIN}"
SMTP_ENABLE_SSL="${SMTP_ENABLE_SSL:-true}"
TMP_ZIP="/tmp/groupgame-test-${VERSION}.zip"
TMP_SHA="${TMP_ZIP}.sha256"
TMP_JSON="/tmp/groupgame-release-${TAG}.json"

log() { printf '\n==> %s\n' "$*"; }
die() { printf '\nERROR: %s\n' "$*" >&2; exit 1; }

[ "$(id -u)" -eq 0 ] || die "запустите от root: sudo bash $0 $DOMAIN"
[[ "$DOMAIN" =~ ^[A-Za-z0-9.-]+$ ]] || die "некорректный домен: $DOMAIN"

log "Test: домен $DOMAIN, release $TAG, версия $VERSION"

# на VPS с диском 10 ГБ не держим исходники/сборочные каталоги
rm -rf "$ROOT/src"

# ------------------------------------------------------------------ пакеты
export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y \
  curl wget unzip jq openssl ca-certificates python3 \
  nginx postgresql postgresql-contrib certbot python3-certbot-nginx \
  ufw fail2ban
apt-get clean

systemctl enable --now postgresql
systemctl enable --now nginx
pg_isready >/dev/null || die "PostgreSQL не запустился"
log "PostgreSQL запущен: $(pg_isready)"

# firewall для ACME/HTTPS; в панели Aeza тоже должны быть открыты 80/443
ufw allow 80/tcp >/dev/null 2>&1 || true
ufw allow 443/tcp >/dev/null 2>&1 || true

# ------------------------------------------------------------------ пользователь/каталоги
# adduser --system на Ubuntu может создать пользователя без одноимённой группы,
# поэтому группу создаём отдельно и делаем её основной для пользователя.
if ! getent group "$APP_USER" >/dev/null 2>&1; then
  groupadd --system "$APP_USER"
fi
if ! id "$APP_USER" >/dev/null 2>&1; then
  useradd --system --home "$ROOT" --shell /bin/bash --gid "$APP_USER" "$APP_USER"
else
  usermod -g "$APP_USER" "$APP_USER"
fi
install -d -o "$APP_USER" -g "$APP_USER" -m 750 "$TEST" "$API" "$API/wwwroot" "$API/.local" "$WEB"
install -d -o root -g "$APP_USER" -m 750 /etc/groupgame

# ------------------------------------------------------------------ DNS
RESOLVED="$(getent ahostsv4 "$DOMAIN" 2>/dev/null | awk 'NR==1{print $1}')"
[ -n "$RESOLVED" ] || die "$DOMAIN не разрешается в DNS. Создайте A-запись на IP VPS и повторите."
log "DNS: $DOMAIN -> $RESOLVED"

# ------------------------------------------------------------------ PostgreSQL
log "PostgreSQL: роль и база $DB_NAME"
DB_PASS="$(openssl rand -hex 24)"
if [ "$(runuser -u postgres -- psql -tAc "SELECT 1 FROM pg_roles WHERE rolname='$DB_USER'")" != "1" ]; then
  runuser -u postgres -- psql -v ON_ERROR_STOP=1 -c "CREATE ROLE $DB_USER LOGIN PASSWORD '$DB_PASS';"
else
  runuser -u postgres -- psql -v ON_ERROR_STOP=1 -c "ALTER ROLE $DB_USER WITH LOGIN PASSWORD '$DB_PASS';"
fi
if [ "$(runuser -u postgres -- psql -tAc "SELECT 1 FROM pg_database WHERE datname='$DB_NAME'")" != "1" ]; then
  runuser -u postgres -- createdb -O "$DB_USER" "$DB_NAME"
fi
runuser -u postgres -- psql -v ON_ERROR_STOP=1 -d "$DB_NAME" -c 'CREATE EXTENSION IF NOT EXISTS pgcrypto;'

# ------------------------------------------------------------------ release по HTTPS
TOKEN=""
if [ -s "$TOKEN_FILE" ]; then TOKEN="$(tr -d '\r\n' < "$TOKEN_FILE")"; fi
[ -n "$TOKEN" ] || die "нет токена $TOKEN_FILE (нужен GitHub Contents: Read)"

log "Проверяю GitHub Release $TAG"
HTTP_CODE="$(curl -sS -L --max-time 30 -o "$TMP_JSON" -w '%{http_code}' \
  -H "Authorization: Bearer $TOKEN" \
  -H 'Accept: application/vnd.github+json' \
  "https://api.github.com/repos/$REPO/releases/tags/$TAG" || true)"
[ "$HTTP_CODE" = "200" ] || die "GitHub API вернул $HTTP_CODE для $TAG. Проверьте тег/токен/публикацию Release."

ZIP_NAME="groupgame-test-${VERSION}.zip"
SHA_NAME="${ZIP_NAME}.sha256"
asset_id() {
  jq -r --arg n "$1" '.assets[] | select(.name == $n) | .id // empty' "$TMP_JSON" | head -n1
}
ZIP_ID="$(asset_id "$ZIP_NAME")"
SHA_ID="$(asset_id "$SHA_NAME")"
[ -n "$ZIP_ID" ] && [ -n "$SHA_ID" ] || {
  echo "В Release $TAG нет asset-файлов $ZIP_NAME и $SHA_NAME. Есть:" >&2
  jq -r '.assets[]?.name // "(нет)"' "$TMP_JSON" >&2
  exit 1
}

log "Скачиваю $ZIP_NAME"
curl -fL --retry 2 --max-time 300 \
  -H "Authorization: Bearer $TOKEN" -H 'Accept: application/octet-stream' \
  -o "$TMP_ZIP" "https://api.github.com/repos/$REPO/releases/assets/$ZIP_ID"
curl -fL --retry 2 --max-time 120 \
  -H "Authorization: Bearer $TOKEN" -H 'Accept: application/octet-stream' \
  -o "$TMP_SHA" "https://api.github.com/repos/$REPO/releases/assets/$SHA_ID"

log "Проверяю SHA256"
# .sha256 мог быть загружен с Windows (CRLF); sha256sum ждёт LF
sed -i 's/\r$//' "$TMP_SHA"
( cd /tmp && sha256sum -c "$(basename "$TMP_SHA")" )

log "Распаковываю в $TEST"
log "Свободно на диске: $(df -h / | awk 'NR==2{print $4}')"
# сохранить загруженные фото при повторном запуске
UPLOADS_SAVE=""
if [ -d "$API/wwwroot/uploads" ]; then
  UPLOADS_SAVE="$(mktemp -d)"
  cp -a "$API/wwwroot/uploads" "$UPLOADS_SAVE/"
fi
rm -rf "$TEST"
mkdir -p "$TEST"
rm -rf "$TEST"
mkdir -p "$TEST"

# ZIP собран на Windows, поэтому внутри могут быть обратные слэши в путях
# (web\\brand\\logo.png). Linux unzip на таких архивах ругается/выходит с ошибкой.
# Распаковываем через Python и нормализуем пути к виду web/brand/logo.png.
if ! python3 - "$TMP_ZIP" "$TEST" <<'PY'
import os
import shutil
import sys
import zipfile

zip_path, dest = sys.argv[1], sys.argv[2]
os.makedirs(dest, exist_ok=True)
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
then
  echo "" >&2
  echo "Не удалось распаковать релиз. Диагностика:" >&2
  df -h / >&2 || true
  ls -lh "$TMP_ZIP" >&2 || true
  die "распаковка python3 завершилась с ошибкой"
fi
if [ -n "$UPLOADS_SAVE" ] && [ -d "$UPLOADS_SAVE/uploads" ]; then
  install -d -o "$APP_USER" -g "$APP_USER" "$API/wwwroot"
  rm -rf "$API/wwwroot/uploads"
  cp -a "$UPLOADS_SAVE/uploads" "$API/wwwroot/uploads"
  rm -rf "$UPLOADS_SAVE"
fi
[ -f "$API/GroupGame.Api" ] || die "в релизе нет api/GroupGame.Api"
[ -f "$WEB/index.html" ] || die "в релизе нет web/index.html"
# ReadWritePaths в systemd требует существующие каталоги, иначе 226/NAMESPACE
install -d -o "$APP_USER" -g "$APP_USER" -m 750 "$API/wwwroot" "$API/.local"
# ZIP с Windows не сохраняет executable bit — ставим явно
chmod +x "$API/GroupGame.Api"
[ -x "$API/GroupGame.Api" ] || die "не удалось сделать GroupGame.Api исполняемым"
rm -f "$TMP_ZIP" "$TMP_SHA"

# ------------------------------------------------------------------ JWT/env
log "Генерирую JWT/env"
JWT_KEY="$(openssl rand -base64 48 | tr -d '\n')"
TEST_ADMIN_EMAIL="admin@groupgame.local"
TEST_ADMIN_PASSWORD="$(openssl rand -base64 24 | tr -d '\n/+= ')"
BILLING_WEBHOOK_SECRET="$(openssl rand -hex 32)"
# TLS снаружи терминирует nginx; Kestrel слушает HTTP только на loopback.

cat > "$ENV_FILE" <<EOF
ASPNETCORE_ENVIRONMENT=Test
ASPNETCORE_URLS=http://127.0.0.1:${API_PORT}
# appsettings.json содержит Kestrel:Endpoints:Https:Url=https://127.0.0.1:5443;
# переопределяем endpoint на loopback HTTP, иначе Kestrel ищет сертификат localhost.
Kestrel__Endpoints__Https__Url=http://127.0.0.1:${API_PORT}
ConnectionStrings__Default=Host=127.0.0.1;Port=5432;Database=${DB_NAME};Username=${DB_USER};Password=${DB_PASS};Application Name=GroupGame.Test
Jwt__SigningKey=${JWT_KEY}
Billing__WebhookSecret=${BILLING_WEBHOOK_SECRET}
Seed__AdminEmail=${TEST_ADMIN_EMAIL}
Seed__AdminPassword=${TEST_ADMIN_PASSWORD}
Cors__AllowedOrigins__0=https://${DOMAIN}
Https__Port=${API_PORT}
Https__Enforce=false
Payments__Provider=Simulated
Database__AutoMigrate=true
Email__Provider=${SMTP_PROVIDER}
Email__UseDevOutbox=true
Email__From=${SMTP_FROM}
Email__DisplayName=Group Game
Email__Smtp__Host=${SMTP_HOST}
Email__Smtp__Port=${SMTP_PORT}
Email__Smtp__User=${SMTP_USER}
Email__Smtp__Password=${SMTP_PASSWORD}
Email__Smtp__EnableSsl=${SMTP_ENABLE_SSL}
EOF
chown root:"$APP_USER" "$ENV_FILE"
chmod 640 "$ENV_FILE"
printf 'TEST_ADMIN_EMAIL=%s\nTEST_ADMIN_PASSWORD=%s\n' \
  "$TEST_ADMIN_EMAIL" "$TEST_ADMIN_PASSWORD" > /root/groupgame-test-credentials.txt
chmod 600 /root/groupgame-test-credentials.txt

# appsettings.json жёстко задаёт Kestrel HTTPS 5443 и Windows-store сертификат.
# На Linux это падает ещё до старта. Для Test правим опубликованный appsettings:
# Kestrel слушает HTTP loopback, TLS остаётся на nginx.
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
    https = endpoints.setdefault("Https", {})
    https["Url"] = f"http://127.0.0.1:{port}"
    kestrel.pop("Certificates", None)
    data.setdefault("Https", {})["Enforce"] = False
    with open(path, "w", encoding="utf-8") as handle:
        json.dump(data, handle, indent=2, ensure_ascii=False)
        handle.write("\n")
PY

# В некоторых сборках web API URL вшит абсолютом (например, https://IP).
# Для Test за тем же nginx это должно быть относительное /api.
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
        print(f"patched API base in {path}")
PY

chown -R "$APP_USER:$APP_USER" "$API"
chown -R "$APP_USER:www-data" "$WEB"
# nginx (www-data) должен пройти через /opt/groupgame и /opt/groupgame/test
chmod 755 "$ROOT" "$TEST"
chmod -R g+rX "$WEB"

# ------------------------------------------------------------------ systemd
log "Ставлю systemd groupgame-test-api"
systemctl stop groupgame-test-api 2>/dev/null || true
install -m 644 "$TEST/deploy/systemd/groupgame-test-api.service" /etc/systemd/system/groupgame-test-api.service
systemctl daemon-reload
systemctl enable groupgame-test-api >/dev/null
systemctl restart groupgame-test-api

log "Жду health Test API"
HEALTH_OK=0
for _ in $(seq 1 30); do
  if curl -fsS --max-time 3 "http://127.0.0.1:${API_PORT}/health/ready" >/dev/null 2>&1; then
    HEALTH_OK=1; break
  fi
  sleep 2
done
if [ "$HEALTH_OK" -ne 1 ]; then
  systemctl --no-pager --lines=80 status groupgame-test-api >&2 || true
  die "Test API не поднялся. journalctl -u groupgame-test-api -n 100 --no-pager"
fi
log "Test API: healthy"

# ------------------------------------------------------------------ nginx/TLS
log "Настраиваю nginx и TLS для $DOMAIN"
rm -f /etc/nginx/sites-enabled/default
install -d -m 755 /var/www/certbot

cat > /etc/nginx/sites-available/groupgame-test <<EOF
server {
    listen 80;
    listen [::]:80;
    server_name ${DOMAIN};
    location /.well-known/acme-challenge/ { root /var/www/certbot; }
    location / { return 301 https://\$host\$request_uri; }
}
EOF
ln -sf /etc/nginx/sites-available/groupgame-test /etc/nginx/sites-enabled/groupgame-test
nginx -t
systemctl reload nginx

if [ ! -f "/etc/letsencrypt/live/${DOMAIN}/fullchain.pem" ]; then
  log "Выпускаю сертификат Let's Encrypt"
  certbot certonly --webroot -w /var/www/certbot -d "$DOMAIN" \
    --agree-tos -m "$CERTBOT_EMAIL" --no-eff-email --non-interactive \
    || die "certbot не смог выпустить сертификат. Проверьте DNS, порт 80 и firewall Aeza."
fi

cat > /etc/nginx/sites-available/groupgame-test <<EOF
server {
    listen 80;
    listen [::]:80;
    server_name ${DOMAIN};
    location /.well-known/acme-challenge/ { root /var/www/certbot; }
    location / { return 301 https://\$host\$request_uri; }
}

server {
    listen 443 ssl http2;
    listen [::]:443 ssl http2;
    server_name ${DOMAIN};

    ssl_certificate     /etc/letsencrypt/live/${DOMAIN}/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/${DOMAIN}/privkey.pem;
    ssl_protocols TLSv1.2 TLSv1.3;
    add_header Strict-Transport-Security "max-age=31536000; includeSubDomains" always;
    client_max_body_size 10m;

    root ${WEB};
    index index.html;

    location /api/ {
        proxy_pass http://127.0.0.1:${API_PORT}/api/;
        proxy_set_header Host \$host;
        proxy_set_header X-Real-IP \$remote_addr;
        proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto https;
    }

    location /uploads/ {
        proxy_pass http://127.0.0.1:${API_PORT}/uploads/;
        proxy_set_header Host \$host;
    }

    location /health/ {
        proxy_pass http://127.0.0.1:${API_PORT}/health/;
        proxy_set_header Host \$host;
    }

    location / {
        try_files \$uri \$uri/ /index.html;
    }
}
EOF

nginx -t
systemctl reload nginx

install -d -m 755 /etc/letsencrypt/renewal-hooks/deploy
cat >/etc/letsencrypt/renewal-hooks/deploy/reload-nginx.sh <<'EOF'
#!/bin/sh
systemctl reload nginx
EOF
chmod +x /etc/letsencrypt/renewal-hooks/deploy/reload-nginx.sh

# ------------------------------------------------------------------ проверка
log "Проверяю через nginx"
sleep 1
curl -fsS "https://${DOMAIN}/health/ready" >/dev/null || die "health через nginx не работает"
curl -fsS "https://${DOMAIN}/" >/dev/null || die "web через nginx не открывается"

log "Test готов: https://${DOMAIN}"
echo
echo "Тестовый администратор: ${TEST_ADMIN_EMAIL}"
echo "Пароль администратора: /root/groupgame-test-credentials.txt (chmod 600)"
echo
echo "Сервис: systemctl status groupgame-test-api"
echo "Логи:   journalctl -u groupgame-test-api -n 100 --no-pager"
echo "Nginx:  /etc/nginx/sites-available/groupgame-test"
df -h / | tail -n 1
