#!/usr/bin/env bash
# For disposable GitHub runners only. Refuse to touch an existing local journal.
set -euo pipefail
test "${GITHUB_ACTIONS:-}" = true
case "$(uname -s)" in
  Darwin)
    executable="$PWD/Lumen.app/Contents/MacOS/Lumen.Desktop"
    storage="$HOME/Library/Application Support/Lumen"
    ;;
  Linux)
    executable="$PWD/Lumen/Lumen"
    if [[ "${1:-}" == source ]]; then
      executable="$PWD/Lumen.Desktop/bin/Release/net10.0/Lumen.Desktop"
    fi
    home=$(mktemp -d "$RUNNER_TEMP/profile.XXXXXXXX")
    export HOME="$home"
    # Neither the default data directory nor a custom XDG path exists on first launch.
    if [[ "${2:-}" == default ]]; then
      unset XDG_DATA_HOME
      storage="$HOME/.local/share/Lumen"
    else
      export XDG_DATA_HOME="$HOME/custom data"
      storage="$XDG_DATA_HOME/Lumen"
    fi
    test ! -e "$(dirname "$storage")"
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
key=""
for n in 1 2; do
  # A second launch from a different directory must find the same vault.
  cd "$(mktemp -d "$RUNNER_TEMP/launch.XXXXXXXX")"
  "$executable" &
  pid=$!
  for _ in {1..40}; do
    kill -0 "$pid"
    if [[ -e "$PWD/Lumen" ]]; then echo "Unexpected data in working directory"; exit 1; fi
    if [[ -s "$storage/ledger.json" ]]; then break; fi
    sleep 1
  done
  test -s "$storage/vault.key"
  test "$(head -c 4 "$storage/ledger.json")" = LUM2
  if [[ "$RUNNER_OS" == Linux ]]; then
    test "$(stat -c %a "$storage")" = 700
    test "$(stat -c %a "$storage/ledger.json")" = 600
    test "$(stat -c %a "$storage/vault.key")" = 600
  else
    test "$(stat -f %Lp "$storage")" = 700
  fi
  current=$(shasum -a 256 "$storage/vault.key")
  if [[ "$n" == 1 ]]; then key="$current"; else test "$current" = "$key"; fi
  test ! -e "$storage/startup.log"
  sleep 3
  check_window "$pid"
  kill -0 "$pid"
  stop_app
  echo "OK launch $n, native window, private profile and persistent encrypted sample journal"
done
