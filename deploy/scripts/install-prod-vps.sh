#!/usr/bin/env bash
# Первичная установка Production Group Game на VPS (Ubuntu 26.04), рядом с Test.
#
#   sudo bash install-prod-vps.sh mygroupgame.ru [release-tag]
#
# Переменные:
#   PROD_ADMIN_EMAIL     — email первого администратора (по умолчанию admin@mygroupgame.ru)
#   PROD_ADMIN_PASSWORD  — пароль администратора (если пусто — будет сгенерирован)
#   CERTBOT_EMAIL        — email Let's Encrypt (по умолчанию admin@<domain>)
#
# Что делает:
#   1. ставит PostgreSQL/nginx/certbot, создаёт группу groupgame и /opt/groupgame/prod;
#   2. создаёт отдельную роль/базу GroupeGameBase;
#   3. скачивает production ZIP + efbundle из GitHub Release и проверяет SHA;
#   4. генерирует env с отдельными JWT/DB-секретами;
#   5. применяет миграции efbundle, создаёт первого администратора;
#   6. ставит systemd groupgame-prod-api, nginx и TLS для домена и www;
#   7. запускает и проверяет Production API. Demo-панель в Production отключена.
set -Eeuo pipefail

DOMAIN="${1:-mygroupgame.ru}"
TAG_ARG="${2:-}"
DOMAIN="${DOMAIN#http://}"; DOMAIN="${DOMAIN#https://}"; DOMAIN="${DOMAIN%%/*}"
WWW_DOMAIN="www.${DOMAIN}"

APP_USER=groupgame
ROOT=/opt/groupgame
PROD="$ROOT/prod"
API="$PROD/api"
WEB="$PROD/web"
API_PORT=5443
DB_NAME=GroupeGameBase
DB_USER=groupgame_prod
ENV_FILE=/etc/groupgame/prod-api.env
TOKEN_FILE=/etc/groupgame/github-release-token
REPO=urmatgit/GroupGame
CERTBOT_EMAIL="${CERTBOT_EMAIL:-admin@${DOMAIN}}"
PROD_ADMIN_EMAIL="${PROD_ADMIN_EMAIL:-admin@${DOMAIN}}"
PROD_ADMIN_PASSWORD="${PROD_ADMIN_PASSWORD:-}"
SMTP_PROVIDER="${SMTP_PROVIDER:-Dev}"
SMTP_HOST="${SMTP_HOST:-}"
SMTP_PORT="${SMTP_PORT:-587}"
SMTP_USER="${SMTP_USER:-}"
SMTP_PASSWORD="${SMTP_PASSWORD:-}"
SMTP_FROM="${SMTP_FROM:-no-reply@${DOMAIN}}"
SMTP_ENABLE_SSL="${SMTP_ENABLE_SSL:-true}"
WORK="$(mktemp -d /tmp/groupgame-prod-install.XXXXXX)"
trap 'rm -rf "$WORK"' EXIT

log() { printf '\n==> %s\n' "$*"; }
die() { printf '\nERROR: %s\n' "$*" >&2; exit 1; }

[ "$(id -u)" -eq 0 ] || die "запустите от root: sudo bash $0 $DOMAIN"
[[ "$DOMAIN" =~ ^[A-Za-z0-9.-]+$ ]] || die "некорректный домен"
[ -s "$TOKEN_FILE" ] || die "нет токена $TOKEN_FILE (GitHub Contents: Read)"
TOKEN="$(tr -d '\r\n' < "$TOKEN_FILE")"

# ---------------------------------------------------------------- packages
export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y curl wget unzip jq openssl ca-certificates python3 \
  nginx postgresql postgresql-contrib certbot python3-certbot-nginx \
  ufw rsync
apt-get clean
systemctl enable --now postgresql nginx
pg_isready >/dev/null || die "PostgreSQL не запустился"
ufw allow 80/tcp >/dev/null 2>&1 || true
ufw allow 443/tcp >/dev/null 2>&1 || true

# ---------------------------------------------------------------- user/dirs
if ! getent group "$APP_USER" >/dev/null 2>&1; then groupadd --system "$APP_USER"; fi
if ! id "$APP_USER" >/dev/null 2>&1; then
  useradd --system --home "$ROOT" --shell /bin/bash --gid "$APP_USER" "$APP_USER"
else
  usermod -g "$APP_USER" "$APP_USER"
fi
install -d -o "$APP_USER" -g "$APP_USER" -m 750 "$ROOT" "$PROD" "$API" "$API/wwwroot" "$API/.local" "$WEB"
install -d -o root -g "$APP_USER" -m 750 /etc/groupgame

# ---------------------------------------------------------------- DNS
for name in "$DOMAIN" "$WWW_DOMAIN"; do
  getent ahostsv4 "$name" >/dev/null 2>&1 || die "$name не разрешается в DNS"
done

# ---------------------------------------------------------------- PostgreSQL
log "PostgreSQL: роль $DB_USER и база $DB_NAME"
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

# ---------------------------------------------------------------- release
if [ -z "$TAG_ARG" ]; then
  log "Ищу последний Release с Production-артефактом"
  curl -fsSL --max-time 30 -H "Authorization: Bearer $TOKEN" -H 'Accept: application/vnd.github+json' \
    "https://api.github.com/repos/$REPO/releases?per_page=30" -o "$WORK/releases.json"
  TAG="$(jq -r '[.[] | select(any(.assets[]?.name; test("^groupgame-prod-.*\\.zip$")))] | .[0].tag_name // empty' "$WORK/releases.json")"
else
  TAG="$TAG_ARG"
fi
[ -n "$TAG" ] || die "не найден Release с production-артефактом"
log "Production Release: $TAG"
curl -fsSL --max-time 30 -H "Authorization: Bearer $TOKEN" -H 'Accept: application/vnd.github+json' \
  "https://api.github.com/repos/$REPO/releases/tags/$TAG" -o "$WORK/release.json" || die "Release $TAG не найден"

ZIP_NAME="$(jq -r '[.assets[]?.name | select(test("^groupgame-prod-.*\\.zip$"))][0] // empty' "$WORK/release.json")"
SHA_NAME="${ZIP_NAME}.sha256"
ZIP_ID="$(jq -r --arg n "$ZIP_NAME" '.assets[] | select(.name==$n) | .id' "$WORK/release.json" | head -n1)"
SHA_ID="$(jq -r --arg n "$SHA_NAME" '.assets[] | select(.name==$n) | .id' "$WORK/release.json" | head -n1)"
[ -n "$ZIP_ID" ] && [ -n "$SHA_ID" ] || die "в Release нет $ZIP_NAME и $SHA_NAME"
curl -fL --retry 2 --max-time 300 -H "Authorization: Bearer $TOKEN" -H 'Accept: application/octet-stream' \
  -o "$WORK/$ZIP_NAME" "https://api.github.com/repos/$REPO/releases/assets/$ZIP_ID"
curl -fL --retry 2 --max-time 120 -H "Authorization: Bearer $TOKEN" -H 'Accept: application/octet-stream' \
  -o "$WORK/$SHA_NAME" "https://api.github.com/repos/$REPO/releases/assets/$SHA_ID"
sed -i 's/\r$//' "$WORK/$SHA_NAME"
( cd "$WORK" && sha256sum -c "$SHA_NAME" ) || die "SHA256 не совпал"

log "Распаковываю production release"
python3 - "$WORK/$ZIP_NAME" "$PROD" <<'PY'
import os, shutil, sys, zipfile
zip_path, dest = sys.argv[1], sys.argv[2]
with zipfile.ZipFile(zip_path) as archive:
    for info in archive.infolist():
        name = info.filename.replace("\\", "/").lstrip("/")
        if not name or name.endswith("/"):
            continue
        parts = [p for p in name.split("/") if p not in ("", ".")]
        if any(p == ".." for p in parts):
            raise SystemExit(f"unsafe path: {name}")
        target = os.path.join(dest, *parts)
        os.makedirs(os.path.dirname(target), exist_ok=True)
        with archive.open(info) as src, open(target, "wb") as out:
            shutil.copyfileobj(src, out)
PY
[ -f "$API/GroupGame.Api" ] || die "в релизе нет api/GroupGame.Api"
[ -f "$WEB/index.html" ] || die "в релизе нет web/index.html"
[ -f "$PROD/efbundle" ] || die "в релизе нет efbundle"
chmod +x "$API/GroupGame.Api" "$PROD/efbundle"
install -d -o "$APP_USER" -g "$APP_USER" -m 750 "$API/wwwroot" "$API/.local"

# ---------------------------------------------------------------- env
JWT_KEY="$(openssl rand -base64 48 | tr -d '\n')"
BILLING_WEBHOOK_SECRET="$(openssl rand -hex 32)"
if [ -z "$PROD_ADMIN_PASSWORD" ]; then
  PROD_ADMIN_PASSWORD="$(openssl rand -base64 24 | tr -d '\n/+= ')"
fi
cat > "$ENV_FILE" <<EOF
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://127.0.0.1:${API_PORT}
Kestrel__Endpoints__Https__Url=http://127.0.0.1:${API_PORT}
ConnectionStrings__Default='Host=127.0.0.1;Port=5432;Database=${DB_NAME};Username=${DB_USER};Password=${DB_PASS};Application Name=GroupGame.Production'
Jwt__SigningKey=${JWT_KEY}
Billing__WebhookSecret=${BILLING_WEBHOOK_SECRET}
Seed__AdminEmail=${PROD_ADMIN_EMAIL}
Seed__AdminPassword=${PROD_ADMIN_PASSWORD}
Cors__AllowedOrigins__0=https://${DOMAIN}
Cors__AllowedOrigins__1=https://${WWW_DOMAIN}
Https__Port=${API_PORT}
Https__Enforce=false
Payments__Provider=Disabled
Database__AutoMigrate=false
Email__Provider=${SMTP_PROVIDER}
Email__UseDevOutbox=false
Email__From=${SMTP_FROM}
Email__DisplayName=Group Game
Email__Smtp__Host=${SMTP_HOST}
Email__Smtp__Port=${SMTP_PORT}
Email__Smtp__User=${SMTP_USER}
Email__Smtp__Password=${SMTP_PASSWORD}
Email__Smtp__EnableSsl=${SMTP_ENABLE_SSL}
EOF
chown root:"$APP_USER" "$ENV_FILE"; chmod 640 "$ENV_FILE"
printf 'PROD_DB_PASSWORD=%s\nPROD_ADMIN_EMAIL=%s\nPROD_ADMIN_PASSWORD=%s\n' \
  "$DB_PASS" "$PROD_ADMIN_EMAIL" "$PROD_ADMIN_PASSWORD" > /root/groupgame-prod-credentials.txt
chmod 600 /root/groupgame-prod-credentials.txt

# Kestrel HTTP loopback, TLS снаружи nginx.
python3 - "$API" "$API_PORT" <<'PY'
import json, os, sys
api_dir, port = sys.argv[1], sys.argv[2]
for name in ("appsettings.json", "appsettings.Production.json"):
    path = os.path.join(api_dir, name)
    if not os.path.exists(path): continue
    with open(path, encoding="utf-8") as f: data = json.load(f)
    k = data.setdefault("Kestrel", {})
    k.setdefault("Endpoints", {}).setdefault("Https", {})["Url"] = f"http://127.0.0.1:{port}"
    k.pop("Certificates", None)
    data.setdefault("Https", {})["Enforce"] = False
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, indent=2, ensure_ascii=False); f.write("\n")
PY

chown -R "$APP_USER:$APP_USER" "$API"
chown -R "$APP_USER:www-data" "$WEB"
chmod 755 "$ROOT" "$PROD"; chmod -R g+rX "$WEB"
install -d -o "$APP_USER" -g "$APP_USER" -m 775 "$API/wwwroot/uploads"
chown -R "$APP_USER:$APP_USER" "$API/wwwroot"; chmod -R u+rwX,g+rwX "$API/wwwroot"

# ---------------------------------------------------------------- migrations + seed
log "Применяю efbundle"
(
  set -a; . "$ENV_FILE"; set +a
  cd "$PROD"
  ./efbundle || exit 1
) || die "efbundle завершился с ошибкой"

log "Ставлю systemd"
install -m 644 "$PROD/deploy/systemd/groupgame-prod-api.service" /etc/systemd/system/groupgame-prod-api.service
systemctl daemon-reload
systemctl enable groupgame-prod-api >/dev/null
# Первый запуск разрешает seed справочников и администратора.
sed -i 's/^Database__AutoMigrate=false$/Database__AutoMigrate=true/' "$ENV_FILE"
systemctl restart groupgame-prod-api
HEALTH_OK=0
for _ in $(seq 1 40); do
  if curl -fsS --max-time 3 "http://127.0.0.1:${API_PORT}/health/ready" >/dev/null 2>&1; then HEALTH_OK=1; break; fi
  sleep 2
done
[ "$HEALTH_OK" -eq 1 ] || { systemctl --no-pager --lines=80 status groupgame-prod-api >&2 || true; die "Production API не поднялся (seed)"; }
sed -i 's/^Database__AutoMigrate=true$/Database__AutoMigrate=false/' "$ENV_FILE"
systemctl restart groupgame-prod-api
sleep 2
curl -fsS "http://127.0.0.1:${API_PORT}/health/ready" >/dev/null || die "Production API не поднялся после seed"

# ---------------------------------------------------------------- nginx/TLS
log "Настраиваю nginx и TLS для $DOMAIN, $WWW_DOMAIN"
install -d -m 755 /var/www/certbot
cat > /etc/nginx/sites-available/groupgame-prod <<EOF
server {
    listen 80;
    listen [::]:80;
    server_name ${DOMAIN} ${WWW_DOMAIN};
    location /.well-known/acme-challenge/ { root /var/www/certbot; }
    location / { return 301 https://\$host\$request_uri; }
}
EOF
ln -sf /etc/nginx/sites-available/groupgame-prod /etc/nginx/sites-enabled/groupgame-prod
nginx -t
systemctl reload nginx

if [ ! -f "/etc/letsencrypt/live/${DOMAIN}/fullchain.pem" ]; then
  certbot certonly --webroot -w /var/www/certbot \
    --cert-name "$DOMAIN" -d "$DOMAIN" -d "$WWW_DOMAIN" \
    --agree-tos -m "$CERTBOT_EMAIL" --no-eff-email --non-interactive \
    || die "certbot не выпустил сертификат. Проверьте DNS/порт 80/firewall."
else
  certbot certonly --webroot -w /var/www/certbot \
    --cert-name "$DOMAIN" -d "$DOMAIN" -d "$WWW_DOMAIN" --expand \
    --agree-tos -m "$CERTBOT_EMAIL" --no-eff-email --non-interactive \
    || log "Сертификат уже существует, расширение не потребовалось"
fi

cat > /etc/nginx/sites-available/groupgame-prod <<EOF
server {
    listen 80;
    listen [::]:80;
    server_name ${DOMAIN} ${WWW_DOMAIN};
    location /.well-known/acme-challenge/ { root /var/www/certbot; }
    location / { return 301 https://\$host\$request_uri; }
}

server {
    listen 443 ssl http2;
    listen [::]:443 ssl http2;
    server_name ${DOMAIN} ${WWW_DOMAIN};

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
        proxy_set_header Authorization \$http_authorization;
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
nginx -t && systemctl reload nginx
install -d -m 755 /etc/letsencrypt/renewal-hooks/deploy
printf '#!/bin/sh\nsystemctl reload nginx\n' > /etc/letsencrypt/renewal-hooks/deploy/reload-nginx.sh
chmod +x /etc/letsencrypt/renewal-hooks/deploy/reload-nginx.sh

# ---------------------------------------------------------------- smoke
log "Проверяю Production"
sleep 1
curl -fsS "https://${DOMAIN}/health/ready" >/dev/null || die "health через nginx не работает (проверьте DNS/TLS)"
curl -fsS "https://${DOMAIN}/" >/dev/null || die "web через nginx не открывается"
curl -fsS "https://${DOMAIN}/api/system/info" | jq . || true

echo
echo "Production готов: https://${DOMAIN}"
echo "Администратор:   ${PROD_ADMIN_EMAIL}"
echo "Пароль:          сохранён в /root/groupgame-prod-credentials.txt"
if [ -z "$SMTP_HOST" ] || [ "$SMTP_PROVIDER" = "Dev" ]; then
  echo "ВНИМАНИЕ: SMTP не настроен — письма подтверждения email не будут доставляться."
  echo "Задайте SMTP_HOST/SMTP_USER/SMTP_PASSWORD/SMTP_FROM и перезапустите установку/сервис."
fi
echo "Сервис:          systemctl status groupgame-prod-api"
echo "Логи:            journalctl -u groupgame-prod-api -n 100 --no-pager"
echo "Обновление:      sudo bash update-prod-from-release.sh"
df -h / | tail -n1
