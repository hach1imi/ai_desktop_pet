#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
PROJECT_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
BUILD_ONLY=0
OFFLINE=0

for arg in "$@"; do
  case "$arg" in
    --offline) OFFLINE=1 ;;
    --build-only) BUILD_ONLY=1 ;;
    -h|--help)
      echo "Usage: ./mac/build_mac.sh [--offline] [--build-only]"
      echo "  (default)     Build mac/HakimiPet.app (Online edition with local Codex live status)"
      echo "  --offline     Build mac/HakimiPetOffline.app (Pure offline mouse-play edition)"
      echo "  --build-only  Compile .app bundle without launching it"
      exit 0
      ;;
    *)
      echo "[ERROR] Unknown option: $arg (supported: --offline, --build-only)"
      exit 1
      ;;
  esac
done

if [[ "$OFFLINE" -eq 1 ]]; then
  APP_NAME="HakimiPetOffline"
  DISPLAY_NAME="哈基米 · Astra · 千问（离线纯玩版）"
  BUNDLE_ID="local.hakimipet.offline"
else
  APP_NAME="HakimiPet"
  DISPLAY_NAME="哈基米 · Astra · 千问"
  BUNDLE_ID="local.hakimipet.app"
fi

APP_BUNDLE="$SCRIPT_DIR/${APP_NAME}.app"
CONTENTS="$APP_BUNDLE/Contents"
MACOS_DIR="$CONTENTS/MacOS"
RES_DIR="$CONTENTS/Resources"

if ! command -v swiftc >/dev/null 2>&1; then
  echo "[ERROR] 未检测到 swiftc，请先在终端执行: xcode-select --install"
  exit 1
fi

# Close any running instance of the target edition cleanly
pkill -x "$APP_NAME" 2>/dev/null || true
sleep 0.3

rm -rf "$APP_BUNDLE"
mkdir -p "$MACOS_DIR" "$RES_DIR"

ARCH="$(uname -m)"
if [[ "$OFFLINE" -eq 1 ]]; then
  echo "Compiling ${APP_NAME} (macOS Native Swift / AppKit, OFFLINE_MODE, arch=${ARCH})..."
  swiftc -O -swift-version 5 -D OFFLINE_MODE \
    -framework Cocoa \
    -framework QuartzCore \
    "$SCRIPT_DIR/HakimiPetMac.swift" \
    -o "$MACOS_DIR/$APP_NAME"
else
  echo "Compiling ${APP_NAME} (macOS Native Swift / AppKit, Online Codex Edition, arch=${ARCH})..."
  swiftc -O -swift-version 5 \
    -framework Cocoa \
    -framework QuartzCore \
    "$SCRIPT_DIR/HakimiPetMac.swift" \
    -o "$MACOS_DIR/$APP_NAME"
fi

# Bundle only sprites needed on macOS inside .app (skips Windows-only dragon flight sheets & transition frames)
if [[ -d "$PROJECT_ROOT/sprites" ]]; then
  mkdir -p "$RES_DIR/sprites"
  for f in "$PROJECT_ROOT/sprites/"*.png; do
    [[ -f "$f" ]] || continue
    base="$(basename "$f")"
    case "$base" in
      astra_star_*|astra_dragon_*|*_t_*|logo.png) continue ;;
      *) cp "$f" "$RES_DIR/sprites/$base" ;;
    esac
  done
else
  echo "[WARN] 未找到 $PROJECT_ROOT/sprites，请确认 sprites 目录位于项目根目录。"
fi

# Build macOS .icns app icon from sprites/logo.png if sips + iconutil exist
ICON_KEY=""
if [[ -f "$PROJECT_ROOT/sprites/logo.png" ]] && command -v sips >/dev/null 2>&1 && command -v iconutil >/dev/null 2>&1; then
  ICONSET="$SCRIPT_DIR/.AppIcon.iconset"
  rm -rf "$ICONSET"
  mkdir -p "$ICONSET"
  for sz in 16 32 128 256 512; do
    sips -z $sz $sz "$PROJECT_ROOT/sprites/logo.png" --out "$ICONSET/icon_${sz}x${sz}.png" >/dev/null 2>&1 || true
    sz2=$((sz * 2))
    sips -z $sz2 $sz2 "$PROJECT_ROOT/sprites/logo.png" --out "$ICONSET/icon_${sz}x${sz}@2x.png" >/dev/null 2>&1 || true
  done
  if iconutil -c icns "$ICONSET" -o "$RES_DIR/AppIcon.icns" >/dev/null 2>&1; then
    ICON_KEY="<key>CFBundleIconFile</key><string>AppIcon</string>"
  fi
  rm -rf "$ICONSET"
fi

cat > "$CONTENTS/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key>
  <string>${APP_NAME}</string>
  <key>CFBundleDisplayName</key>
  <string>${DISPLAY_NAME}</string>
  <key>CFBundleIdentifier</key>
  <string>${BUNDLE_ID}</string>
  <key>CFBundleVersion</key>
  <string>1.0</string>
  <key>CFBundleShortVersionString</key>
  <string>1.0</string>
  <key>CFBundleExecutable</key>
  <string>${APP_NAME}</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  ${ICON_KEY}
  <key>LSMinimumSystemVersion</key>
  <string>12.0</string>
  <key>LSUIElement</key>
  <true/>
  <key>NSHighResolutionCapable</key>
  <true/>
</dict>
</plist>
PLIST

# Strip any quarantine/Finder xattrs copied from Windows/cloud before ad-hoc signing on Apple Silicon
if command -v xattr >/dev/null 2>&1; then
  xattr -cr "$APP_BUNDLE" 2>/dev/null || true
fi

if command -v codesign >/dev/null 2>&1; then
  codesign --force --deep --sign - "$APP_BUNDLE" >/dev/null 2>&1 || true
fi

echo "[OK] Built $APP_BUNDLE"
if [[ "$BUILD_ONLY" -eq 0 ]]; then
  echo "Starting ${APP_NAME}..."
  open "$APP_BUNDLE"
fi
