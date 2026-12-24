#!/usr/bin/env bash
# Builds, notarizes and staples the DMG, then writes a signed Sparkle appcast.
# Publishing stays a separate, deliberate step (printed at the end).
#
#   script/release.sh
#
# Needs: a "Developer ID Application" identity, the notarytool profile
# NOTARY_PROFILE (default wintry-notary) and the Sparkle key in the login
# keychain under the account "wintry" (generate_keys --account wintry).
set -euo pipefail
cd "$(dirname "$0")/.."

VERSION="$(tr -d '[:space:]' < VERSION)"
NOTARY_PROFILE="${NOTARY_PROFILE:-wintry-notary}"
DMG="dist/Wintry-${VERSION}.dmg"
REPO="jx-grxf/wintry"
SPARKLE_BIN=".build/artifacts/sparkle/Sparkle/bin"

git diff --quiet || { echo "error: commit your changes first" >&2; exit 1; }

script/package-dmg.sh

echo "Notarizing ${DMG}…"
xcrun notarytool submit "${DMG}" --keychain-profile "${NOTARY_PROFILE}" --wait
xcrun stapler staple "${DMG}"
xcrun stapler validate "${DMG}"
spctl --assess --type open --context context:primary-signature -v "${DMG}"

SIGNATURE="$("${SPARKLE_BIN}/sign_update" --account wintry "${DMG}")"
BUILD="$(defaults read "$(pwd)/dist/Wintry.app/Contents/Info" CFBundleVersion)"
PUB_DATE="$(LC_ALL=C date -u '+%a, %d %b %Y %H:%M:%S +0000')"

cat > dist/appcast.xml <<XML
<?xml version="1.0" encoding="utf-8"?>
<rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle">
  <channel>
    <title>Wintry</title>
    <item>
      <title>Wintry ${VERSION}</title>
      <pubDate>${PUB_DATE}</pubDate>
      <sparkle:version>${BUILD}</sparkle:version>
      <sparkle:shortVersionString>${VERSION}</sparkle:shortVersionString>
      <sparkle:minimumSystemVersion>14.0</sparkle:minimumSystemVersion>
      <sparkle:releaseNotesLink>https://github.com/${REPO}/releases/tag/v${VERSION}</sparkle:releaseNotesLink>
      <enclosure url="https://github.com/${REPO}/releases/download/v${VERSION}/Wintry-${VERSION}.dmg"
                 type="application/octet-stream" ${SIGNATURE} />
    </item>
  </channel>
</rss>
XML

echo
echo "Ready: ${DMG} (notarized) and dist/appcast.xml"
echo "Publish with (creates the tag, which starts the Windows builds):"
echo "  git push origin main"
echo "  gh release create v${VERSION} ${DMG} dist/appcast.xml --repo ${REPO} --target main --title \"Wintry ${VERSION}\" --notes-file <notes>"
