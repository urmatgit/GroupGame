#!/usr/bin/env bash
# Скачивает ZIP релиза и .sha256 с GitHub Releases по HTTPS.
# Работает и для приватного репозитория: использует GitHub API asset endpoint,
# а не прямой browser_download_url (для private он отдаёт 404).
#
# Использование:
#   sudo bash fetch-release.sh <prod|test> <tag> <version> [dest-dir]
#
# Примеры:
#   sudo bash fetch-release.sh prod v2026.11.30 2026.11.30 /tmp/groupgame-prod
#   GITHUB_TOKEN_FILE=/root/token bash fetch-release.sh test v2026.11.30 2026.11.30 /tmp/groupgame-test
#
# Переменные:
#   GITHUB_REPOSITORY  по умолчанию urmatgit/GroupGame
#   GITHUB_TOKEN_FILE  по умолчанию /etc/groupgame/github-release-token
#
# Требования: curl, jq, sha256sum, unzip (unzip — для следующего шага).
set -euo pipefail

usage() {
  echo "usage: $0 <prod|test> <tag> <version> [dest-dir]" >&2
  exit 2
}

[ "$#" -ge 3 ] || usage
ENV="$1"
TAG="$2"
VERSION="$3"
DEST="${4:-/tmp/groupgame-$ENV-$VERSION}"
REPO="${GITHUB_REPOSITORY:-urmatgit/GroupGame}"
TOKEN_FILE="${GITHUB_TOKEN_FILE:-/etc/groupgame/github-release-token}"

case "$ENV" in prod|test) ;; *) usage ;; esac
[ -n "$TAG" ] || usage
[ -n "$VERSION" ] || usage

for cmd in curl jq sha256sum; do
  command -v "$cmd" >/dev/null 2>&1 || { echo "missing command: $cmd" >&2; exit 1; }
done

TOKEN=""
if [ -s "$TOKEN_FILE" ]; then
  TOKEN="$(tr -d '\r\n' < "$TOKEN_FILE")"
fi

AUTH=()
if [ -n "$TOKEN" ]; then
  AUTH=(-H "Authorization: Bearer $TOKEN")
fi

RELEASE_JSON="$(mktemp)"
trap 'rm -f "$RELEASE_JSON"' EXIT

API="https://api.github.com/repos/$REPO/releases/tags/$TAG"
echo "==> GitHub API: $API"
HTTP_CODE="$(curl -sS -L --max-time 30 -o "$RELEASE_JSON" -w '%{http_code}' \
  -H 'Accept: application/vnd.github+json' "${AUTH[@]}" "$API" || true)"

if [ "$HTTP_CODE" != "200" ]; then
  echo "GitHub API вернул HTTP $HTTP_CODE для релиза $TAG." >&2
  if [ "$HTTP_CODE" = "404" ]; then
    echo "" >&2
    echo "Причины:" >&2
    echo "  1) релиз/тег $TAG ещё не создан или не опубликован (draft);" >&2
    echo "  2) репозиторий $REPO приватный, а токен отсутствует/неверный/без Contents:Read;" >&2
    echo "  3) в URL другой тег." >&2
    echo "" >&2
    echo "Проверьте список релизов и тегов (подставьте свой токен):" >&2
    echo "  curl -sS -H 'Authorization: Bearer <token>' \\" >&2
    echo "    'https://api.github.com/repos/$REPO/releases' | jq -r '.[] | [.tag_name,.draft,(.assets|map(.name)|join(\",\"))] | @tsv'" >&2
    echo "  curl -sS -H 'Authorization: Bearer <token>' \\" >&2
    echo "    'https://api.github.com/repos/$REPO/tags' | jq -r '.[].name'" >&2
  fi
  exit 1
fi

ZIP_NAME="groupgame-$ENV-$VERSION.zip"
SHA_NAME="$ZIP_NAME.sha256"

asset_field() {
  # $1 = имя asset, $2 = поле (id или browser_download_url)
  jq -r --arg name "$1" --arg field "$2" \
    '.assets[] | select(.name == $name) | .[$field] // empty' "$RELEASE_JSON" | head -n1
}

ZIP_ID="$(asset_field "$ZIP_NAME" id)"
SHA_ID="$(asset_field "$SHA_NAME" id)"
ZIP_URL="$(asset_field "$ZIP_NAME" browser_download_url)"
SHA_URL="$(asset_field "$SHA_NAME" browser_download_url)"

if [ -z "$ZIP_ID" ] || [ -z "$SHA_ID" ]; then
  echo "В релизе $TAG нет нужных asset-файлов." >&2
  echo "Ожидались: $ZIP_NAME и $SHA_NAME" >&2
  echo "Фактически в релизе:" >&2
  jq -r '.assets[]?.name // "(assets отсутствуют)"' "$RELEASE_JSON" >&2
  exit 1
fi

mkdir -p "$DEST"
echo "==> скачиваю в $DEST"

download_asset() {
  # $1 = id, $2 = browser_download_url, $3 = имя файла
  local id="$1" browser_url="$2" name="$3"
  if [ -n "$TOKEN" ]; then
    curl -fL --retry 3 --max-time 300 \
      -H "Authorization: Bearer $TOKEN" \
      -H 'Accept: application/octet-stream' \
      -o "$DEST/$name" "https://api.github.com/repos/$REPO/releases/assets/$id"
  else
    curl -fL --retry 3 --max-time 300 -o "$DEST/$name" "$browser_url"
  fi
}

download_asset "$ZIP_ID" "$ZIP_URL" "$ZIP_NAME"
download_asset "$SHA_ID" "$SHA_URL" "$SHA_NAME"

echo "==> проверка SHA256"
( cd "$DEST" && sha256sum -c "$SHA_NAME" )

echo "==> готово: $DEST/$ZIP_NAME"
echo "Дальше:"
echo "  rm -rf \"$DEST/release\""
echo "  unzip -q \"$DEST/$ZIP_NAME\" -d \"$DEST/release\""
echo "  sudo bash \"$DEST/release/deploy/scripts/deploy-release.sh\" $ENV \"$DEST/release\""
