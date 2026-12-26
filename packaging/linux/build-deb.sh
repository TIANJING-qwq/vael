#!/usr/bin/env bash
# 构建 Linux .deb 安装包（framework-dependent：需要系统已装 .NET 8 Runtime）
# 用法: packaging/linux/build-deb.sh <publish-dir> <version> [outdir]
#   <version> 形如 0.11.0（不带 v）
set -euo pipefail

PUB="${1:?usage: build-deb.sh <publish-dir> <version> [outdir]}"
VER="${2:?version required}"
OUT="${3:-.}"
ROOT="$(mktemp -d)"
trap 'rm -rf "$ROOT"' EXIT

APP="$ROOT/usr/lib/vael"
ICON="$ROOT/usr/share/icons/hicolor/512x512/apps"
mkdir -p "$APP" "$ROOT/usr/bin" "$ROOT/usr/share/applications" "$ICON" "$ROOT/DEBIAN"

cp -a "$PUB"/. "$APP"/
chmod +x "$APP/SBtools" 2>/dev/null || true
# /usr/bin/vael → /usr/lib/vael/SBtools（apphost，framework-dependent）
ln -s ../lib/vael/SBtools "$ROOT/usr/bin/vael"
cp Assets/app.png "$ICON/vael.png"

cat > "$ROOT/usr/share/applications/vael.desktop" <<'DESKTOP'
[Desktop Entry]
Type=Application
Name=Vael
Name[zh_CN]=Vael 系统工具箱
Comment=Multipurpose toolbox · widgets · system utilities
Comment[zh_CN]=多功能系统工具箱 · 小组件 · 系统工具
Exec=/usr/lib/vael/SBtools
Icon=vael
Terminal=false
Categories=Utility;
StartupWMClass=Vael
DESKTOP

cat > "$ROOT/DEBIAN/control" <<EOF
Package: vael
Version: ${VER}
Section: utils
Priority: optional
Architecture: amd64
Maintainer: TIANJING <https://github.com/TIANJING-qwq/vael>
Installed-Size: $(du -sk "$APP" | cut -f1)
Depends: dotnet-runtime-8.0, libx11-6, libice6, libsm6, libfontconfig1
Description: Vael toolbox (Linux preview)
 A desktop toolbox: widgets, system utilities, plugins, auto-update.
EOF

dpkg-deb --root-owner-group --build "$ROOT" "$OUT/Vael_linux-x64_v${VER}.deb"
echo "built: $OUT/Vael_linux-x64_v${VER}.deb"
