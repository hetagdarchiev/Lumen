// Run on a macOS CI host only. Verify the app state with on-device text recognition.
// The sample journal is the only one ever opened by the simulator workflow.
import Foundation
import Vision

guard CommandLine.arguments.count > 2 else { exit(2) }
let file = URL(fileURLWithPath: CommandLine.arguments[1])
let request = VNRecognizeTextRequest()
request.recognitionLevel = .accurate
request.recognitionLanguages = ["en-US"]
request.usesLanguageCorrection = true
try VNImageRequestHandler(url: file, options: [:]).perform([request])

func clean(_ value: String) -> String {
    value.lowercased().filter { $0.isLetter }
}
let labels = (request.results ?? []).compactMap { $0.topCandidates(1).first?.string }.map(clean)
let wanted = CommandLine.arguments.dropFirst(2)
for label in wanted where !labels.contains(where: { $0.contains(clean(label)) }) {
    print("Waiting for \(label) in \(file.lastPathComponent)")
    exit(1)
}
print("Verified \(file.lastPathComponent) · \(wanted.joined(separator: ", "))")
