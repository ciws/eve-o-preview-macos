#!/usr/bin/env bash
# Install the freshly built EVE-O Preview into /Applications and walk through
# the macOS permissions it needs. Run after ./mac/scripts/build-dmg.sh.
#
# macOS doesn't let scripts grant privacy permissions, so the switches in
# System Settings have to be turned on by you. This script opens each pane,
# shows you the app to add, and waits until you're done.
#
# If a code-signing certificate named "EVE-O Preview Dev" (or $SIGN_IDENTITY)
# is in your keychain, the installed app is re-signed with it. macOS then
# recognises each new build as the same app, so --update keeps permissions.
# Without it the app stays ad hoc signed and every build needs re-granting.
#
# Usage:  ./mac/scripts/install.sh            # first install, with permission steps
#         ./mac/scripts/install.sh --update   # replace the installed app, keep permissions
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
BUILT_APP="${DIST_DIR:-$ROOT_DIR/dist}/EVE-O Preview.app"
APP_PATH="/Applications/EVE-O Preview.app"
PROCESS_NAME="EveOPreview.Mac"
SIGN_IDENTITY="${SIGN_IDENTITY:-EVE-O Preview Dev}"

UPDATE=false
[[ "${1:-}" == "--update" ]] && UPDATE=true

wait_enter() { printf '\n>>> %s\n    Press Enter when done... ' "$1"; read -r _; }

quit_app() {
  pkill -x "$PROCESS_NAME" || true
  for _ in {1..10}; do pgrep -x "$PROCESS_NAME" >/dev/null || break; sleep 0.5; done
}

copy_and_sign() {
  echo "== Copying the app to /Applications"
  cp -R "$BUILT_APP" "$APP_PATH"
  xattr -dr com.apple.quarantine "$APP_PATH"
  if security find-identity -p codesigning | grep -qF "\"$SIGN_IDENTITY\""; then
    codesign --force --deep --sign "$SIGN_IDENTITY" "$APP_PATH"
    echo "   signed with \"$SIGN_IDENTITY\" (permissions carry over between builds)"
  else
    echo "   no \"$SIGN_IDENTITY\" certificate: ad hoc signed (re-grant permissions after each build)"
  fi
  codesign --verify --deep --strict "$APP_PATH" && echo "   signature OK"
}

[[ -d "$BUILT_APP" ]] || { echo "!! No build at $BUILT_APP. Run ./mac/scripts/build-dmg.sh first."; exit 1; }

if $UPDATE; then
  [[ -d "$APP_PATH" ]] || { echo "!! EVE-O Preview isn't installed. Run without --update first."; exit 1; }
  echo "== Quitting EVE-O Preview"
  quit_app
  rm -rf "$APP_PATH"
  copy_and_sign
  open "$APP_PATH"
  echo
  echo "Done. If the app says 'No EVE windows found' with EVE running, the previous"
  echo "install had a different signature: re-add it under Screen & System Audio"
  echo "Recording once. Later updates signed with the same certificate keep it."
  exit 0
fi

if pgrep -x "$PROCESS_NAME" >/dev/null || [[ -d "$APP_PATH" ]]; then
  echo "!! EVE-O Preview is still installed or running. Use --update, or run ./mac/scripts/uninstall.sh first."
  exit 1
fi

copy_and_sign

echo "== Permissions"
open "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture"
open -R "$APP_PATH"   # Finder window with the app selected, ready to drag in
wait_enter "Screen & System Audio Recording: click + (or drag the app in from Finder), choose EVE-O Preview, turn it ON."

open "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility"
wait_enter "Device Control and Data Access (Accessibility): click +, choose EVE-O Preview, turn it ON."

echo "== First launch"
echo "   Log in at least one EVE client now if none is running."
wait_enter "EVE client running?"
open "$APP_PATH"
wait_enter "If macOS asks 'EVE-O Preview wants to control System Events', click Allow. (No prompt is fine.)"

echo "== Restarting EVE-O Preview so Screen Recording takes effect"
quit_app
open "$APP_PATH"

open "x-apple.systempreferences:com.apple.preference.security?Privacy_Automation"
echo
echo "Done. Check: Automation shows EVE-O Preview with System Events ON, and the app"
echo "says 'Found N EVE window(s)'. If not, rerun uninstall.sh and install.sh."
