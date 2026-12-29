#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
TARGET="${1:-all}"

package_one() {
    local PLUGIN_NAME="$1"
    local PLUGIN_ROOT="$REPO_ROOT/$PLUGIN_NAME"
    local BUILD_YAML="$PLUGIN_ROOT/build.yaml"
    local PROJECT_FILE="$PLUGIN_ROOT/Jellyfin.Plugin.${PLUGIN_NAME}/Jellyfin.Plugin.${PLUGIN_NAME}.csproj"

    if [[ ! -f "$BUILD_YAML" || ! -f "$PROJECT_FILE" ]]; then
        echo "Error: Unknown plugin '$PLUGIN_NAME' (expected $BUILD_YAML and $PROJECT_FILE)." >&2
        exit 1
    fi

    local VERSION
    VERSION="$(python3 "$REPO_ROOT/scripts/update-manifest.py" read-field --build-yaml "$BUILD_YAML" --field version)"
    local FRAMEWORK
    FRAMEWORK="$(python3 "$REPO_ROOT/scripts/update-manifest.py" read-field --build-yaml "$BUILD_YAML" --field framework)"
    local TIMESTAMP
    TIMESTAMP="$(date -u +"%Y-%m-%dT%H:%M:%SZ")"

    local OUT_NAME="${PLUGIN_NAME}_${VERSION}"
    local DIST_DIR="$REPO_ROOT/dist"
    local PLUGIN_DIR="$DIST_DIR/$OUT_NAME"
    local ZIP_FILE="$DIST_DIR/${OUT_NAME}.zip"

    local EXTRA_BUILD_ARGS=()
    if [[ "${NO_RESTORE:-0}" == "1" ]]; then
        EXTRA_BUILD_ARGS+=(--no-restore -m:1 -p:UseSharedCompilation=false)
    fi

    echo "Building $PLUGIN_NAME ($VERSION) in Release configuration..."
    dotnet build "$PROJECT_FILE" -c Release --nologo \
        -p:Version="$VERSION" \
        -p:AssemblyVersion="$VERSION" \
        -p:FileVersion="$VERSION" \
        ${EXTRA_BUILD_ARGS[@]+"${EXTRA_BUILD_ARGS[@]}"}

    rm -rf "$PLUGIN_DIR" "$ZIP_FILE"
    mkdir -p "$PLUGIN_DIR"

    cp "$PLUGIN_ROOT/Jellyfin.Plugin.${PLUGIN_NAME}/bin/Release/${FRAMEWORK}/Jellyfin.Plugin.${PLUGIN_NAME}.dll" "$PLUGIN_DIR/"
    cp "$REPO_ROOT/LICENSE" "$REPO_ROOT/NOTICE" "$PLUGIN_DIR/"
    if [[ -f "$PLUGIN_ROOT/icon.png" ]]; then
        cp "$PLUGIN_ROOT/icon.png" "$PLUGIN_DIR/"
    fi

    python3 "$REPO_ROOT/scripts/update-manifest.py" write-meta \
        --build-yaml "$BUILD_YAML" \
        --output "$PLUGIN_DIR/meta.json" \
        --version "$VERSION" \
        --timestamp "$TIMESTAMP"

    (cd "$PLUGIN_DIR" && zip -q -r "$ZIP_FILE" .)

    echo ""
    echo "Plugin packaged successfully:"
    echo "  Plugin: $PLUGIN_NAME"
    echo "  Folder: $PLUGIN_DIR"
    echo "  ZIP:    $ZIP_FILE"
    if command -v md5 >/dev/null 2>&1; then
        echo "  MD5:    $(md5 -q "$ZIP_FILE")"
    elif command -v md5sum >/dev/null 2>&1; then
        echo "  MD5:    $(md5sum "$ZIP_FILE" | awk '{print $1}')"
    fi
    echo ""
}

case "$TARGET" in
    all)
        package_one "SchildiConnect"
        package_one "SchildiSocial"
        package_one "SchildiStats"
        package_one "SchildiLibrary"
        ;;
    SchildiConnect|SchildiSocial|SchildiStats|SchildiLibrary)
        package_one "$TARGET"
        ;;
    *)
        echo "Usage: $0 [SchildiConnect|SchildiSocial|SchildiStats|SchildiLibrary|all]" >&2
        exit 1
        ;;
esac
