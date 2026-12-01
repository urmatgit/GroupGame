#!/usr/bin/env bash
# Однокомандный запуск Test-контура Group Game на Ubuntu 26.04 в консоли Aeza.
#
#   sudo bash install-test-vps.sh test.mygroupgame.ru
#
# Что делает:
#   1. ставит и запускает PostgreSQL, создаёт GroupeGameBaseTest и роль groupgame_test;
#   2. клонирует репозиторий (токен из /etc/groupgame/github-release-token для private);
#   3. собирает API (linux-x64 self-contained) и web (API base = /api, тот же домен);
#   4. генерирует env/JWT/PFX, ставит systemd-сервис groupgame-test-api;
#   5. выпускает TLS через Let's Encrypt и настраивает nginx на test.mygroupgame.ru;
#   6. запускает и проверяет /health/ready и /api/system/info.
#
# Повторный запуск безопасен: обновит код/артефакты, перезапустит сервис.
# Секреты и пароли генерируются заново; БД не пересоздаётся.
set -Eeuo pipefail

DOMAIN="${1:-test.mygroupgame.ru}"
DOMAIN="${DOMAIN#http://}"
DOMAIN="${DOMAIN#https://}"
DOMAIN="${DOMAIN%%/*}"

APP_USER=groupgame
ROOT=/opt/groupgame
SRC="$ROOT/src"
TEST="$ROOT/test"
API="$TEST/api"
WEB="$TEST/web"
API_PORT=5444
DB_NAME=GroupeGameBaseTest
DB_USER=groupgame_test
ENV_FILE=/etc/groupgame/test-api.env
TOKEN_FILE=/etc/groupgame/github-release-token
REPO=https://github.com/urmatgit/GroupGame.git
CERTBOT_EMAIL="${CERTBOT_EMAIL:-admin@$DOMAIN}"

log()  { printf '\n==> %s\n' "$*"; }
die()  { printf '\nERROR: %s\n' "$*" >&2; exit 1; }

[ "$(id -u)" -eq 0 ] || die "запустите от root: sudo bash $0 $DOMAIN"
[[ "$DOMAIN" =~ ^[A-Za-z0-9.-]+$ ]] || die "некорректный домен: $DOMAIN"

log "Test-контур: домен $DOMAIN, API 127.0.0.1:$API_PORT, БД $DB_NAME"

# ------------------------------------------------------------------ пакеты
export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y \
  curl wget git unzip rsync jq openssl ca-certificates \
  nginx postgresql postgresql-contrib certbot python3-certbot-nginx \
  ufw fail2ban build-essential gnupg

systemctl enable --now postgresql
systemctl enable --now nginx
pg_isready >/dev/null || die "PostgreSQL не запустился"
log "PostgreSQL запущен: $(pg_isready)"

# firewall для ACME/HTTPS (в панели Aeza тоже должны быть открыты 80/443)
ufw allow 80/tcp >/dev/null 2>&1 || true
ufw allow 443/tcp >/dev/null 2>&1 || true

# ------------------------------------------------------------------ пользователь/каталоги
id "$APP_USER" >/dev/null 2>&1 || adduser --system --home "$ROOT" --shell /bin/bash "$APP_USER"
install -d -o "$APP_USER" -g "$APP_USER" -m 750 \
  "$TEST" "$API" "$API/wwwroot" "$API/.local" "$WEB" "$ROOT/deploy"
install -d -o root -g "$APP_USER" -m 750 /etc/groupgame

# ------------------------------------------------------------------ DNS
RESOLVED="$(getent ahostsv4 "$DOMAIN" 2>/dev/null | awk 'NR==1{print $1}')"
[ -n "$RESOLVED" ] || die "$DOMAIN не разрешается в DNS. Создайте A-запись на IP VPS и повторите."
log "DNS: $DOMAIN -> $RESOLVED"
PUBLIC_IP="$(curl -4 -fsS --max-time 10 https://api.ipify.org 2>/dev/null || true)"
if [ -n "$PUBLIC_IP" ] && [ "$RESOLVED" != "$PUBLIC_IP" ]; then
  log "ВНИМАНИЕ: DNS ($RESOLVED) не равен внешнему IP VPS ($PUBLIC_IP). Certbot может не выпустить сертификат."
fi

# ------------------------------------------------------------------ БД
log "PostgreSQL: роль и база"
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

# ------------------------------------------------------------------ исходники
# Не используем git clone: у private repo бывает путаница с токеном в remote URL,
# credential helper и запросом пароля. GitHub API tarball + Bearer token надёжнее.
TOKEN=""
if [ -s "$TOKEN_FILE" ]; then TOKEN="$(tr -d '\r\n' < "$TOKEN_FILE")"; fi

log "Скачиваю исходники в $SRC"
SRC_TAR=/tmp/groupgame-src.tar.gz
rm -f "$SRC_TAR"
if [ -n "$TOKEN" ]; then
  curl -fL --retry 2 --max-time 300 \
    -H "Authorization: Bearer $TOKEN" \
    -H 'Accept: application/vnd.github+json' \
    -o "$SRC_TAR" \
    "https://api.github.com/repos/urmatgit/GroupGame/tarball/master" \
    || die "не удалось скачать исходники. Проверьте токен $TOKEN_FILE (Contents: Read)."
else
  curl -fL --retry 2 --max-time 300 -o "$SRC_TAR" \
    "https://github.com/urmatgit/GroupGame/archive/refs/heads/master.tar.gz" \
    || die "не удалось скачать исходники. Для private repo нужен токен в $TOKEN_FILE."
fi

rm -rf "$SRC"
mkdir -p "$SRC"
tar -xzf "$SRC_TAR" --strip-components=1 -C "$SRC"
rm -f "$SRC_TAR"
[ -f "$SRC/GroupGame.sln" ] || die "в архиве исходников нет GroupGame.sln"

# ------------------------------------------------------------------ .NET SDK 10
if ! command -v dotnet >/dev/null 2>&1 || ! dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then
  log "Устанавливаю .NET SDK 10 в /opt/dotnet"
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
  bash /tmp/dotnet-install.sh --channel 10.0 --install-dir /opt/dotnet --no-path
  ln -sf /opt/dotnet/dotnet /usr/local/bin/dotnet
fi
if [ -x /opt/dotnet/dotnet ]; then
  export DOTNET_ROOT=/opt/dotnet
  export PATH="/opt/dotnet:$PATH"
fi
export DOTNET_CLI_HOME=/tmp/groupgame-dotnet-home
export NUGET_PACKAGES=/tmp/groupgame-nuget
export DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet --list-sdks | grep -q '^10\.' || die ".NET SDK 10 не установлен"

# ------------------------------------------------------------------ Node.js 20+
node_major() { node -p 'process.versions.node.split(".")[0]' 2>/dev/null || echo 0; }
if ! command -v node >/dev/null 2>&1 || [ "$(node_major)" -lt 20 ]; then
  log "Устанавливаю Node.js 22"
  apt-get install -y nodejs npm || true
  if ! command -v node >/dev/null 2>&1 || [ "$(node_major)" -lt 20 ]; then
    curl -fsSL https://deb.nodesource.com/setup_22.x -o /tmp/nodesource_setup.sh
    bash /tmp/nodesource_setup.sh
    apt-get install -y nodejs
  fi
fi
node --version
npm --version

# ------------------------------------------------------------------ сборка
log "Останавливаю старый Test API"
systemctl stop groupgame-test-api 2>/dev/null || true

log "Собираю backend (linux-x64 self-contained)"
dotnet restore "$SRC/GroupGame.sln" --nologo
dotnet publish "$SRC/src/GroupGame.Api/GroupGame.Api.csproj" \
  -c Release -r linux-x64 --self-contained -o "$API" \
  --nologo -p:UseSharedCompilation=false

log "Собираю web с API base=/api (тот же домен)"
pushd "$SRC/apps/admin-web" >/dev/null
npm ci --no-audit --no-fund
rm -rf dist
env -u VITE_API_BASE_URL npm run build
popd >/dev/null
rm -rf "$WEB"
cp -r "$SRC/apps/admin-web/dist" "$WEB"

chown -R "$APP_USER:$APP_USER" "$API"
chown -R "$APP_USER:www-data" "$WEB"
chmod -R g+rX "$WEB"

# ------------------------------------------------------------------ JWT/PFX/env
log "Генерирую JWT/PFX/env"
JWT_KEY="$(openssl rand -base64 48 | tr -d '\n')"
PFX_PASS="$(openssl rand -hex 16)"
cd /etc/groupgame
openssl req -x509 -nodes -newkey rsa:2048 -days 3650 \
  -subj "/CN=127.0.0.1" -keyout test-api.key -out test-api.crt >/dev/null 2>&1
openssl pkcs12 -export -out test-api.pfx \
  -inkey test-api.key -in test-api.crt -passout "pass:$PFX_PASS" >/dev/null 2>&1
chown root:"$APP_USER" test-api.pfx test-api.key test-api.crt
chmod 640 test-api.pfx test-api.key test-api.crt

cat > "$ENV_FILE" <<EOF
ASPNETCORE_ENVIRONMENT=Test
ASPNETCORE_URLS=https://127.0.0.1:${API_PORT}
ConnectionStrings__Default=Host=127.0.0.1;Port=5432;Database=${DB_NAME};Username=${DB_USER};Password=${DB_PASS};Application Name=GroupGame.Test
Jwt__SigningKey=${JWT_KEY}
Cors__AllowedOrigins__0=https://${DOMAIN}
Https__Port=${API_PORT}
Https__Enforce=true
Kestrel__Certificates__Default__Path=/etc/groupgame/test-api.pfx
Kestrel__Certificates__Default__Password=${PFX_PASS}
Payments__Provider=Simulated
Database__AutoMigrate=true
EOF
chown root:"$APP_USER" "$ENV_FILE"
chmod 640 "$ENV_FILE"

# ------------------------------------------------------------------ systemd
log "Ставлю systemd-сервис groupgame-test-api"
install -m 644 "$SRC/deploy/systemd/groupgame-test-api.service" /etc/systemd/system/groupgame-test-api.service
systemctl daemon-reload
systemctl enable groupgame-test-api >/dev/null
systemctl restart groupgame-test-api

log "Жду health Test API"
HEALTH_OK=0
for _ in $(seq 1 30); do
  if curl -kfsS --max-time 3 "https://127.0.0.1:${API_PORT}/health/ready" >/dev/null 2>&1; then
    HEALTH_OK=1; break
  fi
  sleep 2
done
if [ "$HEALTH_OK" -ne 1 ]; then
  systemctl --no-pager --lines=80 status groupgame-test-api >&2 || true
  die "Test API не поднялся. Смотрите journalctl -u groupgame-test-api -n 100 --no-pager"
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
  log "Выпускаю Let's Encrypt сертификат для $DOMAIN"
  certbot certonly --webroot -w /var/www/certbot -d "$DOMAIN" \
    --agree-tos -m "$CERTBOT_EMAIL" --no-eff-email --non-interactive \
    || die "certbot не смог выпустить сертификат. Проверьте DNS/порт 80/firewall Aeza."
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
        proxy_pass https://127.0.0.1:${API_PORT}/api/;
        proxy_ssl_verify off;
        proxy_set_header Host \$host;
        proxy_set_header X-Real-IP \$remote_addr;
        proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto https;
    }

    location /uploads/ {
        proxy_pass https://127.0.0.1:${API_PORT}/uploads/;
        proxy_ssl_verify off;
        proxy_set_header Host \$host;
    }

    location /health/ {
        proxy_pass https://127.0.0.1:${API_PORT}/health/;
        proxy_ssl_verify off;
        proxy_set_header Host \$host;
    }

    location / {
        try_files \$uri \$uri/ /index.html;
    }
}
EOF

nginx -t
systemctl reload nginx

# перезагружать nginx после обновления сертификатов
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
echo "Демо-доступы (из /api/system/info):"
curl -fsS "https://${DOMAIN}/api/system/info" | jq . || true
echo
echo "Сервис: systemctl status groupgame-test-api"
echo "Логи:   journalctl -u groupgame-test-api -n 100 --no-pager"
echo "Nginx:  /etc/nginx/sites-available/groupgame-test"
