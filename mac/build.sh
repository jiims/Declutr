#!/bin/bash
# Makes Declutr.app and a zip of it in mac/dist. Needs Xcode or its command line tools, nothing else.
# build.sh --tour makes a test copy instead, which walks through the app by itself (see README.md).
set -euo pipefail
cd "$(dirname "$0")"
VERSION=$(sed -n 's/.*name = "Declutr", version = "\([^"]*\)".*/\1/p' Sources/Declutr/AppModel.swift)
OUT=dist; FLAGS=(-c release --arch arm64 --arch x86_64)
if [ "${1:-}" = "--tour" ]; then OUT=dist/tour; FLAGS=(-c release --scratch-path .build/tour -Xswiftc -DTOUR); fi
swift build "${FLAGS[@]}" --product Declutr
BIN=$(swift build "${FLAGS[@]}" --show-bin-path)
APP="$OUT/Declutr.app"
rm -rf "$APP"; mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN/Declutr" "$APP/Contents/MacOS/Declutr"
cp ../fonts/HostGrotesk-Medium.ttf ../fonts/HostGrotesk-Bold.ttf ../fonts/OFL.txt ../LICENSE "$APP/Contents/Resources/"

# The icon, from the Windows one
SET=$(mktemp -d)/Declutr.iconset; mkdir -p "$SET"
for s in 16 32 128 256; do sips -s format png -z $s $s ../declutr.ico --out "$SET/icon_${s}x${s}.png" >/dev/null; done
cp "$SET/icon_32x32.png" "$SET/icon_16x16@2x.png"; cp "$SET/icon_256x256.png" "$SET/icon_128x128@2x.png"; sips -s format png -z 64 64 ../declutr.ico --out "$SET/icon_32x32@2x.png" >/dev/null
iconutil -c icns "$SET" -o "$APP/Contents/Resources/Declutr.icns"; rm -rf "$(dirname "$SET")"

WHY="Declutr shows the photos, videos and documents in the folder you choose. They never leave your Mac."
cat > "$APP/Contents/Info.plist" <<P
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Declutr</string><key>CFBundleDisplayName</key><string>Declutr</string>
<key>CFBundleIdentifier</key><string>io.github.jiims.declutr</string><key>CFBundleExecutable</key><string>Declutr</string>
<key>CFBundlePackageType</key><string>APPL</string><key>CFBundleIconFile</key><string>Declutr</string>
<key>CFBundleShortVersionString</key><string>$VERSION</string><key>CFBundleVersion</key><string>$VERSION</string>
<key>LSMinimumSystemVersion</key><string>14.0</string><key>LSApplicationCategoryType</key><string>public.app-category.utilities</string>
<key>NSHighResolutionCapable</key><true/><key>NSHumanReadableCopyright</key><string>MIT licence. Font: Host Grotesk, SIL Open Font License.</string>
<key>NSDesktopFolderUsageDescription</key><string>$WHY</string><key>NSDocumentsFolderUsageDescription</key><string>$WHY</string>
<key>NSDownloadsFolderUsageDescription</key><string>$WHY</string><key>NSRemovableVolumesUsageDescription</key><string>$WHY</string>
<key>NSNetworkVolumesUsageDescription</key><string>$WHY</string>
</dict></plist>
P
codesign --force --sign - "$APP"
codesign --verify --strict "$APP"
if [ "$OUT" = dist ]; then
  lipo -archs "$APP/Contents/MacOS/Declutr"
  rm -f dist/Declutr-mac.zip; ditto -c -k --keepParent "$APP" dist/Declutr-mac.zip; echo "Made mac/dist/Declutr.app and mac/dist/Declutr-mac.zip, version $VERSION"
fi
