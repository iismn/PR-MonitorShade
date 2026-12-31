import AppKit
import SwiftUI

@MainActor
struct MenuBarBrightness: View {
    @ObservedObject var store: MonitorStore
    var openSettings: () -> Void

    private var english: Bool { store.preferences.defaults.string(forKey: "language") == "EN" }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Label(text("밝기", "Brightness"), systemImage: "sun.max")
                .font(.headline)
            Toggle(text("밝기 동기화", "Brightness sync"), isOn: Binding(
                get: { store.linkedBrightness },
                set: { store.setBrightnessSync($0) }
            ))
            .toggleStyle(.switch)
            .controlSize(.small)
            .disabled(store.brightnessTargets.isEmpty)
            Divider()
            if store.monitors.isEmpty {
                Text(text("연결된 모니터가 없습니다.", "No monitors connected."))
                    .font(.callout)
                    .foregroundStyle(.secondary)
            } else {
                ScrollView {
                    VStack(alignment: .leading, spacing: 10) {
                        if store.brightnessTargets.count > 1 {
                            control(text("전체 밝기", "Group brightness"), detail: nil, id: "master",
                                    percent: groupLevel, enabled: !store.busy)
                            Divider()
                        }
                        ForEach(store.monitors) { monitor in
                            let state = store.brightness[monitor.uuid]
                            let supported = state?.supported == true
                            control(monitorLabel(monitor), detail: monitor.name, id: monitor.uuid,
                                    percent: supported ? store.levels.level(monitor) : nil,
                                    enabled: supported && !store.busy)
                            if !supported {
                                Text(state?.busy == false
                                    ? text("밝기 제어를 사용할 수 없습니다.", "Brightness control unavailable.")
                                    : text("밝기 확인 중…", "Checking brightness…"))
                                    .font(.caption)
                                    .foregroundStyle(.secondary)
                            }
                        }
                    }
                    .padding(.trailing, 2)
                }
                .frame(height: min(286, CGFloat(store.monitors.count) * 76 + (store.brightnessTargets.count > 1 ? 64 : 0)))
            }
            Divider()
            Button(text("밝기 설정 열기", "Open brightness settings"), action: openSettings)
                .controlSize(.small)
                .frame(maxWidth: .infinity, alignment: .trailing)
        }
        .padding(16)
        .frame(width: 320)
    }

    private var groupLevel: Int {
        let levels = store.brightnessTargets.map { store.levels.level($0) }
        return levels.isEmpty ? 0 : Int((Double(levels.reduce(0, +)) / Double(levels.count)).rounded())
    }

    private func control(_ title: String, detail: String?, id: String, percent: Int?, enabled: Bool) -> some View {
        VStack(alignment: .leading, spacing: 3) {
            HStack {
                Text(title).font(.callout.weight(.semibold))
                Spacer()
                Text(percent.map { "\($0)%" } ?? "—")
                    .font(.callout.monospacedDigit())
                    .foregroundStyle(.secondary)
            }
            if let detail {
                Text(detail).font(.caption).lineLimit(1).foregroundStyle(.secondary).help(detail)
            }
            Slider(value: Binding(
                get: {
                    if id == "master" { return Double(groupLevel) }
                    guard let monitor = store.monitors.first(where: { $0.uuid == id }) else { return 0 }
                    return Double(store.levels.level(monitor))
                },
                set: { store.levels.adjust(id: id, value: Int($0.rounded())) }
            ), in: 0...100, step: 1) { Text(title) }
                .labelsHidden()
                .accessibilityLabel(Text(title))
                .disabled(!enabled)
        }
    }

    private func monitorLabel(_ monitor: Monitor) -> String {
        if monitor.builtIn { return text("Mac 내장 화면", "Built-in display") }
        if monitor.isMain { return text("주 모니터", "Main display") }
        if !english { return monitor.label(in: store.monitors) }
        return monitor.label(in: store.monitors).replacingOccurrences(of: "외부 모니터 ", with: "External display ")
    }

    private func text(_ korean: String, _ englishText: String) -> String {
        english ? englishText : korean
    }
}
