#!/usr/bin/env bash
# Build the native Swift extension with the selected Xcode toolchain.
set -euo pipefail
cd "$(dirname "$0")"
rid="$1"
bundle="${BUNDLE_ID:-app.lumen.personal}.widget"
case "$rid" in
  iossimulator-arm64) sdk=iphonesimulator; target=arm64-apple-ios15.0-simulator ;;
  iossimulator-x64) sdk=iphonesimulator; target=x86_64-apple-ios15.0-simulator ;;
  ios-arm64) sdk=iphoneos; target=arm64-apple-ios15.0 ;;
  *) exit 2 ;;
esac
out="build/$rid/LumenWidget.appex"
mkdir -p "$out"
xcrun --sdk "$sdk" swiftc -sdk "$(xcrun --sdk "$sdk" --show-sdk-path)" -target "$target" \
  -application-extension -parse-as-library -O -module-name LumenWidget -emit-executable \
  -Xlinker -rpath -Xlinker '@executable_path/../../Frameworks' -o "$out/LumenWidget" LumenWidget.swift
cat >"$out/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleDevelopmentRegion</key><string>en</string>
  <key>CFBundleDisplayName</key><string>Lumen</string>
  <key>CFBundleExecutable</key><string>LumenWidget</string>
  <key>CFBundleIdentifier</key><string>app.lumen.personal.widget</string>
  <key>CFBundleName</key><string>LumenWidget</string>
  <key>CFBundlePackageType</key><string>XPC!</string>
  <key>CFBundleShortVersionString</key><string>2.0.1</string>
  <key>CFBundleVersion</key><string>6</string>
  <key>UIDeviceFamily</key><array><integer>1</integer><integer>2</integer></array>
  <key>MinimumOSVersion</key><string>15.0</string>
  <key>NSExtension</key><dict>
    <key>NSExtensionPointIdentifier</key><string>com.apple.widgetkit-extension</string>
  </dict>
</dict></plist>
PLIST
plutil -replace CFBundleIdentifier -string "$bundle" "$out/Info.plist"
plutil -lint "$out/Info.plist"
if [[ "$sdk" == iphonesimulator ]]; then
  codesign --force --sign - "$out"
elif [[ -n "${WIDGET_PROFILE:-}" ]]; then
  cp "$WIDGET_PROFILE" "$out/embedded.mobileprovision"
  security cms -D -i "$out/embedded.mobileprovision" > "build/$rid/profile.plist"
  /usr/libexec/PlistBuddy -x -c 'Print :Entitlements' "build/$rid/profile.plist" > LumenWidget.entitlements
  codesign --force --sign "${APPLE_CERT:?}" --entitlements LumenWidget.entitlements "$out"
fi
