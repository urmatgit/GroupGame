#!/usr/bin/env bash
# Раскладывает уже скачанный и распакованный HTTPS-релиз в каталоги VPS.
#
# Использование (на VPS, root/sudo):
#   sudo bash deploy-release.sh <prod|test> <каталог-релиза> [--no-start]
#
# Ожидаемая структура каталога релиза:
#   api/GroupGame.Api, api/appsettings*.json, ...
#   web/index.html, web/assets/...
#   efbundle (для prod, необязательно)
#   deploy/... (шаблоны; используются при первичной установке)
#
# Важно: секреты (env/PFX) НЕ входят в релиз; они уже лежат в /etc/groupgame.
set -euo pipefail

usage() {
  echo "usage: $0 <prod|test> <release-dir> [--no-start]" >&2
  exit 2
}

[ "$#" -ge 2 ] || usage
ENVIRONMENT="$1"
RELEASE_DIR="$2"
shift 2

START=1
for arg in "$@"; do
  case "$arg" in
    --no-start) START=0 ;;
    *) echo "unknown option: $arg" >&2; usage ;;
  esac
done

case "$ENVIRONMENT" in
  prod)
    API_DIR=/opt/groupgame/prod/api
    WEB_DIR=/opt/groupgame/prod/web
    SERVICE=groupgame-prod-api
    HEALTH_URL=https://127.0.0.1:5443/health/ready
    ;;
  test)
    API_DIR=/opt/groupgame/test/api
    WEB_DIR=/opt/groupgame/test/web
    SERVICE=groupgame-test-api
    HEALTH_URL=https://127.0.0.1:5444/health/ready
    ;;
  *) usage ;;
esac

[ "$(id -u)" -eq 0 ] || { echo "run as root (sudo bash $0 ...)" >&2; exit 1; }

[ -f "$RELEASE_DIR/api/GroupGame.Api" ] || { echo "missing $RELEASE_DIR/api/GroupGame.Api" >&2; exit 1; }
[ -f "$RELEASE_DIR/web/index.html" ] || { echo "missing $RELEASE_DIR/web/index.html" >&2; exit 1; }

echo "==> $ENVIRONMENT: stop $SERVICE (if present)"
systemctl stop "$SERVICE" 2>/dev/null || true

install -d -o groupgame -g groupgame -m 750 \
  "$API_DIR" "$API_DIR/wwwroot" "$API_DIR/.local" "$WEB_DIR"

echo "==> rsync API"
# uploads и .local не должны удаляться при обновлении
rsync -a --delete --exclude 'wwwroot/uploads/' "$RELEASE_DIR/api/" "$API_DIR/"

echo "==> rsync web"
rsync -a --delete "$RELEASE_DIR/web/" "$WEB_DIR/"

if [ -f "$RELEASE_DIR/efbundle" ]; then
  echo "==> install efbundle"
  install -m 755 "$RELEASE_DIR/efbundle" "/opt/groupgame/$ENVIRONMENT/efbundle"
fi

chown -R groupgame:groupgame "$API_DIR"
chown -R groupgame:www-data "$WEB_DIR"
chmod -R g+rX "$WEB_DIR"
chmod +x "$API_DIR/GroupGame.Api" 2>/dev/null || true

if [ "$START" -eq 1 ]; then
  echo "==> start $SERVICE"
  systemctl start "$SERVICE"
  systemctl --no-pager --lines=0 status "$SERVICE" || true
  sleep 2
  if command -v curl >/dev/null 2>&1; then
    echo "==> health: $HEALTH_URL"
    HEALTH_OK=0
    for _ in 1 2 3 4 5 6 7 8 9 10; do
      if curl -kfsS --max-time 5 "$HEALTH_URL" >/dev/null; then
        echo "health OK"
        HEALTH_OK=1
        break
      fi
      sleep 2
    done
    if [ "$HEALTH_OK" -ne 1 ]; then
      echo "health FAILED: $HEALTH_URL" >&2
      systemctl --no-pager --lines=40 status "$SERVICE" >&2 || true
      exit 1
    fi
  fi
else
  echo "==> --no-start: сервис не запущен."
fi

if [ "$ENVIRONMENT" = "prod" ]; then
  echo
  echo "Production: миграции и первичный seed выполняются отдельно (см. docs/DEPLOYMENT_NO_SSH_AEZA.md)."
  echo "Перед запуском без --no-start убедитесь, что схема актуальна (efbundle) и выполнен bootstrap."
fi

echo "done."
