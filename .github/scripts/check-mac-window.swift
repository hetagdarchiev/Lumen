// For a new, empty profile on a disposable GitHub runner only.
import CoreGraphics
import Foundation
import ImageIO
import ScreenCaptureKit
import UniformTypeIdentifiers
import Vision

@main
struct CheckMacWindow {
    static func visibleWindow(_ pid: Int32) -> CGWindowID? {
        let options: CGWindowListOption = [.optionOnScreenOnly, .excludeDesktopElements]
        let windows = CGWindowListCopyWindowInfo(options, kCGNullWindowID) as? [[String:Any]] ?? []
        for window in windows {
            guard (window[kCGWindowOwnerPID as String] as? NSNumber)?.int32Value == pid,
                  let rect = window[kCGWindowBounds as String] as? [String:NSNumber],
                  (rect["Width"]?.doubleValue ?? 0) >= 355,
                  (rect["Height"]?.doubleValue ?? 0) >= 470,
                  let number = window[kCGWindowNumber as String] as? NSNumber
            else { continue }
            return number.uint32Value
        }
        return nil
    }

    // Restrict the capture to this process. Do not request permission or record
    // the desktop. Only an explicit visual test may save a verified sample view.
    static func dashboard(_ pid: Int32, _ number: CGWindowID, _ output: URL?) async throws -> Bool {
        let apps = try await SCShareableContent.excludingDesktopWindows(true, onScreenWindowsOnly: true)
        guard let window = apps.windows.first(where: {
            $0.windowID == number && $0.owningApplication?.processID == pid
                && $0.owningApplication?.bundleIdentifier == "app.lumen.desktop"
        }) else { return false }
        let filter = SCContentFilter(desktopIndependentWindow: window)
        let settings = SCStreamConfiguration()
        settings.width = Int(window.frame.width)
        settings.height = Int(window.frame.height)
        settings.showsCursor = false
        let image = try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: settings)
        let request = VNRecognizeTextRequest()
        request.recognitionLanguages = ["en-US"]
        request.recognitionLevel = .accurate
        try VNImageRequestHandler(cgImage: image, options: [:]).perform([request])
        let labels = (request.results ?? []).compactMap { $0.topCandidates(1).first?.string.lowercased() }
        let matches = ["overview", "income", "expenses", "subscriptions"].filter { term in
            labels.contains(where: { $0.contains(term) })
        }
        guard matches.count >= 2 else { return false }
        if let file = output {
            guard !FileManager.default.fileExists(atPath: file.path),
                  let target = CGImageDestinationCreateWithURL(file as CFURL, UTType.png.identifier as CFString, 1, nil)
            else { exit(2) }
            CGImageDestinationAddImage(target, image, nil)
            guard CGImageDestinationFinalize(target) else { exit(2) }
        }
        return true
    }

    static func main() async throws {
        guard ProcessInfo.processInfo.environment["RUNNER_ENVIRONMENT"] == "github-hosted",
              (2...3).contains(CommandLine.arguments.count),
              let pid = Int32(CommandLine.arguments[1]), pid > 1
        else { exit(2) }
        let start = ProcessInfo.processInfo.systemUptime
        let canRead = CGPreflightScreenCaptureAccess()
        var output: URL?
        if CommandLine.arguments.count == 3 {
            let launch = CommandLine.arguments[2]
            let env = ProcessInfo.processInfo.environment
            guard canRead, env["LUMEN_INSPECT_SAMPLE"] == "1", env["GITHUB_EVENT_NAME"] == "workflow_dispatch",
                  env["GITHUB_REF"] == "refs/heads/main", ["1","2"].contains(launch),
                  let temp = env["RUNNER_TEMP"], temp.hasPrefix("/")
            else { print("Unavailable on this runner. No image saved."); exit(2) }
            output = URL(fileURLWithPath: temp).appendingPathComponent("Lumen-mac-" + launch + ".png")
        }
        var seen = false
        while ProcessInfo.processInfo.systemUptime - start < 50 {
            guard kill(pid, 0) == 0 else { print("The application exited early"); exit(1) }
            if let number = visibleWindow(pid) {
                if !seen { print("Found a native Lumen window"); seen = true }
                if !canRead { print("Runner allows a window check only. No screen read attempted."); return }
                if try await dashboard(pid, number, output) {
                    print("Verified first-run dashboard labels with Vision")
                    return
                }
            }
            try await Task.sleep(nanoseconds: 500_000_000)
        }
        print(seen ? "The first-run dashboard labels were not visible" : "No visible window for this process")
        exit(1)
    }
}
