import Combine
import KeyboardShortcuts
import SwiftUI

private enum Pane: String, CaseIterable, Identifiable {
    case general, snow, menuBar, dock, pointer, shortcuts, about
    var id: String { rawValue }

    var title: String {
        switch self {
        case .general: "General"
        case .snow: "Snow"
        case .menuBar: "Menu Bar"
        case .dock: "Dock"
        case .pointer: "Pointer"
        case .shortcuts: "Shortcuts"
        case .about: "About"
        }
    }

    var symbol: String {
        switch self {
        case .general: "gearshape"
        case .snow: "snowflake"
        case .menuBar: "menubar.rectangle"
        case .dock: "dock.rectangle"
        case .pointer: "cursorarrow.motionlines"
        case .shortcuts: "keyboard"
        case .about: "info.circle"
        }
    }
}

struct SettingsView: View {
    @Bindable var model: AppModel

    var body: some View {
        TabView {
            ForEach(Pane.allCases) { pane in
                content(for: pane)
                    .formStyle(.grouped)
                    .scrollContentBackground(.hidden)
                    .tabItem { Label(pane.title, systemImage: pane.symbol) }
                    .tag(pane)
            }
        }
        // Wide enough for all seven tabs on one row; otherwise macOS folds the
        // rest into a "»" overflow menu.
        .frame(width: 700, height: 600)
    }

    @ViewBuilder
    private func content(for pane: Pane) -> some View {
        switch pane {
        case .general: GeneralPane(model: model)
        case .snow: SnowPane(snow: $model.settings.snow)
        case .menuBar: LightsPane(lights: $model.settings.menuBarLights, place: "menu bar", placements: [.aboveEverything, .aboveWindows])
        case .dock: DockPane(lights: $model.settings.dockLights)
        case .pointer: PointerPane(pointer: $model.settings.pointer)
        case .shortcuts: ShortcutsPane()
        case .about: AboutPane()
        }
    }
}

// MARK: - Panes

private struct GeneralPane: View {
    @Bindable var model: AppModel

    var body: some View {
        Form {
            Section {
                Toggle("Open at login", isOn: $model.launchAtLogin)
                    .toggleStyle(.switch)
                if let error = model.launchAtLoginError {
                    Text(error).font(.caption).foregroundStyle(.red)
                }
                Toggle(isOn: $model.settings.showInFullScreenApps) {
                    Text("Show in full-screen apps")
                    Text("Off keeps videos, games and presentations clear.")
                }
                .toggleStyle(.switch)
            }
            Section {
                Picker(selection: $model.settings.powerSaving) {
                    ForEach(PowerMode.allCases) { Text($0.title).tag($0) }
                } label: {
                    Text("Save power")
                    Text("Halves the snow and caps the frame rate at 60 Hz.")
                }
            }
            Section {
                Button("Reset All Settings") { model.resetToDefaults() }
            }
        }
    }
}

private enum SnowPreset: String, CaseIterable, Identifiable {
    case flurries, snowfall, blizzard
    var id: String { rawValue }

    var title: String {
        switch self {
        case .flurries: "Flurries"
        case .snowfall: "Snowfall"
        case .blizzard: "Blizzard"
        }
    }

    var values: (amount: Double, size: Double, speed: Double, wind: Double) {
        switch self {
        case .flurries: (0.15, 0.25, 0.2, 0.0)
        case .snowfall: (0.3, 0.3, 0.3, 0.0)
        case .blizzard: (0.85, 0.4, 0.75, 0.55)
        }
    }

    func matches(_ s: SnowSettings) -> Bool {
        let v = values
        return abs(s.amount - v.amount) < 0.01 && abs(s.flakeSize - v.size) < 0.01
            && abs(s.fallSpeed - v.speed) < 0.01 && abs(s.wind - v.wind) < 0.01
    }
}

private struct SnowPane: View {
    @Binding var snow: SnowSettings

    private var preset: Binding<SnowPreset?> {
        Binding {
            SnowPreset.allCases.first { $0.matches(snow) }
        } set: { preset in
            guard let v = preset?.values else { return }
            withAnimation(.snappy(duration: 0.22)) {
                snow.amount = v.amount
                snow.flakeSize = v.size
                snow.fallSpeed = v.speed
                snow.wind = v.wind
            }
        }
    }

    var body: some View {
        Form {
            Section {
                Toggle("Let it snow", isOn: $snow.enabled).toggleStyle(.switch)
                Picker("Placement", selection: $snow.placement) {
                    ForEach(OverlayPlacement.allCases) { Text($0.title).tag($0) }
                }
            }
            Section("Flakes") {
                Picker("Preset", selection: preset) {
                    ForEach(SnowPreset.allCases) { Text($0.title).tag(Optional($0)) }
                    if preset.wrappedValue == nil { Text("Custom").tag(SnowPreset?.none) }
                }
                .pickerStyle(.segmented)
                SliderRow(title: "Amount", value: $snow.amount)
                SliderRow(title: "Flake size", value: $snow.flakeSize)
                SliderRow(title: "Fall speed", value: $snow.fallSpeed)
                SliderRow(title: "Wind", value: $snow.wind, range: -1...1)
            }
            .disabled(!snow.enabled)
            Section("Settling") {
                Toggle(isOn: $snow.settleOnWindows) {
                    Text("Settle on windows")
                    Text("Snow piles up on top of windows and slides off when you move them.")
                }
                .toggleStyle(.switch)
                .disabled(snow.placement == .desktop)
                Toggle(isOn: $snow.capMenuBar) {
                    Text("Snow on the menu bar")
                    Text("A ragged layer of snow along the top of each screen.")
                }
                .toggleStyle(.switch)
                Toggle(isOn: $snow.settleAtBottom) {
                    Text("Settle at the bottom of the screen")
                    Text("Sweep it away with the pointer.")
                }
                .toggleStyle(.switch)
            }
            .disabled(!snow.enabled)
            Section {
                SliderRow(title: "Pointer pushes snow", value: $snow.repelStrength)
            } footer: {
                Text("Shake the pointer quickly to whip up a flurry.")
                    .font(.caption).foregroundStyle(.secondary)
            }
            .disabled(!snow.enabled)
        }
    }
}

private struct LightsPane: View {
    @Binding var lights: LightSettings
    let place: String
    let placements: [OverlayPlacement]

    var body: some View {
        Form {
            Section {
                LightPreview(settings: lights)
                    .listRowInsets(EdgeInsets(top: 10, leading: 10, bottom: 10, trailing: 10))
                Toggle("Show lights along the \(place)", isOn: $lights.enabled).toggleStyle(.switch)
            }
            Section("Bulbs") {
                Picker("Style", selection: $lights.style) {
                    ForEach(LightStyle.allCases) { Text($0.title).tag($0) }
                }
                .pickerStyle(.segmented)
                LabeledContent("Colours") {
                    PaletteRow(selection: $lights.palette)
                }
                Picker("Pattern", selection: $lights.pattern) {
                    ForEach(LightPattern.allCases) { Text($0.title).tag($0) }
                }
                SliderRow(title: "Pattern speed", value: $lights.patternSpeed)
                    .disabled(lights.pattern == .steady)
                SliderRow(title: "Bulb size", value: $lights.bulbSize)
                SliderRow(title: "Spacing", value: $lights.spacing)
            }
            Section("Cable") {
                Picker("Colour", selection: $lights.cableColor) {
                    ForEach(CableColor.allCases) { Text($0.title).tag($0) }
                }
                SliderRow(title: "Thickness", value: $lights.cableThickness)
                SliderRow(title: "Swag width", value: $lights.swagWidth)
                SliderRow(title: "Swag depth", value: $lights.swagDepth)
            }
            Section {
                Picker("When the pointer comes close", selection: $lights.mouseReaction) {
                    ForEach(MouseReaction.allCases) { Text($0.title).tag($0) }
                }
                Picker("Placement", selection: $lights.placement) {
                    ForEach(placements) { Text($0.title).tag($0) }
                }
                SliderRow(title: "Opacity", value: $lights.opacity)
            }
        }
    }
}

private struct DockPane: View {
    @Binding var lights: LightSettings
    @State private var trusted = DockLocator.isTrusted
    private let poll = Timer.publish(every: 1, on: .main, in: .common).autoconnect()

    var body: some View {
        VStack(spacing: 0) {
            if !trusted {
                Form {
                    Section {
                        Label {
                            VStack(alignment: .leading, spacing: 4) {
                                Text("Dock lights need Accessibility access")
                                Text("macOS only tells apps where the Dock icons are through Accessibility. Wintry reads the Dock's position and size, nothing else.")
                                    .font(.caption).foregroundStyle(.secondary)
                            }
                        } icon: {
                            Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.yellow)
                        }
                        HStack {
                            Button("Allow Access…") { DockLocator.requestAccess() }
                            Button("Open System Settings") { DockLocator.openAccessibilitySettings() }
                        }
                    }
                }
                .frame(height: 170)
            }
            LightsPane(lights: $lights, place: "Dock", placements: [.aboveEverything, .aboveWindows])
        }
        .onReceive(poll) { _ in trusted = DockLocator.isTrusted }
        .safeAreaInset(edge: .bottom) {
            if trusted && !SharedState.shared.read().hasDockFrame && lights.enabled {
                HStack {
                    Text("Access granted. Wintry needs a restart to see the Dock.")
                        .font(.caption).foregroundStyle(.secondary)
                    Spacer()
                    Button("Restart Wintry") { AppRelauncher.relaunch() }
                }
                .padding(12)
                .background(.bar)
            }
        }
    }
}

private struct PointerPane: View {
    @Binding var pointer: PointerSettings

    var body: some View {
        Form {
            Section {
                Toggle("Show a pointer effect", isOn: $pointer.enabled).toggleStyle(.switch)
                Picker("Effect", selection: $pointer.effect) {
                    ForEach(PointerEffect.allCases) { Text($0.title).tag($0) }
                }
                SliderRow(title: "Intensity", value: $pointer.intensity)
            } footer: {
                Text("Runs only while the pointer moves.")
                    .font(.caption).foregroundStyle(.secondary)
            }
        }
    }
}

private struct ShortcutsPane: View {
    var body: some View {
        Form {
            Section {
                KeyboardShortcuts.Recorder("Snow on or off", name: .toggleSnow)
                KeyboardShortcuts.Recorder("Lights on or off", name: .toggleLights)
                KeyboardShortcuts.Recorder("Pause everything", name: .pauseAll)
            }
        }
    }
}

private struct AboutPane: View {
    private var version: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "dev"
    }

    var body: some View {
        Form {
            Section {
                LabeledContent("Version", value: version)
                Link("Source code on GitHub", destination: URL(string: "https://github.com/jx-grxf/wintry")!)
            } footer: {
                Text("Free and open source under the MIT License.")
                    .font(.caption).foregroundStyle(.secondary)
            }
        }
    }
}

// MARK: - Controls

private struct SliderRow: View {
    let title: String
    @Binding var value: Double
    var range: ClosedRange<Double> = 0...1

    var body: some View {
        LabeledContent(title) {
            Slider(value: $value, in: range)
                .frame(width: 240)
        }
    }
}
