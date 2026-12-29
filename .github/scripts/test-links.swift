// The recipient is installed separately using the exact simulator build archived
// by this job. XCTest controls only the local test sender and its own Open alert.
import XCTest

final class LinkTests: XCTestCase {
    @MainActor
    private func send(_ action: String) {
        let lumen = XCUIApplication(bundleIdentifier: "app.lumen.personal")
        let system = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        let sender = XCUIApplication()
        sender.launchArguments = [action, "-AppleLanguages", "(en)", "-AppleLocale", "en_US"]
        sender.launch()
        let button = sender.buttons["Open Lumen"]
        guard button.waitForExistence(timeout: 45) else { XCTFail("Missing test sender button"); return }
        button.tap()

        let deadline = Date().addingTimeInterval(120)
        var accepted = false
        while Date() < deadline {
            if lumen.wait(for: .runningForeground, timeout: 1) { return }
            if accepted { continue }

            // Depending on the iOS runtime, the permission alert belongs to
            // SpringBoard or to the app that requested the handoff.
            for owner in [system, sender] {
                let alert = owner.alerts.firstMatch
                if !alert.exists { continue }
                let message = ([alert.label] + alert.staticTexts.allElementsBoundByIndex.map { $0.label })
                    .joined(separator: " ")
                guard message.contains("Lumen"), message.contains("Widget Links") else {
                    XCTFail("Unexpected prompt while opening a Lumen test link")
                    return
                }
                let open = alert.buttons["Open"]
                if open.waitForExistence(timeout: 10) {
                    open.tap()
                    accepted = true
                    break
                }
            }
        }
        XCTFail("Lumen did not enter the foreground for " + action)
    }

    @MainActor func testTask() { send("task") }
    @MainActor func testExpense() { send("expense") }
}
