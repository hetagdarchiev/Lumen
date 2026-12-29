#!/usr/bin/env bash
# Xcode signs the SwiftUI sender and its UI tests for the simulator only.
set -euo pipefail
: "${DEVICE:?Select an available simulator}"
xcrun --sdk macosx swiftc .github/scripts/check-screen.swift -o "$RUNNER_TEMP/check-screen"
xcodebuild -project .github/scripts/Links.xcodeproj -scheme Links \
  -configuration Debug -destination "id=$DEVICE" -parallel-testing-enabled NO \
  -derivedDataPath "$RUNNER_TEMP/link-tests" -quiet build-for-testing
