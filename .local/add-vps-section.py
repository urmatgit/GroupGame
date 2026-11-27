from pathlib import Path

p = Path(r"C:\Git\My\GroupGame\docs\DEPLOYMENT.md")
text = p.read_bytes().decode("utf-8").replace("\r\n", "\n")

anchor = "---\n\n## 2. База данных"
section = r"""---

### 1.1. Рекомендуемые параметры VPS (Ubuntu)

VPS — Linux **Ubuntu 24.04 LTS** (или 22.04 LTS), архитектура **x86_64**. На одном сервере
размещаются: nginx (TLS + статика web), backend API, PostgreSQL. Этого достаточно для старта
(первые сотни–тысячи пользователей, десятки игр/день).

| Конфигурация | vCPU | RAM | Диск | Swap | Когда брать |
|---|---|---|---|---|---|
| **Старт (рекомендуется)** | **2** | **4 ГБ** | **80 ГБ NVMe** | 2 ГБ | Production с вебом, API и БД на одном сервере; ~100–1000 активных пользователей |
| Минимальная (тест/пилот) | 1 | 2 ГБ | 40 ГБ SSD | 1–2 ГБ | Внутренний тест, мало трафика; возможны замедления при сборке/бэкапе |
| Рост | 4 | 8 ГБ | 100–160 ГБ NVMe | 2–4 ГБ | Больше игр/уведомлений, рост БД и файлов; или БД выносится на отдельный сервер |
| Раздельно (масштаб) | API 2/4 ГБ + PostgreSQL 2/4–8 ГБ | — | по данным | — | Когда БД и приложение мешают друг другу / нужен managed PostgreSQL |

Дополнительно:

- **IPv4 — 1 публичный** (IPv6 опционально), достаточная полоса (обычно 100 Мбит/с+).
- **SSH только по ключу**, порт 22; открыты наружу только **22, 80, 443**. API-порт 5443 наружу не
  публикуется — nginx проксирует на `127.0.0.1`.
- **Провайдер:** любой с Ubuntu 24.04 и снапшотами/бэкапами (Hetzner, Timeweb, Selectel, DigitalOcean,
  Yandex Cloud и т.п.). Обязательны снапшоты/резервные копии диска.
- **Диск:** NVMe предпочтителен (PostgreSQL + WAL + логи); 80 ГБ хватает с запасом на ОС, .NET,
  БД и загруженные файлы (`wwwroot/uploads` API) на старте.
- **Swap 2 ГБ** — страховка от OOM при пиковых нагрузках и сборке.
- **Сборка:** backend/web лучше собирать локально/в CI и загружать артефакты (runtime на VPS ≈150 МБ).
  Если собирать на VPS — временно нужен .NET SDK и больше RAM/CPU; Android APK на VPS не собирается.
- **Бэкапы:** ежедневный `pg_dump` (сжатый) + копия `wwwroot/uploads` + снапшот диска; хранить
  вне VPS (S3/другой сервер), проверять восстановление.
- **Мониторинг:** внешний uptime-check `/health/ready`, алерты по диску/RAM/CPU, `journalctl`/логи.

#### Базовая настройка Ubuntu 24.04 (кратко)

```bash
# 1) пользователь и firewall
adduser groupgame && usermod -aG sudo groupgame
ufw allow OpenSSH && ufw allow 'Nginx Full' && ufw enable

# 2) swap 2 ГБ
fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile
echo '/swapfile none swap sw 0 0' >> /etc/fstab

# 3) .NET 10 runtime (framework-dependent публикация)
#    официальные пакеты Microsoft для Ubuntu 24.04
apt-get update && apt-get install -y wget gpg
wget -qO- https://packages.microsoft.com/keys/microsoft.asc | gpg --dearmor > /usr/share/keyrings/microsoft.gpg
echo "deb [arch=amd64 signed-by=/usr/share/keyrings/microsoft.gpg] https://packages.microsoft.com/ubuntu/24.04/prod noble main" \
  > /etc/apt/sources.list.d/microsoft.list
apt-get update && apt-get install -y aspnetcore-runtime-10.0

# 4) PostgreSQL 16 (из репозитория Ubuntu)
apt-get install -y postgresql postgresql-contrib
sudo -u postgres psql -c "CREATE USER groupgame_prod WITH PASSWORD '<сильный пароль>';"
sudo -u postgres psql -c 'CREATE DATABASE "GroupeGameBase" OWNER groupgame_prod;'

# 5) nginx + Let's Encrypt
apt-get install -y nginx certbot python3-certbot-nginx
# конфиги ниже; затем: certbot --nginx -d app.<домен> -d api.<домен>
```

**Схема TLS (рекомендуется):** публичный TLS на nginx (Let's Encrypt), Kestrel слушает HTTPS на
`127.0.0.1:5443` с внутренним сертификатом (или тем же PFX). nginx проксирует API:

```nginx
# api.<домен>
server {
    listen 443 ssl http2;
    server_name api.<домен>;
    ssl_certificate     /etc/letsencrypt/live/api.<домен>/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/api.<домен>/privkey.pem;

    location / {
        proxy_pass https://127.0.0.1:5443;
        proxy_ssl_verify off;            # внутренний Kestrel-сертификат
        proxy_set_header Host $host;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto https;
    }
}
```

Веб-домен `app.<домен>` — статика `artifacts/production/web` c SPA-fallback (см. раздел 4).
`Https:Enforce` при такой схеме можно оставить `true` (Kestrel видит HTTPS через прокси).

"""

if anchor in text and "### 1.1. Рекомендуемые параметры VPS" not in text:
    text = text.replace(anchor, section + anchor, 1)
    print("OK VPS section inserted")
else:
    print("WARN anchor or section exists")

p.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
print("done")
