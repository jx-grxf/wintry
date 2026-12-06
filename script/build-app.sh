#!/usr/bin/env bash
# Builds a release binary and wraps it into Wintry.app.
#
#   script/build-app.sh                       ad-hoc signed, for local use
#   SIGN_IDENTITY="Developer ID Application: …" script/build-app.sh
set -euo pipefail
cd "$(dirname "$0")/.."

APP_NAME="Wintry"
BUNDLE_ID="me.johannesgrof.wintry"
VERSION="${APP_VERSION:-$(tr -d '[:space:]' < VERSION)}"
BUILD_NUMBER="${BUILD_NUMBER:-$(git rev-list --count HEAD 2>/dev/null || echo 1)}"
# A stable identity keeps the Accessibility grant (Dock lights) across rebuilds;
# an ad-hoc signature changes with every build and macOS forgets the grant.
if [ -z "${SIGN_IDENTITY:-}" ]; then
  SIGN_IDENTITY="$(security find-identity -v -p codesigning 2>/dev/null \
    | sed -n 's/.*"\(Apple Development: [^"]*\)".*/\1/p' | head -1)"
  SIGN_IDENTITY="${SIGN_IDENTITY:--}"
fi
OUT="${OUT_DIR:-build}"

swift build -c release --arch arm64 --arch x86_64
BIN_DIR="$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)"

APP="${OUT}/${APP_NAME}.app"
CONTENTS="${APP}/Contents"
rm -rf "${APP}"
mkdir -p "${CONTENTS}/MacOS" "${CONTENTS}/Resources"
cp "${BIN_DIR}/${APP_NAME}" "${CONTENTS}/MacOS/${APP_NAME}"
# SwiftPM stamps the deployment target as the SDK version. macOS reads that
# stamp and shows an app built "for macOS 14" in the old look, without Liquid
# Glass window chrome, so it gets the SDK the binary was really built with.
SDK_VERSION="$(xcrun --sdk macosx --show-sdk-version)"
for ARCH in arm64 x86_64; do
  xcrun vtool -arch "${ARCH}" -set-build-version macos 14.0 "${SDK_VERSION}" -replace \
    -output "${CONTENTS}/MacOS/${APP_NAME}" "${CONTENTS}/MacOS/${APP_NAME}"
done
cp Resources/AppIcon.icns "${CONTENTS}/Resources/AppIcon.icns"
cp Resources/author.png "${CONTENTS}/Resources/author.png"
# macOS 26 and later read the Liquid Glass icon from Assets.car; earlier
# releases fall back to AppIcon.icns.
if xcrun --find actool >/dev/null 2>&1; then
  ICON_TMP="$(mktemp -d)"
  xcrun actool design/AppIcon.icon --compile "${ICON_TMP}" --platform macosx \
    --minimum-deployment-target 14.0 --app-icon AppIcon \
    --output-partial-info-plist "${ICON_TMP}/partial.plist" >/dev/null
  cp "${ICON_TMP}/Assets.car" "${CONTENTS}/Resources/Assets.car"
  rm -rf "${ICON_TMP}"
fi

# Sparkle ships as a dynamic framework; the binary looks for it next to itself
# when run from .build, so the bundle needs the usual Frameworks rpath.
mkdir -p "${CONTENTS}/Frameworks"
ditto "${BIN_DIR}/Sparkle.framework" "${CONTENTS}/Frameworks/Sparkle.framework"
install_name_tool -add_rpath "@executable_path/../Frameworks" "${CONTENTS}/MacOS/${APP_NAME}" 2>/dev/null || true

# Shortcuts reads App Intents from Metadata.appintents, which Xcode generates
# in a build phase. SwiftPM already writes the compiler's constant values, so
# the same tool runs here.
OBJ="$(dirname "$(find .build/out -path '*Release/Wintry-p.build/Objects-normal/arm64/Wintry-primary.swiftconstvalues' | head -1)")"
INTENTS_TMP="$(mktemp -d)"
echo "${OBJ}/Wintry-primary.swiftconstvalues" > "${INTENTS_TMP}/consts.list"
xcrun appintentsmetadataprocessor \
  --output "${INTENTS_TMP}/out" \
  --toolchain-dir "$(xcode-select -p)/Toolchains/XcodeDefault.xctoolchain" \
  --module-name "${APP_NAME}" \
  --sdk-root "$(xcrun --sdk macosx --show-sdk-path)" \
  --xcode-version "$(xcodebuild -version | sed -n 's/^Build version //p')" \
  --platform-family macOS --deployment-target 14.0 --target-triple arm64-apple-macos14.0 \
  --source-file-list "${OBJ}/${APP_NAME}.SwiftFileList" \
  --swift-const-vals-list "${INTENTS_TMP}/consts.list" \
  --binary-file "${BIN_DIR}/${APP_NAME}" >/dev/null 2>&1
cp -R "${INTENTS_TMP}/out/Metadata.appintents" "${CONTENTS}/Resources/"
rm -rf "${INTENTS_TMP}"

# SwiftPM resource bundles (KeyboardShortcuts' localizations) are looked up in
# Bundle.main.resourceURL first.
for bundle in "${BIN_DIR}"/*.bundle; do
  [ -e "${bundle}" ] && cp -R "${bundle}" "${CONTENTS}/Resources/"
done

cat > "${CONTENTS}/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>Wintry</string>
    <key>CFBundleDisplayName</key><string>Wintry</string>
    <key>CFBundleIdentifier</key><string>${BUNDLE_ID}</string>
    <key>CFBundleExecutable</key><string>${APP_NAME}</string>
    <key>CFBundleIconFile</key><string>AppIcon</string>
    <key>CFBundleIconName</key><string>AppIcon</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>${VERSION}</string>
    <key>CFBundleVersion</key><string>${BUILD_NUMBER}</string>
    <key>LSMinimumSystemVersion</key><string>14.0</string>
    <key>LSUIElement</key><true/>
    <key>LSApplicationCategoryType</key><string>public.app-category.entertainment</string>
    <key>NSHighResolutionCapable</key><true/>
    <key>NSSupportsAutomaticGraphicsSwitching</key><true/>
    <key>NSHumanReadableCopyright</key><string>MIT License</string>
    <key>SUFeedURL</key><string>https://github.com/jx-grxf/wintry/releases/latest/download/appcast.xml</string>
    <key>SUPublicEDKey</key><string>Vl2KzBYUM1KuNMmycu+3OFH4uSCeIRY8jgVGMQpwfv8=</string>
    <key>SUEnableAutomaticChecks</key><true/>
</dict>
</plist>
PLIST

TIMESTAMP="--timestamp=none"
[[ "${SIGN_IDENTITY}" == Developer\ ID* ]] && TIMESTAMP="--timestamp"
# Inside out, as Sparkle documents it; --deep would sign the XPC services
# without their own entitlements.
sign() { codesign --force --options runtime "${TIMESTAMP}" --sign "${SIGN_IDENTITY}" "$@"; }
SPARKLE="${CONTENTS}/Frameworks/Sparkle.framework/Versions/B"
sign "${SPARKLE}/XPCServices/Installer.xpc"
sign --preserve-metadata=entitlements "${SPARKLE}/XPCServices/Downloader.xpc"
sign "${SPARKLE}/Autoupdate"
sign "${SPARKLE}/Updater.app"
sign "${CONTENTS}/Frameworks/Sparkle.framework"
sign "${APP}"
echo "Built ${APP} (${VERSION}, build ${BUILD_NUMBER})"
