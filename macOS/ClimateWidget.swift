import Foundation
import WidgetKit
import SwiftUI
import AppIntents

// Display data is independent of the secret. Commands always reread the actual
// selected device and validate against its capabilities before sending a PATCH.
struct ClimateEntry: TimelineEntry {
    let date: Date
    let device: Device?
    let message: String?
    var online: Bool { device?.online == true && device?.acState != nil }

    static var sample: ClimateEntry {
        let bytes = Data("""
        {"id":"preview","room":{"name":"Bureau"},"acState":{"on":true,"mode":"heat","targetTemperature":23,"temperatureUnit":"C","fanLevel":"high"},"measurements":{"temperature":19.7,"humidity":57.2},"connectionStatus":{"isAlive":true},"remoteCapabilities":{"modes":{"heat":{"temperatures":{"C":{"values":[21,22,23,24,25]}},"fanLevels":["low","high"]},"cool":{"temperatures":{"C":{"values":[21,22,23,24,25]}},"fanLevels":["low","high"]}}}}
        """.utf8)
        return ClimateEntry(date: Date(), device: try? JSONDecoder().decode(Device.self, from: bytes), message: nil)
    }
}

enum WidgetFeedback {
    private static let key = "widgetCommandError"
    static func set(_ message: String?) {
        UserDefaults.standard.set(message, forKey: key)
        UserDefaults.standard.set(Date(), forKey: key + ".date")
    }
    static func recent() -> String? {
        guard let date = UserDefaults.standard.object(forKey: key + ".date") as? Date,
              Date().timeIntervalSince(date) < 120 else { return nil }
        return UserDefaults.standard.string(forKey: key)
    }
}

struct ClimateControlIntent: AppIntent {
    static var title: LocalizedStringResource = "Commander Climate Control"
    static var description: IntentDescription? = IntentDescription("Piloter le climatiseur associé au widget.")
    static var openAppWhenRun = false
    static var isDiscoverable = false

    @Parameter(title: "Commande") var command: String
    @Parameter(title: "Appareil") var deviceID: String

    init() {}
    init(_ command: String, deviceID: String) {
        self.command = command
        self.deviceID = deviceID
    }

    func perform() async throws -> some IntentResult {
        do {
            let code = try BridgePairingFile.read()
            let reply = try await BridgeClient.request(code:code,action:command,deviceID:deviceID)
            WidgetFeedback.set(reply.message)
        } catch {
            WidgetFeedback.set(error.localizedDescription)
        }
        WidgetCenter.shared.reloadTimelines(ofKind: BridgeWire.kind)
        return .result()
    }
}

struct ClimateProvider: TimelineProvider {
    func placeholder(in context: Context) -> ClimateEntry { .sample }
    func getSnapshot(in context: Context, completion: @escaping (ClimateEntry) -> Void) {
        if context.isPreview { completion(.sample); return }
        Task { completion(await load()) }
    }
    func getTimeline(in context: Context, completion: @escaping (Timeline<ClimateEntry>) -> Void) {
        Task {
            let item = await load()
            completion(Timeline(entries:[item],policy:.after(Date().addingTimeInterval(item.message == nil ? 15*60 : 120))))
        }
    }
    private func load() async -> ClimateEntry {
        do {
            let code = try BridgePairingFile.read()
            let reply = try await BridgeClient.request(code:code)
            return ClimateEntry(date:Date(),device:reply.device,message:reply.message ?? WidgetFeedback.recent())
        } catch {
            return ClimateEntry(date:Date(),device:nil,message:error.localizedDescription)
        }
    }
}
private let cyan = Color(red: 0.30, green: 0.91, blue: 1.0)
private let pink = Color(red: 1.0, green: 0.34, blue: 0.83)

struct NativeClimateView: View {
    @Environment(\.widgetFamily) private var family
    let entry: ClimateEntry
    private var d: Device? { entry.device }
    private var ready: Bool { entry.online && d?.acState?.on != nil }
    private var running: Bool { ready && d?.on == true }
    private var modeColor: Color { d?.mode == "heat" ? .orange : cyan }

    var body: some View {
        Group {
            if d == nil {
                VStack(alignment: .leading, spacing: 7) {
                    Image(systemName: "snowflake").font(.title2).foregroundStyle(cyan)
                    Text("Climate Control").font(.headline)
                    Text(entry.message ?? "Active le widget dans l’application.")
                        .font(.caption).foregroundStyle(.secondary)
                        .lineLimit(5)
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
            } else if family == .systemSmall {
                VStack(alignment: .leading, spacing: 3) {
                    HStack(spacing: 4) {
                        Text(d?.name ?? "").font(.caption.weight(.semibold)).lineLimit(1)
                        Spacer(minLength: 0)
                        power
                    }
                    HStack(alignment: .firstTextBaseline, spacing: 3) {
                        Text(number(d?.measurements?.temperature, suffix: "°"))
                            .font(.system(size: 27, weight: .semibold, design: .rounded))
                            .minimumScaleFactor(0.65).lineLimit(1)
                        Spacer(minLength: 0)
                        Label(number(d?.measurements?.humidity, suffix: "%"), systemImage: "drop")
                            .font(.system(size: 9)).foregroundStyle(.secondary).lineLimit(1)
                    }
                    setpoint
                    HStack(spacing: 5) { mode("heat", "sun.max", .orange); mode("cool", "snowflake", cyan) }
                        .frame(maxWidth: .infinity)
                    footer
                }
            } else {
                HStack(spacing: 12) {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(d?.name ?? "").font(.caption.weight(.semibold)).lineLimit(1)
                        Text(number(d?.measurements?.temperature, suffix: " °C"))
                            .font(.system(size: 34, weight: .semibold, design: .rounded)).lineLimit(1).minimumScaleFactor(0.6)
                        Label(number(d?.measurements?.humidity, suffix: " %"), systemImage: "drop")
                            .font(.caption).foregroundStyle(.secondary)
                        Spacer(minLength: 0)
                        setpoint
                        footer
                    }
                    Divider()
                    VStack(alignment: .leading, spacing: 6) {
                        HStack {
                            Text(d?.on == true ? "EN MARCHE" : "ARRÊT").font(.system(size: 10, weight: .semibold)).foregroundStyle(.secondary)
                            Spacer(minLength: 0); power
                        }
                        HStack(spacing: 5) { mode("heat", "sun.max", .orange); mode("cool", "snowflake", cyan) }
                        HStack(spacing: 5) { fan("low", "Faible", "fan"); fan("high", "Forte", "fan.fill") }
                        Spacer(minLength: 0)
                        Text(entry.message ?? label(d?.mode ?? "") + " · " + label(d?.acState?.fanLevel ?? "—"))
                            .font(.system(size: 10)).foregroundStyle(.secondary).lineLimit(2)
                    }
                    .frame(maxWidth: .infinity)
                }
            }
        }
        .padding(11)
        .containerBackground(for: .widget) {
            ZStack {
                LinearGradient(colors: [Color(red: 0.20, green: 0.12, blue: 0.30), Color(red: 0.055, green: 0.065, blue: 0.15)], startPoint: .topLeading, endPoint: .bottomTrailing)
                RadialGradient(colors: [pink.opacity(0.25), .clear], center: .topTrailing, startRadius: 0, endRadius: 125)
            }
        }
        .foregroundStyle(.white)
    }

    private var footer: some View {
        Text(entry.message ?? (entry.date.formatted(date: .omitted, time: .shortened) + " · " + (d?.on == true ? label(d?.mode ?? "") : "Arrêt")))
            .font(.system(size: 9)).foregroundStyle(.secondary).lineLimit(1)
    }
    private var setpoint: some View {
        HStack(spacing: 5) {
            command("minus", "minus", "Baisser", color: cyan, enabled: running && d?.step(-1) != nil)
            Spacer(minLength: 0)
            Text(number(d?.acState?.targetTemperature, suffix: "°")).font(.system(size: 21, weight: .bold, design: .rounded)).foregroundStyle(modeColor).lineLimit(1).minimumScaleFactor(0.6)
            Spacer(minLength: 0)
            command("plus", "plus", "Augmenter", color: cyan, enabled: running && d?.step(1) != nil)
        }
    }
    private var power: some View {
        command(d?.on == true ? "off" : "on", "power", d?.on == true ? "Éteindre" : "Allumer",
                color: pink, enabled: ready, selected: d?.on == true)
    }
    private func mode(_ id: String, _ icon: String, _ color: Color) -> some View {
        command(id, icon, label(id), color: color, enabled: running && d?.modes[id] != nil, selected: d?.mode == id, wide: true)
    }
    private func fan(_ id: String, _ caption: String, _ icon: String) -> some View {
        command(id, icon, caption, color: cyan, enabled: running && d?.current?.fanLevels?.contains(id) == true, selected: d?.acState?.fanLevel == id, wide: true, showCaption: true)
    }
    private func command(_ action: String, _ icon: String, _ caption: String, color: Color, enabled: Bool, selected: Bool = false, wide: Bool = false, showCaption: Bool = false) -> some View {
        Button(intent: ClimateControlIntent(action, deviceID: d?.id ?? "")) {
            HStack(spacing: 3) {
                Image(systemName: icon).font(.system(size: 13, weight: .semibold))
                if showCaption { Text(caption).font(.system(size: 9, weight: .medium)).lineLimit(1) }
            }
            .foregroundStyle(selected ? color : .white)
            .frame(minWidth: 24, maxWidth: wide ? .infinity : 27, minHeight: 23, maxHeight: 25)
            .background(selected ? color.opacity(0.23) : Color.white.opacity(0.10), in: Capsule())
            .overlay(Capsule().strokeBorder(color.opacity(selected ? 0.85 : 0.38), lineWidth: 0.8))
            .opacity(enabled ? 1 : 0.35)
        }
        .buttonStyle(.plain)
        .disabled(!enabled)
        .accessibilityLabel(Text(caption))
    }
}

@main struct ClimateNativeWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: BridgeWire.kind, provider: ClimateProvider()) { entry in
            NativeClimateView(entry: entry)
        }
        .configurationDisplayName("Climate Control · Local")
        .description("Température, humidité et commandes Sensibo directement sur ton bureau.")
        .supportedFamilies([.systemSmall, .systemMedium])
        .contentMarginsDisabled()
    }
}
