#!/usr/bin/env bash
# Remove EVE-O Preview from this Mac: quit it, clear its privacy permissions,
# and delete the app from /Applications.
#
# Usage:  ./mac/scripts/uninstall.sh            # keeps your settings and thumbnail positions
#         ./mac/scripts/uninstall.sh --purge    # also deletes ~/Library/Application Support/EveOPreview.Mac
set -euo pipefail

APP_PATH="/Applications/EVE-O Preview.app"
BUNDLE_ID="com.eveoplus.eveopreview.mac"
PROCESS_NAME="EveOPreview.Mac"
SETTINGS_DIR="$HOME/Library/Application Support/EveOPreview.Mac"

PURGE=false
[[ "${1:-}" == "--purge" ]] && PURGE=true

echo "== Quitting EVE-O Preview"
if pgrep -x "$PROCESS_NAME" >/dev/null; then
  pkill -x "$PROCESS_NAME" || true
  for _ in {1..10}; do pgrep -x "$PROCESS_NAME" >/dev/null || break; sleep 0.5; done
  pgrep -x "$PROCESS_NAME" >/dev/null && pkill -9 -x "$PROCESS_NAME" || true
  echo "   quit"
else
  echo "   not running"
fi

echo "== Clearing privacy permissions for $BUNDLE_ID"
# "All" covers Screen Recording, Accessibility (Device Control and Data Access),
# and Automation (System Events), plus anything else granted to this bundle ID.
tccutil reset All "$BUNDLE_ID" || echo "   (tccutil reported an error; check System Settings by hand)"

echo "== Deleting $APP_PATH"
if [[ -d "$APP_PATH" ]]; then
  rm -rf "$APP_PATH"
  echo "   deleted"
else
  echo "   not installed"
fi

if $PURGE; then
  echo "== Deleting settings in $SETTINGS_DIR"
  rm -rf "$SETTINGS_DIR"
else
  echo "== Keeping settings in $SETTINGS_DIR (use --purge to delete)"
fi

echo
echo "Done. If EVE-O Preview still appears in System Settings > Privacy & Security,"
echo "quit System Settings (Cmd-Q) and reopen it; the list refreshes on reopen."
