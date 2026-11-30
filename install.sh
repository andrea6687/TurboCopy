#!/bin/bash
# Compila TurboCopy e la installa in ~/Applications.
set -euo pipefail
cd "$(dirname "$0")"
APP_NAME="TurboCopy"
DEST="$HOME/Applications/$APP_NAME.app"

command -v swift >/dev/null || { echo "Swift non trovato: installa Xcode o i Command Line Tools (xcode-select --install)."; exit 1; }
if pgrep -xq "$APP_NAME"; then echo "$APP_NAME è aperta: chiudila (Cmd-Q) e rilancia. Non ho cambiato nulla."; exit 1; fi

./scripts/build_app.sh

mkdir -p "$HOME/Applications"
if [[ -e "$DEST" ]]; then
  if [[ "$(defaults read "$DEST/Contents/Info" CFBundleIdentifier 2>/dev/null)" != "com.andreasportello.TurboCopy" ]]; then
    echo "$DEST esiste e non è TurboCopy: mi fermo, non ho cambiato nulla."; exit 1
  fi
  rm -rf "$DEST"
fi
cp -R "build/$APP_NAME.app" "$DEST"
echo "Installata: $DEST"
