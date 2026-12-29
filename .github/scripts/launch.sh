#!/usr/bin/env bash
# For disposable GitHub runners only. Refuse to touch an existing local journal.
set -euo pipefail
test "${GITHUB_ACTIONS:-}" = true
case "$(uname -s)" in
  Darwin)
    executable=./Lumen.app/Contents/MacOS/Lumen.Desktop
    storage="$HOME/Library/Application Support/Lumen"
    ;;
  Linux)
    executable=./Lumen/Lumen
    export XDG_DATA_HOME="$RUNNER_TEMP/lumen-data"
    storage="$XDG_DATA_HOME/Lumen"
    ;;
  *) exit 2 ;;
esac
test -x "$executable"
for path in "$storage" "$HOME/.local/share/Lumen"; do
  if [[ -e "$path" ]]; then echo "Expected an empty runner profile"; exit 1; fi
done

check_window() {
  if [[ "$RUNNER_OS" == Linux ]]; then
    xwininfo -root -tree | grep -E '("(Lumen|Люмен)"|Lumen\.Desktop).*([4-9][0-9]{2}|1[0-9]{3})x[0-9]+'
  else
    swift - "$1" <<'SWIFT'
import CoreGraphics
import Foundation
let pid = Int(CommandLine.arguments[1])!
let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly,.excludeDesktopElements], kCGNullWindowID) as? [[String:Any]] ?? []
let found = windows.contains { window in
    guard window[kCGWindowOwnerPID as String] as? Int == pid,
          let rect = window[kCGWindowBounds as String] as? [String:NSNumber]
    else { return false }
    return (rect["Width"]?.doubleValue ?? 0) >= 355 && (rect["Height"]?.doubleValue ?? 0) >= 470
}
if !found { exit(1) }
print("Found a native Lumen window")
SWIFT
  fi
}

stop_app() {
  if [[ -n "${pid:-}" ]]; then
    kill -TERM "$pid" 2>/dev/null || true
    wait "$pid" || true
    pid=''
  fi
}
trap stop_app EXIT
for n in 1 2; do
  "$executable" &
  pid=$!
  for _ in {1..40}; do
    kill -0 "$pid"
    if [[ -s "$HOME/.local/share/Lumen/ledger.json" ]]; then storage="$HOME/.local/share/Lumen"; fi
    if [[ -s "$storage/ledger.json" ]]; then break; fi
    sleep 1
  done
  test "$(head -c 4 "$storage/ledger.json")" = LUM2
  test ! -e "$storage/startup.log"
  sleep 3
  check_window "$pid"
  kill -0 "$pid"
  stop_app
  echo "OK launch $n, native window and encrypted sample journal"
done
