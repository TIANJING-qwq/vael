#!/usr/bin/env bash
# 构建 macOS .dmg 安装镜像（内含 Vael.app + Applications 快捷方式；未签名，首次需右键→打开）
# 用法: packaging/macos/build-dmg.sh <publish-dir> <arch: arm64|x64> <version> [outdir]
#   <version> 形如 0.11.0（不带 v）
set -euo pipefail

PUB="${1:?usage: build-dmg.sh <publish-dir> <arch> <version> [outdir]}"
ARCH="${2:?arch required}"
VER="${3:?version required}"
OUT="${4:-.}"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

APP="$TMP/stage/Vael.app"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources" "$TMP/AppIcon.iconset"

cp -a "$PUB"/. "$APP/Contents/MacOS"/
chmod +x "$APP/Contents/MacOS/SBtools"

# app.png → AppIcon.icns（16/32/128/256/512 + @2x）
for s in 16 32 128 256 512; do
  sips -z $s $s Assets/app.png --out "$TMP/AppIcon.iconset/icon_${s}x${s}.png" >/dev/null
  sips -z $((s * 2)) $((s * 2)) Assets/app.png --out "$TMP/AppIcon.iconset/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$TMP/AppIcon.iconset" -o "$APP/Contents/Resources/app.icns"

cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>Vael</string>
  <key>CFBundleDisplayName</key><string>Vael</string>
  <key>CFBundleIdentifier</key><string>com.tianjing.vael</string>
  <key>CFBundleVersion</key><string>${VER}</string>
  <key>CFBundleShortVersionString</key><string>${VER}</string>
  <key>CFBundleExecutable</key><string>SBtools</string>
  <key>CFBundleIconFile</key><string>app</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>LSMinimumSystemVersion</key><string>11.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST

# 拖拽安装：Applications 快捷方式
ln -s /Applications "$TMP/stage/Applications"

hdiutil create -volname "Vael" -srcfolder "$TMP/stage" -ov -format UDZO -quiet \
  "$OUT/Vael_osx-${ARCH}_v${VER}.dmg"
echo "built: $OUT/Vael_osx-${ARCH}_v${VER}.dmg"
