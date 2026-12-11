#!/usr/bin/env bash
# Settings and privacy permissions are kept unless explicitly requested otherwise.
set -euo pipefail
APP_PATH='/Applications/EVE-O Preview.app'
SETTINGS_DIR="$HOME/Library/Application Support/EveOPreview.Mac"
PURGE=false
RESET=false
for argument in "$@"; do
  case "$argument" in
    --purge) PURGE=true ;;
    --reset-permissions) RESET=true ;;
    *) echo "Usage: $0 [--purge] [--reset-permissions]" >&2; exit 1 ;;
  esac
done
if pgrep -x EveOPreview.Mac >/dev/null; then
  echo 'Quit EVE-O Preview from its menu-bar menu, then run this command again.' >&2
  exit 1
fi
if $RESET; then tccutil reset All com.eveoplus.eveopreview.mac; fi
rm -rf "$APP_PATH"
if $PURGE; then rm -rf "$SETTINGS_DIR"; fi
echo 'EVE-O Preview removed. Settings and privacy grants are kept unless explicitly requested otherwise.'
