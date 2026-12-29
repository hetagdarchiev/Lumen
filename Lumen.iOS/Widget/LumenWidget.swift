import SwiftUI
import WidgetKit

private struct Entry: TimelineEntry {
    let date: Date
}

private struct QuickTimeline: TimelineProvider {
    func placeholder(in context: Context) -> Entry { Entry(date: Date()) }
    func getSnapshot(in context: Context, completion: @escaping (Entry) -> Void) {
        completion(Entry(date: Date()))
    }
    func getTimeline(in context: Context, completion: @escaping (Timeline<Entry>) -> Void) {
        completion(Timeline(entries: [Entry(date: Date())], policy: .never))
    }
}

private struct Labels {
    let names: [String]
    init() {
        switch Locale.preferredLanguages.first?.prefix(2) {
        case "ru": names = ["Люмен", "Расход", "Чек", "Задача", "Подписки", "Быстрые действия"]
        case "es": names = ["Lumen", "Gasto", "Recibo", "Tarea", "Suscripciones", "Acciones rápidas"]
        case "ja": names = ["Lumen", "支出", "レシート", "タスク", "契約", "クイック操作"]
        case "zh": names = ["Lumen", "支出", "收据", "任务", "订阅", "快捷操作"]
        default: names = ["Lumen", "Expense", "Receipt", "Task", "Subscriptions", "Quick actions"]
        }
    }
}

private struct Shortcuts: View {
    private let labels = Labels().names
    private let mint = Color(red: 0.41, green: 0.9, blue: 0.8)
    private let glass = LinearGradient(
        colors: [Color(red: 0.10, green: 0.22, blue: 0.26), Color(red: 0.04, green: 0.08, blue: 0.15)],
        startPoint: .topLeading, endPoint: .bottomTrailing
    )

    private func action(_ destination: String, _ symbol: String, _ index: Int) -> some View {
        Link(destination: URL(string: "lumen-personal://quick/" + destination)!) {
            Label(labels[index], systemImage: symbol)
                .font(.system(size: 14, weight: .semibold))
                .lineLimit(1).minimumScaleFactor(0.7)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .foregroundColor(.white)
                .background(Color.white.opacity(0.11), in: RoundedRectangle(cornerRadius: 13))
        }
    }

    private var contents: some View {
        VStack(alignment: .leading, spacing: 7) {
            Text(labels[0]).font(.headline).foregroundColor(mint)
            HStack(spacing: 8) {
                action("expense", "plus.circle", 1)
                action("receipt", "doc.text.viewfinder", 2)
            }
            HStack(spacing: 8) {
                action("task", "checkmark.square", 3)
                action("subs", "square.stack", 4)
            }
        }
        .widgetURL(URL(string: "lumen-personal://quick/home"))
    }

    @ViewBuilder var body: some View {
        if #available(iOSApplicationExtension 17.0, *) {
            contents.containerBackground(for: .widget) { glass }
        } else {
            contents.padding(13).background(glass)
        }
    }
}

@main
struct LumenWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "LumenQuick", provider: QuickTimeline()) { _ in
            Shortcuts()
        }
        .configurationDisplayName(Text(Labels().names[0]))
        .description(Text(Labels().names[5]))
        .supportedFamilies([.systemMedium])
    }
}
