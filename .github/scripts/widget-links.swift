// A simulator-only sender exercises the same SwiftUI URL handoff as the
// WidgetKit extension. It is not included in the Lumen app or its widget.
#if targetEnvironment(simulator)
import SwiftUI

@main
struct WidgetLinkTest: App {
    var body: some Scene {
        WindowGroup { LinkView() }
    }
}

struct LinkView: View {
    @Environment(\.openURL) private var openURL
    @State private var sent = false
    @State private var status = "Launching Lumen"

    var body: some View {
        Text(status).onAppear {
            guard !sent else { return }
            sent = true
            let actions = CommandLine.arguments.filter { ["task", "expense"].contains($0) }
            guard actions.count == 1, let action = actions.first,
                  let link = URL(string: "lumen-personal://quick/" + action)
            else { status = "Unknown test action"; return }
            DispatchQueue.main.asyncAfter(deadline: .now() + 1) {
                openURL(link) { accepted in
                    status = accepted ? "Sent" : "Lumen could not open the link"
                }
            }
        }
    }
}
#else
#error("The widget link test is for an iOS simulator only.")
#endif
