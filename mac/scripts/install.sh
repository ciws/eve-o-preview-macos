#!/usr/bin/env bash
# Verify a staged build before replacing an installed copy.
set -euo pipefail
ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
BUILT_APP="${DIST_DIR:-$ROOT_DIR/dist}/EVE-O Preview.app"
APP_PATH='/Applications/EVE-O Preview.app'
UPDATE=false
case "${1:-}" in
  '') ;;
  --update) UPDATE=true ;;
  *) echo "Usage: $0 [--update]" >&2; exit 1 ;;
esac
[[ $# -le 1 ]] || { echo 'Too many arguments.' >&2; exit 1; }
[[ -d "$BUILT_APP" ]] || { echo 'Build first: ./mac/scripts/build-dmg.sh' >&2; exit 1; }
if [[ -e "$APP_PATH" ]] && ! $UPDATE; then
  echo 'Already installed. Use --update to replace it without resetting settings or permissions.' >&2
  exit 1
fi
codesign --verify --deep --strict "$BUILT_APP"
STAGING="$(mktemp -d '/Applications/.eve-o-install.XXXXXX')"
BACKUP="$STAGING/previous.app"
cleanup() {
  if [[ -d "$BACKUP" && ! -e "$APP_PATH" ]]; then mv "$BACKUP" "$APP_PATH"; fi
  rm -rf "$STAGING"
}
trap cleanup EXIT
ditto "$BUILT_APP" "$STAGING/EVE-O Preview.app"
if [[ -n "${SIGN_IDENTITY:-}" ]]; then
  codesign --force --deep --sign "$SIGN_IDENTITY" "$STAGING/EVE-O Preview.app"
fi
codesign --verify --deep --strict "$STAGING/EVE-O Preview.app"
if pgrep -x EveOPreview.Mac >/dev/null; then
  echo 'Quit EVE-O Preview from its menu-bar menu, then run this command again.' >&2
  exit 1
fi
if [[ -d "$APP_PATH" ]]; then mv "$APP_PATH" "$BACKUP"; fi
mv "$STAGING/EVE-O Preview.app" "$APP_PATH"
if ! codesign --verify --deep --strict "$APP_PATH"; then
  rm -rf "$APP_PATH"
  exit 1
fi
echo "Installed: $APP_PATH"
echo 'Settings and privacy grants were not reset. Ad-hoc builds may require permission again.'
echo 'A consistent signing identity helps macOS recognize updates; preserved grants are not guaranteed.'
open "$APP_PATH"
