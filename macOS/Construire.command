#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
if [[ "$(uname -s)" != Darwin ]]; then echo "Ce script doit être lancé sur un Mac."; exit 1; fi
if [[ "$(sw_vers -productVersion | cut -d. -f1)" -lt 14 ]]; then
  echo "Le widget interactif nécessite macOS 14 Sonoma ou supérieur."
  exit 1
fi
# Do not change the system's Xcode selection. Prefer the normal Xcode installation.
if [[ -d /Applications/Xcode.app/Contents/Developer ]]; then
  export DEVELOPER_DIR="/Applications/Xcode.app/Contents/Developer"
fi
if ! xcodebuild -version >/dev/null 2>&1 || ! xcrun --find appintentsmetadataprocessor >/dev/null 2>&1; then
  echo "Xcode complet (15 ou plus récent) est nécessaire, en plus des outils développeur."
  echo "Installe Xcode depuis le Mac App Store, ouvre-le et termine sa configuration."
  echo "Puis relance ce script. Aucun abonnement développeur payant n'est demandé."
  exit 1
fi
OUTPUT="$PWD/Climate Control macOS 1.2.2.dmg"
if [[ -e "$OUTPUT" ]]; then echo "Ce DMG existe déjà. Renomme-le avant de reconstruire."; exit 1; fi
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
ARCH="$(uname -m)"
iconutil -c icns ClimateControl.iconset -o ClimateControl.icns
echo "Compilation de Climate Control et du widget natif macOS..."
LOG="$PWD/Compilation.log"
xcodebuild -project ClimateControl.xcodeproj -scheme ClimateControl -configuration Release \
  -derivedDataPath "$WORK/DerivedData" -destination "platform=macOS,arch=$ARCH" \
  ARCHS="$ARCH" ONLY_ACTIVE_ARCH=YES build 2>&1 | tee "$LOG"
APP="$WORK/DerivedData/Build/Products/Release/Climate Control.app"
EXT="$APP/Contents/PlugIns/ClimateWidget.appex"
test -x "$APP/Contents/MacOS/Climate Control"
test -x "$EXT/Contents/MacOS/ClimateWidget"
codesign --verify --deep --strict "$APP"
codesign --verify --strict "$EXT"
mkdir "$WORK/DMG"
ditto "$APP" "$WORK/DMG/Climate Control.app"
ln -s /Applications "$WORK/DMG/Applications"
hdiutil create -volname "Climate Control 1.2.2" -srcfolder "$WORK/DMG" -format UDZO "$OUTPUT"
echo "DMG créé : $OUTPUT"
open -R "$OUTPUT"
