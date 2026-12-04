#!/usr/bin/env bash
# Builds Wintry.app signed with Developer ID and wraps it into a styled DMG.
#
#   script/package-dmg.sh            uses the first "Developer ID Application" identity
#   SIGN_IDENTITY="…" script/package-dmg.sh
#
# Output: dist/Wintry-<version>.dmg
set -euo pipefail
cd "$(dirname "$0")/.."

VERSION="${APP_VERSION:-$(tr -d '[:space:]' < VERSION)}"
if [ -z "${SIGN_IDENTITY:-}" ]; then
  SIGN_IDENTITY="$(security find-identity -v -p codesigning 2>/dev/null \
    | sed -n 's/.*"\(Developer ID Application: [^"]*\)".*/\1/p' | head -1)"
fi
: "${SIGN_IDENTITY:?no Developer ID Application identity found}"
command -v create-dmg >/dev/null || { echo "error: brew install create-dmg" >&2; exit 1; }

export SIGN_IDENTITY OUT_DIR=dist
script/build-app.sh

DMG="dist/Wintry-${VERSION}.dmg"
STAGE="$(mktemp -d)"
trap 'rm -rf "${STAGE}"' EXIT
cp -R dist/Wintry.app "${STAGE}/"
rm -f "${DMG}"

create-dmg \
  --volname "Wintry ${VERSION}" \
  --volicon Resources/AppIcon.icns \
  --background design/dmg/background.tiff \
  --window-pos 200 160 \
  --window-size 660 400 \
  --icon-size 128 \
  --text-size 13 \
  --icon "Wintry.app" 170 190 \
  --hide-extension "Wintry.app" \
  --app-drop-link 490 190 \
  --no-internet-enable \
  "${DMG}" "${STAGE}" >/dev/null

codesign --force --timestamp --sign "${SIGN_IDENTITY}" "${DMG}"
codesign --verify --strict "${DMG}"
echo "Packaged ${DMG}"
