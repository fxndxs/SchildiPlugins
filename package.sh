#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_FILE="$SCRIPT_DIR/Jellyfin.Plugin.SchildiRating/Jellyfin.Plugin.SchildiRating.csproj"
VERSION="1.0.0.0"
OUT_NAME="SchildiRating_${VERSION}"
DIST_DIR="$SCRIPT_DIR/dist"
PLUGIN_DIR="$DIST_DIR/$OUT_NAME"
ZIP_FILE="$DIST_DIR/${OUT_NAME}.zip"

EXTRA_BUILD_ARGS=()
if [[ "${NO_RESTORE:-0}" == "1" ]]; then
    EXTRA_BUILD_ARGS+=(--no-restore -m:1 -p:UseSharedCompilation=false)
fi

echo "Building SchildiRating ($VERSION) in Release configuration..."
dotnet build "$PROJECT_FILE" -c Release --nologo "${EXTRA_BUILD_ARGS[@]}"

rm -rf "$PLUGIN_DIR" "$ZIP_FILE"
mkdir -p "$PLUGIN_DIR"

cp "$SCRIPT_DIR/Jellyfin.Plugin.SchildiRating/bin/Release/net10.0/Jellyfin.Plugin.SchildiRating.dll" "$PLUGIN_DIR/"
cp "$SCRIPT_DIR/meta.json" "$PLUGIN_DIR/"

(cd "$PLUGIN_DIR" && zip -q -r "$ZIP_FILE" .)

echo ""
echo "Plugin packaged successfully:"
echo "  Folder: $PLUGIN_DIR"
echo "  ZIP:    $ZIP_FILE"
if command -v md5 >/dev/null 2>&1; then
    echo "  MD5:    $(md5 -q "$ZIP_FILE")"
elif command -v md5sum >/dev/null 2>&1; then
    echo "  MD5:    $(md5sum "$ZIP_FILE" | awk '{print $1}')"
fi
