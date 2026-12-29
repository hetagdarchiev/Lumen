#!/usr/bin/env bash
# Build the test sender in a throwaway folder outside both app bundles.
set -euo pipefail
out="$RUNNER_TEMP/WidgetLinks.app"
mkdir -p "$out"
sdk="$(xcrun --sdk iphonesimulator --show-sdk-path)"
arch="$(uname -m)"
xcrun --sdk iphonesimulator swiftc -sdk "$sdk" -target "$arch-apple-ios16.0-simulator" \
  -parse-as-library -module-name WidgetLinks -emit-executable \
  -o "$out/WidgetLinks" .github/scripts/widget-links.swift
cat > "$out/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key><string>en</string>
  <key>CFBundleDisplayName</key><string>Widget Links</string>
  <key>CFBundleName</key><string>WidgetLinks</string>
  <key>CFBundleExecutable</key><string>WidgetLinks</string>
  <key>CFBundleIdentifier</key><string>app.lumen.tests.widgetlinks</string>
  <key>CFBundleInfoDictionaryVersion</key><string>6.0</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>UIDeviceFamily</key><array><integer>1</integer></array>
  <key>MinimumOSVersion</key><string>16.0</string>
  <key>LSRequiresIPhoneOS</key><true/>
  <key>UILaunchScreen</key><dict/>
  <key>UIApplicationSceneManifest</key><dict>
    <key>UIApplicationSupportsMultipleScenes</key><false/>
  </dict>
</dict>
</plist>
PLIST
plutil -lint "$out/Info.plist"
codesign --force --sign - "$out"
xcrun --sdk macosx swiftc .github/scripts/check-screen.swift -o "$RUNNER_TEMP/check-screen"
