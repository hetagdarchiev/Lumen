#!/usr/bin/env bash
# Xcode 27.2 uses workload set 10.0.405. For Xcode 26.6 use 10.0.401.
set -euo pipefail
cd "$(dirname "$0")"
project=Lumen.iOS/Lumen.iOS.csproj
xcodebuild -version
dotnet --version
case "${1:-simulator}" in
  simulator)
    case "$(uname -m)" in
      arm64) rid=iossimulator-arm64 ;;
      x86_64) rid=iossimulator-x64 ;;
      *) echo "Архитектура Mac не распознана" >&2; exit 1 ;;
    esac
    bash Lumen.iOS/Widget/build.sh "$rid"
    dotnet build "$project" -f net10.0-ios -c Debug -r "$rid" -p:LumenWidget=true
    app="Lumen.iOS/bin/Debug/net10.0-ios/$rid/Lumen.iOS.app"
    plutil -lint "$app/Info.plist" "$app/PlugIns/LumenWidget.appex/Info.plist"
    echo "Готово для симулятора — $app"
    if xcrun simctl list devices booted | grep -q '(Booted)'; then
      xcrun simctl install booted "$app"
      xcrun simctl launch booted app.lumen.personal
    else
      echo "В симуляторе запустите iPhone и повторите команду."
    fi
    ;;
  device)
    : "${BUNDLE_ID:?Укажите BUNDLE_ID вашего профиля}"
    : "${APPLE_CERT:?Укажите APPLE_CERT с названием сертификата}"
    : "${APPLE_PROFILE:?Укажите APPLE_PROFILE с именем или UUID профиля подписи}"
    widget=false
    if [[ -n "${WIDGET_PROFILE:-}" ]]; then
      export WIDGET_PROFILE="$(cd "$(dirname "$WIDGET_PROFILE")" && pwd)/$(basename "$WIDGET_PROFILE")"
      bash Lumen.iOS/Widget/build.sh ios-arm64
      widget=true
    fi
    dotnet publish "$project" -f net10.0-ios -c Release -r ios-arm64 "-p:LumenWidget=$widget" \
      "-p:ApplicationId=$BUNDLE_ID" "-p:CodesignKey=$APPLE_CERT" \
      "-p:CodesignProvision=$APPLE_PROFILE" -p:ArchiveOnBuild=true -p:BuildIpa=true
    dir=Lumen.iOS/bin/Release/net10.0-ios/ios-arm64
    app="$dir/Lumen.iOS.app"
    codesign --verify --deep --strict --verbose=2 "$app"
    printf 'Приложение для iPhone — %s\n' "$app"
    find "$dir" -name '*.ipa' -type f -print
    if [[ -n "${DEVICE_ID:-}" ]]; then
      xcrun devicectl device install app --device "$DEVICE_ID" "$app"
    fi
    ;;
  *)
    echo 'bash build-ios.sh simulator | bash build-ios.sh device' >&2
    exit 2
    ;;
esac
