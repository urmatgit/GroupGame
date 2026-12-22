# Развёртывание Group Game без SSH из корпоративной сети

Инструкция для **Ubuntu 26.04 LTS на VPS aeza.net**, когда корпоративная политика **запрещает
работу с внешней сетью через SSH** (исходящие SSH/SCP, порт 22 и нестандартные SSH-порты).

Это не обход политики: SSH не используется вообще. Доступ к серверу — через **веб-консоль Aeza**
(HTTPS), доставка артефактов — по **HTTPS** (GitHub Releases / S3-совместимое хранилище).
Test и Production разворачиваются на одном VPS так же, как в
[основной инструкции](DEPLOYMENT_TEST_PROD_AEZA.md), но без SSH-раздела.

> **Не выполняйте** из основной инструкции раздел 1 (SSH на 2222) и все команды `scp/rsync` через
> SSH. Вместо них используйте веб-консоль Aeza и HTTPS-скачивание релиза.

---

## 0. Схема

| | Production | Test |
|---|---|---|
| Режим API | `Production` | `Test` |
| БД | `GroupeGameBase` | `GroupeGameBaseTest` |
| API (loopback) | `127.0.0.1:5443` | `127.0.0.1:5444` |
| Web / API домены | `app.example.com` / `api.example.com` | `test.example.com` / `test-api.example.com` |
| Артефакты | `groupgame-prod-<version>.zip` | `groupgame-test-<version>.zip` |

Наружу открыты **только 80 и 443**. SSH (22/2222), PostgreSQL, 5443/5444 наружу не открываются.
Управление сервером — через консоль Aeza (HTTPS).

---

## 1. Что понадобится

- VPS Aeza с Ubuntu 26.04, IPv4, доступ к **веб-консоли** в панели Aeza.
- Домен и 4 A-записи (см. основную инструкцию, §3.1).
- Аккаунт GitHub (репозиторий `urmatgit/GroupGame`) **или** любое HTTPS-хранилище файлов
  (S3/MinIO/Selectel/Yandex Object Storage) с возможностью скачать файл по HTTPS.
- Windows-машина с Git, .NET SDK 10, Node.js 20+ для сборки (как в основной инструкции).
- `gh` CLI не обязателен: ZIP можно загрузить через веб-интерфейс GitHub → Releases.

---

## 2. Первый вход: консоль Aeza вместо SSH

1. Панель **aeza.net** → ваш сервер → **Консоль / VNC / Web Terminal**.
2. Войдите как `root`.
3. Дальше все команды выполняются в этой консоли. Копируйте блоки целиком; если консоль не
   поддерживает вставку — выполняйте построчно.
4. SSH-сервер не настраиваем и порт 22/2222 не открываем.

Если консоль Aeza отключается во время долгой установки — переподключитесь и проверьте,
что установка завершилась (`dpkg --configure -a`).

---

## 3. Базовая настройка через консоль

```bash
apt-get update
apt-get -y upgrade

apt-get install -y \
  curl wget git rsync unzip ca-certificates openssl \
  nginx postgresql postgresql-contrib \
  certbot python3-certbot-nginx jq \
  ufw fail2ban

timedatectl set-timezone UTC

# swap 4 ГБ
if ! swapon --show | grep -q /swapfile; then
  fallocate -l 4G /swapfile
  chmod 600 /swapfile
  mkswap /swapfile
  swapon /swapfile
  echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi

# пользователь и каталоги
adduser --disabled-password --gecos "" groupgame
usermod -aG sudo groupgame

install -d -o groupgame -g groupgame -m 750 \
  /opt/groupgame/prod/api /opt/groupgame/prod/api/wwwroot /opt/groupgame/prod/api/.local \
  /opt/groupgame/prod/web \
  /opt/groupgame/test/api /opt/groupgame/test/api/wwwroot /opt/groupgame/test/api/.local \
  /opt/groupgame/test/web \
  /opt/groupgame/deploy

install -d -o root -g groupgame -m 750 /etc/groupgame

# firewall: только HTTP/HTTPS, SSH наружу не открываем
ufw allow 80/tcp
ufw allow 443/tcp
ufw deny 22/tcp
ufw deny 2222/tcp
ufw --force enable
ufw status verbose
```

> Если провайдер требует отдельный firewall/security group — разрешите в панели Aeza только
> TCP 80 и 443.

Скопируйте шаблоны из репозитория (сервер умеет ходить в GitHub по HTTPS):

```bash
git clone --depth 1 https://github.com/urmatgit/GroupGame.git /opt/groupgame/src
cp -r /opt/groupgame/src/deploy/* /opt/groupgame/deploy/
```

Если репозиторий приватный, используйте read-only токен:

```bash
git clone --depth 1 https://<TOKEN>@github.com/urmatgit/GroupGame.git /opt/groupgame/src
```

Токен не должен попадать в историю shell/логи; после клонирования удалите его из remote:

```bash
git -C /opt/groupgame/src remote set-url origin https://github.com/urmatgit/GroupGame.git
```

---

## 4. PostgreSQL: две БД

```bash
sudo -u postgres psql <<'SQL'
CREATE ROLE groupgame_prod LOGIN PASSWORD 'CHANGE_ME_PROD_DB_PASSWORD';
CREATE ROLE groupgame_test LOGIN PASSWORD 'CHANGE_ME_TEST_DB_PASSWORD';

CREATE DATABASE "GroupeGameBase" OWNER groupgame_prod;
CREATE DATABASE "GroupeGameBaseTest" OWNER groupgame_test;

\c "GroupeGameBase"
CREATE EXTENSION IF NOT EXISTS pgcrypto;

\c "GroupeGameBaseTest"
CREATE EXTENSION IF NOT EXISTS pgcrypto;
SQL

sudo -u postgres psql -c '\l "GroupeGameBase*"'
```

Порт 5432 наружу не открываем. Строки подключения — только в env-файлах на сервере.

---

## 5. DNS и TLS

DNS: четыре A-записи на IP VPS.

Временный ACME-конфиг:

```bash
rm -f /etc/nginx/sites-enabled/default
mkdir -p /var/www/certbot

cat >/etc/nginx/sites-available/groupgame-acme <<'EOF'
server {
    listen 80 default_server;
    listen [::]:80 default_server;
    server_name _;
    location /.well-known/acme-challenge/ { root /var/www/certbot; }
}
EOF

ln -sf /etc/nginx/sites-available/groupgame-acme /etc/nginx/sites-enabled/groupgame-acme
nginx -t && systemctl reload nginx
```

Сертификаты (вместо `admin@example.com` — свой email; вместо `example.com` — свой домен):

```bash
certbot certonly --webroot -w /var/www/certbot \
  -d app.example.com --agree-tos -m admin@example.com --no-eff-email
certbot certonly --webroot -w /var/www/certbot \
  -d api.example.com --agree-tos -m admin@example.com --no-eff-email
certbot certonly --webroot -w /var/www/certbot \
  -d test.example.com --agree-tos -m admin@example.com --no-eff-email
certbot certonly --webroot -w /var/www/certbot \
  -d test-api.example.com --agree-tos -m admin@example.com --no-eff-email

mkdir -p /etc/letsencrypt/renewal-hooks/deploy
cat >/etc/letsencrypt/renewal-hooks/deploy/reload-nginx.sh <<'EOF'
#!/bin/sh
systemctl reload nginx
EOF
chmod +x /etc/letsencrypt/renewal-hooks/deploy/reload-nginx.sh

certbot renew --dry-run
```

---

## 6. Env-файлы, PFX, systemd, nginx

Эти шаги идентичны основной инструкции; выполните их в консоли Aeza:

- env-файлы — [§6.3](DEPLOYMENT_TEST_PROD_AEZA.md#63-env-файлы) основной инструкции;
- внутренний PFX для Kestrel — [§6.4](DEPLOYMENT_TEST_PROD_AEZA.md#64-внутренний-pfx-для-kestrel);
- systemd — [§6.5](DEPLOYMENT_TEST_PROD_AEZA.md#65-systemd);
- nginx — [§7](DEPLOYMENT_TEST_PROD_AEZA.md#7-nginx-два-контура).

Коротко:

```bash
install -o root -g groupgame -m 640 \
  /opt/groupgame/deploy/groupgame-prod-api.env.example /etc/groupgame/prod-api.env
install -o root -g groupgame -m 640 \
  /opt/groupgame/deploy/groupgame-test-api.env.example /etc/groupgame/test-api.env

nano /etc/groupgame/prod-api.env
nano /etc/groupgame/test-api.env
```

Замените пароли БД, JWT-секреты, пароли PFX, CORS-домены, seed-админа. Проверьте:

```bash
grep -E 'ASPNETCORE_ENVIRONMENT|ConnectionStrings__Default|Payments__Provider|ASPNETCORE_URLS' \
  /etc/groupgame/prod-api.env /etc/groupgame/test-api.env
```

PFX:

```bash
cd /etc/groupgame

openssl req -x509 -nodes -newkey rsa:2048 -days 3650 \
  -subj "/CN=127.0.0.1" -keyout prod-api.key -out prod-api.crt
openssl pkcs12 -export -out prod-api.pfx -inkey prod-api.key -in prod-api.crt \
  -passout pass:'CHANGE_ME_PROD_PFX_PASSWORD'

openssl req -x509 -nodes -newkey rsa:2048 -days 3650 \
  -subj "/CN=127.0.0.1" -keyout test-api.key -out test-api.crt
openssl pkcs12 -export -out test-api.pfx -inkey test-api.key -in test-api.crt \
  -passout pass:'CHANGE_ME_TEST_PFX_PASSWORD'

chown root:groupgame prod-api.pfx test-api.pfx
chmod 640 prod-api.pfx test-api.pfx
```

systemd:

```bash
cp /opt/groupgame/deploy/systemd/groupgame-prod-api.service /etc/systemd/system/
cp /opt/groupgame/deploy/systemd/groupgame-test-api.service /etc/systemd/system/
systemctl daemon-reload
systemctl enable groupgame-prod-api groupgame-test-api
```

nginx — скопируйте шаблоны и замените `example.com` на домен:

```bash
cp /opt/groupgame/deploy/nginx/groupgame-prod.conf /etc/nginx/sites-available/groupgame-prod
cp /opt/groupgame/deploy/nginx/groupgame-test.conf /etc/nginx/sites-available/groupgame-test
sed -i 's/example\.com/yourdomain.tld/g' /etc/nginx/sites-available/groupgame-prod
sed -i 's/example\.com/yourdomain.tld/g' /etc/nginx/sites-available/groupgame-test

ln -sf /etc/nginx/sites-available/groupgame-prod /etc/nginx/sites-enabled/groupgame-prod
ln -sf /etc/nginx/sites-available/groupgame-test /etc/nginx/sites-enabled/groupgame-test
nginx -t && systemctl reload nginx
```

Web-каталоги будут созданы деплоем; API пока не запускайте (Production — сначала миграции и
bootstrap, Test — можно после деплоя).

---

## 7. Сборка релиза на Windows (без SSH)

API и web собираются на Windows, как в основной инструкции:

```powershell
# Production
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish-production.ps1 `
  -ApiBaseUrl https://api.example.com -OutputDir artifacts\prod -ReadyToRun -ForceStopApi

# Test
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish-production.ps1 `
  -ApiBaseUrl https://test-api.example.com -OutputDir artifacts\test -ReadyToRun -ForceStopApi

# миграции Production (bundle для Linux)
dotnet ef migrations bundle `
  -p src\GroupGame.Infrastructure -s src\GroupGame.Api `
  --configuration Release -r linux-x64 --self-contained -o artifacts\prod\efbundle
```

Упакуйте релиз:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package-release.ps1 `
  -Environment prod -Version 2026.11.30

powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package-release.ps1 `
  -Environment test -Version 2026.11.30
```

Результат:

```text
artifacts\releases\groupgame-prod-2026.11.30.zip
artifacts\releases\groupgame-prod-2026.11.30.zip.sha256
artifacts\releases\groupgame-test-2026.11.30.zip
artifacts\releases\groupgame-test-2026.11.30.zip.sha256
```

Содержимое ZIP: `api/`, `web/`, `efbundle` (prod), `deploy/` (шаблоны и
`deploy-release.sh`), `VERSION`. Секретов внутри нет.

---

## 8. Публикация ZIP по HTTPS

### Вариант A — GitHub Releases (рекомендуется)

Через веб-интерфейс:

1. GitHub → репозиторий → **Releases** → **Draft a new release**.
2. Tag, например `v2026.11.30`.
3. Прикрепите ZIP и `.sha256` для prod и/или test.
4. Publish release.

Если есть `gh` CLI на разрешённой машине:

```powershell
gh release create v2026.11.30 `
  artifacts\releases\groupgame-prod-2026.11.30.zip `
  artifacts\releases\groupgame-prod-2026.11.30.zip.sha256 `
  --repo urmatgit/GroupGame --title "Group Game 2026.11.30"
```

Для приватного репозитория серверу нужен **read-only** token GitHub (`contents:read`) для скачивания
release asset. Сохраните его на VPS в root-only файл:

```bash
install -d -m 700 /etc/groupgame
install -m 600 /dev/null /etc/groupgame/github-release-token
nano /etc/groupgame/github-release-token
chmod 600 /etc/groupgame/github-release-token
```

Токен не попадает в релиз и не хранится в git. Для публичного репозитория можно скачивать без
токена.

### Вариант B — S3-совместимое хранилище

Загрузите ZIP и `.sha256` в S3/MinIO/Selectel/Yandex Object Storage и получите HTTPS-ссылку
(лучше presigned URL с коротким сроком). Далее команды скачивания такие же, только URL другой.

---

## 9. Скачивание и деплой через консоль Aeza

### 9.1. Если репозиторий приватный — не используйте direct download URL

Для приватного репозитория ссылка вида

```text
https://github.com/<owner>/<repo>/releases/download/<tag>/<asset>.zip
```

без авторизации (или с неверным токеном) отдаёт **404**, а не 401. Это главная причина
ошибки «не получается скачать, 404».

Используйте готовый скрипт, который скачивает asset через GitHub API:

```bash
# скрипт лежит в клоне репозитория на VPS:
# /opt/groupgame/src/deploy/scripts/fetch-release.sh
sudo bash /opt/groupgame/src/deploy/scripts/fetch-release.sh \
  prod v2026.11.30 2026.11.30 /tmp/groupgame-prod-release-files
```

Для Test:

```bash
sudo bash /opt/groupgame/src/deploy/scripts/fetch-release.sh \
  test v2026.11.30 2026.11.30 /tmp/groupgame-test-release-files
```

Скрипт:

- проверяет наличие токена в `/etc/groupgame/github-release-token` (или в `GITHUB_TOKEN_FILE`);
- для private repo скачивает asset через `https://api.github.com/repos/.../releases/assets/<id>`
  с `Accept: application/octet-stream` — без проблем с redirect на objects.githubusercontent.com;
- проверяет, что в релизе есть **ровно** `groupgame-<env>-<version>.zip` и `.sha256`;
- проверяет SHA256.

После скачивания:

```bash
rm -rf /tmp/groupgame-prod-release
unzip -q /tmp/groupgame-prod-release-files/groupgame-prod-2026.11.30.zip \
  -d /tmp/groupgame-prod-release
```

Требуется `jq` (`apt-get install -y jq`).

### 9.2. Если нужен ручной способ (публичный repo / отладка)

```bash
TOKEN=$(cat /etc/groupgame/github-release-token 2>/dev/null || true)
REPO=urmatgit/GroupGame
TAG=v2026.11.30
VERSION=2026.11.30

# 1) проверить доступ к репозиторию
curl -sS -o /dev/null -w 'repo HTTP %{http_code}\n' \
  -H "Authorization: Bearer $TOKEN" \
  "https://api.github.com/repos/$REPO"

# 2) посмотреть релизы и asset-файлы
curl -sS -H "Authorization: Bearer $TOKEN" \
  "https://api.github.com/repos/$REPO/releases" \
  | jq -r '.[] | [.tag_name, .draft, (.assets | map(.name) | join(", "))] | @tsv'

# 3) узнать id asset и скачать через API (private-friendly)
ASSET_ID=$(curl -sS -H "Authorization: Bearer $TOKEN" \
  "https://api.github.com/repos/$REPO/releases/tags/$TAG" \
  | jq -r --arg n "groupgame-prod-$VERSION.zip" '.assets[] | select(.name==$n) | .id')

curl -fL -H "Authorization: Bearer $TOKEN" \
  -H 'Accept: application/octet-stream' \
  -o "/tmp/groupgame-prod-$VERSION.zip" \
  "https://api.github.com/repos/$REPO/releases/assets/$ASSET_ID"
```

### 9.3. Почему ещё бывает 404

| Причина | Как проверить/исправить |
|---|---|
| Релиз не создан | GitHub → Releases → Draft a new release; должен быть **Published**, не Draft |
| Тег отличается | В ссылке `.../download/v2026.11.30/...`, а релиз создан с тегом `2026.11.30`; смотрите `git tag`/Releases |
| Не то имя asset | В релиз загружен `groupgame-prod.zip`, а запрашивается `groupgame-prod-2026.11.30.zip` |
| Репозиторий приватный, токена нет | `curl` без токена к private asset даёт 404; создайте read-only token (`Contents: Read`) |
| Токен без прав | Classic PAT: scope `repo`; fine-grained: `Contents: Read` на репозиторий |
| Релиз в Draft | Draft assets не отдаются по download URL; нажмите Publish |
| GitHub Release не создан после package | `artifacts\releases\groupgame-prod-2026.11.30.zip` есть локально, но не загружен |

Быстрая диагностика для **приватного** репозитория:

```bash
TOKEN=$(cat /etc/groupgame/github-release-token)
curl -sS -o /dev/null -w 'repo=%{http_code}\n' \
  -H "Authorization: Bearer $TOKEN" \
  https://api.github.com/repos/urmatgit/GroupGame

curl -sS -H "Authorization: Bearer $TOKEN" \
  https://api.github.com/repos/urmatgit/GroupGame/releases \
  | jq -r '.[] | [.tag_name, .draft, (.assets | map(.name) | join(", "))] | @tsv'
```

- `repo=404` → токен неверный/просрочен/без доступа к репозиторию (для private GitHub скрывает
  существование репозитория).
- `repo=200`, но релиза нет в списке → создайте/опубликуйте Release.
- Релиз есть, но asset-имя другое → переименуйте asset при загрузке или используйте фактическое имя.
- Релиз — `draft: true` → опубликуйте.

### 9.4. Первичная установка и обновление



#### Первичная установка

Production:

```bash
# 1. Разложить файлы, НЕ запуская сервис
sudo bash /tmp/groupgame-prod-release/deploy/scripts/deploy-release.sh \
  prod /tmp/groupgame-prod-release --no-start

# 2. Применить миграции (efbundle уже в релизе)
sudo -u groupgame env \
  ASPNETCORE_ENVIRONMENT=Production \
  ConnectionStrings__Default='Host=127.0.0.1;Port=5432;Database=GroupeGameBase;Username=groupgame_prod;Password=CHANGE_ME_PROD_DB_PASSWORD;Application Name=GroupGame.Production' \
  /opt/groupgame/prod/efbundle

# 3. Однократный bootstrap справочников/админа:
#    временно Database__AutoMigrate=true, start, затем вернуть false и restart
#    (см. §8.3 основной инструкции)

# 4. Запуск
systemctl start groupgame-prod-api
systemctl status groupgame-prod-api --no-pager
```

Test (миграции и demo seed выполняются автоматически):

```bash
sudo bash /tmp/groupgame-test-release/deploy/scripts/deploy-release.sh \
  test /tmp/groupgame-test-release

systemctl status groupgame-test-api --no-pager
curl -k https://127.0.0.1:5444/health/ready
```

#### Обновление

```bash
# скачать новый релиз по HTTPS (как выше), проверить SHA256, распаковать
sudo bash /tmp/groupgame-prod-release/deploy/scripts/deploy-release.sh \
  prod /tmp/groupgame-prod-release
```

Скрипт сохраняет `wwwroot/uploads/`, делает бэкап? Нет — **бэкап БД и uploads делайте до
обновления** (см. основную инструкцию §10). Для Production миграции применяйте до запуска новой
версии.

---

## 9.5. Самый простой путь: один скрипт, без сборки на VPS

Для VPS с небольшим диском (10 ГБ) используйте **готовый Test-релиз**: скрипт ничего не собирает,
а скачивает `groupgame-test-<version>.zip` через GitHub API, проверяет SHA256, распаковывает,
настраивает PostgreSQL/systemd/nginx/TLS и запускает.

Предварительно: A-запись домена указывает на IP VPS; в панели Aeza открыты 80/443; в
`/etc/groupgame/github-release-token` лежит GitHub-токен с **Contents: Read**.

В консоли Aeza:

```bash
TOKEN=$(cat /etc/groupgame/github-release-token)

curl -fsSL -H "Authorization: Bearer $TOKEN" \
  -H 'Accept: application/vnd.github.raw' \
  "https://api.github.com/repos/urmatgit/GroupGame/contents/deploy/scripts/install-test-vps.sh?ref=master" \
  -o /tmp/install-test-vps.sh

sudo bash /tmp/install-test-vps.sh test.mygroupgame.ru v2026.11.30 2026.11.30
```

Скрипт скачивает только ~65 МБ ZIP и распаковывает `api/`, `web/`, `deploy/`; .NET SDK, Node.js
и компиляция не нужны. После запуска Test будет доступен по `https://test.mygroupgame.ru`,
пароль тестового администратора — в `/root/groupgame-test-credentials.txt` (chmod 600);
`/api/system/info` пароли больше не отдаёт.

## 9.6. Обновление Test из GitHub Release без SSH

Обновить только Test (web/API), не трогая БД, nginx и env:

```bash
TOKEN=$(cat /etc/groupgame/github-release-token)
REPO=urmatgit/GroupGame

ASSET_ID=$(curl -sS -H "Authorization: Bearer $TOKEN" \
  "https://api.github.com/repos/$REPO/releases/latest" \
  | jq -r '.assets[] | select(.name=="update-test-from-release.sh") | .id')

curl -fL -H "Authorization: Bearer $TOKEN" \
  -H 'Accept: application/octet-stream' \
  -o /tmp/update-test-from-release.sh \
  "https://api.github.com/repos/$REPO/releases/assets/$ASSET_ID"

sudo bash /tmp/update-test-from-release.sh
```

Скрипт сам находит последний Release, скачивает `groupgame-test-*.zip`, проверяет SHA256,
сохраняет `wwwroot/uploads`, обновляет `/opt/groupgame/test`, чинит Kestrel на HTTP loopback,
запускает `groupgame-test-api`, проверяет health и перезагружает nginx.

Обновить конкретную версию:

```bash
sudo bash /tmp/update-test-from-release.sh v2026.12.01
```

## 10. Проверка

```bash
curl -k https://127.0.0.1:5443/health/ready
curl -k https://127.0.0.1:5444/health/ready

curl -s https://api.example.com/api/system/info
# Production: environment=Production, demoAccessEnabled=false

curl -s https://test-api.example.com/api/system/info
# Test: environment=Test, demoAccessEnabled=false

curl -I https://app.example.com/
curl -I https://test.example.com/
```

Проверьте вход, каталог, создание события, загрузку фото площадки, галерею и участников.

---

## 11. Обновления без SSH: варианты

### Вариант 1 — консоль Aeza + GitHub Release (просто)

Каждый релиз: собрать ZIP на Windows → загрузить в GitHub Release → в консоли Aeza скачать,
проверить checksum, запустить `deploy-release.sh`. Это основной рекомендованный путь.

### Вариант 2 — self-hosted GitHub Actions runner (автоматизация)

Один раз в консоли Aeza:

1. GitHub → репозиторий → Settings → Actions → Runners → New self-hosted runner.
2. Скачать runner по HTTPS, распаковать в `/opt/groupgame/runner`, выполнить `config.sh` с
   одноразовым registration token.
3. Установить как service (`./svc.sh install groupgame && ./svc.sh start`).

Runner подключается **исходящим HTTPS** к GitHub; входящий SSH не нужен. Workflow по тегу
скачивает release asset и запускает `deploy-release.sh`. Это удобно, но требует, чтобы политика
корпоративной сети разрешала GitHub/CI; если нет — используйте вариант 1 или S3.

### Вариант 3 — S3 + консоль

Собрать ZIP → загрузить в S3 → скачать на VPS по presigned HTTPS URL → `deploy-release.sh`.
Никаких SSH, GitHub и токенов на сервере, если ссылка публичная/временная.

---

## 12. Безопасность

- Не включайте SSH и не открывайте 22/2222, если это запрещено политикой.
- Внешний firewall Aeza: только 80/443.
- GitHub token — read-only, root-only (`/etc/groupgame/github-release-token`, режим 600), ротация.
- Release assets не содержат env/PFX/секретов; секреты вводятся в консоли в `/etc/groupgame/*.env`.
- Проверяйте `sha256sum -c` **до** распаковки/запуска.
- Делайте снапшот Aeza и бэкап БД перед обновлением.
- Test-контур с демо-каталогом и `Simulated` оплатой ограничьте по IP/VPN, если он публичный;
  известные демо-пароли при старте ротируются, администратор — из `Seed__*`.

---

## 13. Ограничения и типовые проблемы

| Симптом | Решение |
|---|---|
| Нет вставки в консоль Aeza | Выполняйте команды построчно; длинные скрипты запускайте через `curl`/`git` из HTTPS |
| `curl` к GitHub возвращает 404 | Для приватного репозитория нужен `Authorization: Bearer <token>`; проверьте тег/имя файла |
| `sha256sum -c` не проходит | ZIP скачан не полностью/не тот файл; скачайте заново |
| `unzip` не установлен | `apt-get install -y unzip` |
| `deploy-release.sh`: `missing api/GroupGame.Api` | ZIP собран не из `artifacts/<env>` или перепутаны prod/test |
| Production API 500 после деплоя | Не применён efbundle/не выполнен bootstrap/неверный env |
| Test показывает production-данные | В `test-api.env` указана `GroupeGameBase` вместо `GroupeGameBaseTest` |
| Сертификат не выпускается | DNS не готов, 80 закрыт, неверный webroot |
| Нет доступа к GitHub из корпоративной сети | Используйте S3/MinIO с HTTPS presigned URL или разрешённое корпоративное хранилище |
| Нужно посмотреть логи без SSH | `journalctl -u groupgame-prod-api -n 100 --no-pager` в консоли Aeza |

---

## 14. Чек-лист

- [ ] SSH не используется; 22/2222 закрыты в ufw и firewall Aeza.
- [ ] Открыты 80/443; DNS четырёх доменов указывает на VPS.
- [ ] PostgreSQL: `GroupeGameBase` и `GroupeGameBaseTest` с разными ролями.
- [ ] Env-файлы и PFX лежат в `/etc/groupgame`, права 640/600.
- [ ] Production: efbundle применён, bootstrap выполнен, `AutoMigrate=false`.
- [ ] Test: `AutoMigrate=true`, `Simulated`, demo-данные.
- [ ] Релизы собраны `package-release.ps1`, SHA256 проверен на сервере.
- [ ] `deploy-release.sh` сохраняет `wwwroot/uploads/`.
- [ ] `/health/ready` обоих API — 200; `/api/system/info` показывает правильный environment.
- [ ] Бэкап БД/uploads и снапшот Aeza сделаны.

---

## Связанные файлы

- [Основная инструкция Test + Production](DEPLOYMENT_TEST_PROD_AEZA.md)
- [package-release.ps1](../scripts/package-release.ps1)
- [deploy-release.sh](../deploy/scripts/deploy-release.sh)
- [systemd-шаблоны](../deploy/systemd/)
- [nginx-шаблоны](../deploy/nginx/)
- [env-шаблоны](../deploy/)
