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

    /// Category colours as in System Settings: one per pane, only on its header icon.
    var tint: Color {
        switch self {
        case .general, .shortcuts, .about: .gray
        case .snow: Color(red: 0.25, green: 0.52, blue: 0.95)
        case .menuBar: .orange
        case .dock: .green
        case .pointer: .purple
        }
    }
}

struct SettingsView: View {
    @Bindable var model: AppModel
    @AppStorage("settings.pane") private var pane = Pane.snow

    var body: some View {
        TabView(selection: $pane) {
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
        .frame(width: 700, height: 640)
    }

    @ViewBuilder
    private func content(for pane: Pane) -> some View {
        switch pane {
        case .general: GeneralPane(model: model)
        case .snow: SnowPane(snow: $model.settings.snow)
        case .menuBar:
            LightsPane(lights: $model.settings.menuBarLights, pane: .menuBar,
                       subtitle: "A string of lights hanging under the menu bar on every screen.")
        case .dock: DockPane(lights: $model.settings.dockLights)
        case .pointer: PointerPane(pointer: $model.settings.pointer)
        case .shortcuts: ShortcutsPane()
        case .about: AboutPane()
        }
    }
}

// MARK: - Building blocks

private struct PaneHeader: View {
    let pane: Pane
    let subtitle: String
    var isOn: Binding<Bool>?

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: pane.symbol)
                .font(.system(size: 19, weight: .semibold))
                .foregroundStyle(.white)
                .frame(width: 40, height: 40)
                .background(pane.tint.gradient, in: .rect(cornerRadius: 10, style: .continuous))
            VStack(alignment: .leading, spacing: 2) {
                Text(pane.title).font(.title3.weight(.semibold))
                Text(subtitle).font(.callout).foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 12)
            if let isOn {
                Toggle(pane.title, isOn: isOn)
                    .toggleStyle(.switch)
                    .labelsHidden()
                    .controlSize(.large)
            }
        }
        .padding(.vertical, 4)
    }
}

private struct SliderRow: View {
    let title: String
    @Binding var value: Double
    var range: ClosedRange<Double> = 0...1
    var low = "minus"
    var high = "plus"

    var body: some View {
        LabeledContent(title) {
            Slider(value: $value, in: range) {
                EmptyView()
            } minimumValueLabel: {
                Image(systemName: low).imageScale(.small).foregroundStyle(.secondary)
            } maximumValueLabel: {
                Image(systemName: high).imageScale(.small).foregroundStyle(.secondary)
            }
            .frame(width: 260)
        }
    }
}

private struct Explained: View {
    let title: String
    let detail: String

    var body: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(title)
            Text(detail).font(.caption).foregroundStyle(.secondary)
        }
    }
}

// MARK: - General

private struct GeneralPane: View {
    @Bindable var model: AppModel
    @State private var confirmReset = false

    var body: some View {
        Form {
            Section {
                PaneHeader(pane: .general, subtitle: "Startup, full-screen apps, power and permissions.")
            }
            Section("Startup") {
                Toggle(isOn: $model.launchAtLogin) {
                    Explained(title: "Open at login", detail: "Wintry starts quietly in the menu bar.")
                }
                .toggleStyle(.switch)
                if let error = model.launchAtLoginError {
                    Label(error, systemImage: "exclamationmark.triangle.fill")
                        .font(.caption).foregroundStyle(.orange)
                }
            }
            Section("Display") {
                Toggle(isOn: $model.settings.showInFullScreenApps) {
                    Explained(title: "Show in full-screen apps", detail: "Off keeps videos, games and presentations clear.")
                }
                .toggleStyle(.switch)
            }
            Section("Power") {
                Picker(selection: $model.settings.powerSaving) {
                    ForEach(PowerMode.allCases) { Text($0.title).tag($0) }
                } label: {
                    Explained(title: "Save power", detail: "Halves the snow and caps the frame rate at 60 Hz.")
                }
            }
            Section("Permissions") {
                LabeledContent {
                    if model.dockAccessGranted {
                        Label("Allowed", systemImage: "checkmark.circle.fill")
                            .foregroundStyle(.green)
                    } else {
                        Button("Allow…") {
                            DockLocator.requestAccess()
                            DockLocator.openAccessibilitySettings()
                        }
                    }
                } label: {
                    Explained(title: "Accessibility", detail: "Only needed for Dock lights, to read where the Dock is.")
                }
            }
            Section {
                Button("Reset All Settings…", role: .destructive) { confirmReset = true }
                    .confirmationDialog("Reset all Wintry settings?", isPresented: $confirmReset) {
                        Button("Reset", role: .destructive) { model.resetToDefaults() }
                    } message: {
                        Text("Snow, lights and pointer settings go back to their defaults. Shortcuts stay.")
                    }
            }
        }
    }
}

// MARK: - Snow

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
                PaneHeader(pane: .snow, subtitle: "Flakes fall across every screen and settle where they land.",
                           isOn: $snow.enabled)
                SnowPreview(settings: snow)
                    .listRowInsets(EdgeInsets(top: 6, leading: 10, bottom: 10, trailing: 10))
            }
            Section("Flakes") {
                Picker("Preset", selection: preset) {
                    ForEach(SnowPreset.allCases) { Text($0.title).tag(Optional($0)) }
                    if preset.wrappedValue == nil { Text("Custom").tag(SnowPreset?.none) }
                }
                .pickerStyle(.segmented)
                SliderRow(title: "Amount", value: $snow.amount, low: "snowflake", high: "cloud.snow.fill")
                SliderRow(title: "Flake size", value: $snow.flakeSize, low: "circle.fill", high: "circle.fill")
                SliderRow(title: "Fall speed", value: $snow.fallSpeed, low: "tortoise", high: "hare")
                SliderRow(title: "Wind", value: $snow.wind, range: -1...1, low: "arrow.left", high: "arrow.right")
            }
            .disabled(!snow.enabled)
            Section("Settling") {
                Toggle(isOn: $snow.settleOnWindows) {
                    Explained(title: "Settle on windows", detail: "Snow piles up on top of windows and slides off when you move them.")
                }
                .disabled(snow.placement == .desktop)
                Toggle(isOn: $snow.capMenuBar) {
                    Explained(title: "Snow on the menu bar", detail: "A ragged layer of snow with icicles along the top of each screen.")
                }
                Toggle(isOn: $snow.settleAtBottom) {
                    Explained(title: "Settle at the bottom of the screen", detail: "Sweep it away with the pointer.")
                }
            }
            .toggleStyle(.switch)
            .disabled(!snow.enabled)
            Section {
                SliderRow(title: "Pointer pushes snow", value: $snow.repelStrength, low: "hand.raised", high: "wind")
                Picker("Placement", selection: $snow.placement) {
                    ForEach(OverlayPlacement.allCases) { Text($0.title).tag($0) }
                }
            } footer: {
                Label("Shake the pointer left and right to whip up a flurry.", systemImage: "sparkles")
                    .font(.caption).foregroundStyle(.secondary)
            }
            .disabled(!snow.enabled)
        }
    }
}

/// Approximates the overlay in a small window so slider changes are visible at once.
private struct SnowPreview: View {
    let settings: SnowSettings
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        TimelineView(.animation(minimumInterval: 1.0 / 60, paused: reduceMotion || !settings.enabled)) { context in
            Canvas { ctx, size in
                draw(in: &ctx, size: size, time: context.date.timeIntervalSinceReferenceDate)
            }
        }
        .frame(height: 120)
        .background(
            LinearGradient(colors: [Color(red: 0.04, green: 0.07, blue: 0.16), Color(red: 0.12, green: 0.2, blue: 0.4)],
                           startPoint: .top, endPoint: .bottom),
            in: .rect(cornerRadius: 11, style: .continuous))
        .clipShape(.rect(cornerRadius: 11, style: .continuous))
        .opacity(settings.enabled ? 1 : 0.5)
        .accessibilityLabel("Preview of the snowfall")
    }

    private func draw(in ctx: inout GraphicsContext, size: CGSize, time: TimeInterval) {
        let t = time.truncatingRemainder(dividingBy: 100_000)
        let count = Int(8 + pow(settings.amount, 1.7) * 150)
        let fall = 18 + settings.fallSpeed * 120
        let wind = settings.wind * 90
        let base = 3.2 + settings.flakeSize * 8
        for i in 0..<count {
            let seed = Double(i)
            let depth = pow(frac(seed * 0.618), 0.6)
            let speed = fall * (0.45 + 0.75 * depth)
            let span = size.height + 20
            let y = frac(seed * 0.377 + t * speed / span) * span - 10
            let sway = sin(t * (0.6 + frac(seed * 0.29)) + seed) * 8
            let x = frac(seed * 0.7548 + t * wind * (0.3 + 0.7 * depth) / size.width) * (size.width + 20) - 10 + sway
            let d = base * (0.5 + 0.5 * depth) * (0.75 + 0.5 * frac(seed * 0.91)) * 0.8
            let rect = CGRect(x: x - d / 2, y: y - d / 2, width: d, height: d)
            ctx.fill(Path(ellipseIn: rect), with: .color(.white.opacity(0.5 + 0.5 * depth)))
        }
        if settings.settleAtBottom {
            var drift = Path()
            drift.move(to: CGPoint(x: 0, y: size.height))
            stride(from: 0.0, through: size.width, by: 6).forEach { x in
                let h = 5 + sin(x * 0.03) * 2 + sin(x * 0.11 + 1) * 1.2
                drift.addLine(to: CGPoint(x: x, y: size.height - h))
            }
            drift.addLine(to: CGPoint(x: size.width, y: size.height))
            ctx.fill(drift, with: .color(Color(red: 0.92, green: 0.95, blue: 1)))
        }
    }

    private func frac(_ v: Double) -> Double { v - v.rounded(.down) }
}

// MARK: - Lights

private struct LightsPane: View {
    @Binding var lights: LightSettings
    let pane: Pane
    let subtitle: String

    var body: some View {
        Form {
            Section {
                PaneHeader(pane: pane, subtitle: subtitle, isOn: $lights.enabled)
                LightPreview(settings: lights)
                    .listRowInsets(EdgeInsets(top: 6, leading: 10, bottom: 10, trailing: 10))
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
                SliderRow(title: "Pattern speed", value: $lights.patternSpeed, low: "tortoise", high: "hare")
                    .disabled(lights.pattern == .steady)
                SliderRow(title: "Bulb size", value: $lights.bulbSize, low: "lightbulb", high: "lightbulb.fill")
                SliderRow(title: "Spacing", value: $lights.spacing, low: "arrow.right.and.line.vertical.and.arrow.left",
                          high: "arrow.left.and.line.vertical.and.arrow.right")
            }
            Section("Cable") {
                Picker("Colour", selection: $lights.cableColor) {
                    ForEach(CableColor.allCases) { Text($0.title).tag($0) }
                }
                SliderRow(title: "Thickness", value: $lights.cableThickness, low: "line.diagonal", high: "line.diagonal")
                SliderRow(title: "Swag width", value: $lights.swagWidth)
                SliderRow(title: "Swag depth", value: $lights.swagDepth)
            }
            Section("Behaviour") {
                Picker("When the pointer comes close", selection: $lights.mouseReaction) {
                    ForEach(MouseReaction.allCases) { Text($0.title).tag($0) }
                }
                Picker("Placement", selection: $lights.placement) {
                    ForEach([OverlayPlacement.aboveEverything, .aboveWindows]) { Text($0.title).tag($0) }
                }
                SliderRow(title: "Opacity", value: $lights.opacity, low: "circle.dotted", high: "circle.fill")
            }
        }
    }
}

private struct DockPane: View {
    @Binding var lights: LightSettings
    @State private var trusted = DockLocator.isTrusted
    @State private var seesDock = SharedState.shared.read().hasDockFrame
    private let poll = Timer.publish(every: 1, on: .main, in: .common).autoconnect()

    var body: some View {
        LightsPane(lights: $lights, pane: .dock, subtitle: "Lights draped along the top of the Dock.")
            .safeAreaInset(edge: .top, spacing: 0) {
                if lights.enabled && (!trusted || !seesDock) {
                    banner
                }
            }
            .onReceive(poll) { _ in
                trusted = DockLocator.isTrusted
                seesDock = SharedState.shared.read().hasDockFrame
            }
    }

    private var banner: some View {
        HStack(spacing: 10) {
            Image(systemName: trusted ? "arrow.clockwise.circle.fill" : "lock.shield.fill")
                .font(.title2)
                .foregroundStyle(trusted ? Color.accentColor : .orange)
            VStack(alignment: .leading, spacing: 2) {
                Text(trusted ? "Restart Wintry to see the Dock" : "Dock lights need Accessibility access")
                    .font(.callout.weight(.medium))
                Text(trusted ? "macOS hands the new permission to Wintry after a restart."
                             : "Wintry reads the Dock's position and size, nothing else.")
                    .font(.caption).foregroundStyle(.secondary)
            }
            Spacer()
            if trusted {
                Button("Restart") { AppRelauncher.relaunch() }
            } else {
                Button("Allow…") {
                    DockLocator.requestAccess()
                    DockLocator.openAccessibilitySettings()
                }
            }
        }
        .padding(12)
        .background(.regularMaterial, in: .rect(cornerRadius: 11, style: .continuous))
        .padding(.horizontal, 20)
        .padding(.top, 12)
    }
}

// MARK: - Pointer

private struct PointerPane: View {
    @Binding var pointer: PointerSettings

    var body: some View {
        Form {
            Section {
                PaneHeader(pane: .pointer, subtitle: "A trail that follows the pointer while it moves.",
                           isOn: $pointer.enabled)
            }
            Section {
                Picker("Effect", selection: $pointer.effect) {
                    ForEach(PointerEffect.allCases) { effect in
                        Label(effect.title, systemImage: effect.symbol).tag(effect)
                    }
                }
                .pickerStyle(.inline)
                SliderRow(title: "Intensity", value: $pointer.intensity, low: "sparkle", high: "sparkles")
            } footer: {
                Text("Runs only while the pointer moves and stops drawing when it rests.")
                    .font(.caption).foregroundStyle(.secondary)
            }
            .disabled(!pointer.enabled)
        }
    }
}

private extension PointerEffect {
    var symbol: String {
        switch self {
        case .snowfall: "snowflake"
        case .sparkles: "sparkles"
        case .confetti: "party.popper"
        case .comet: "moon.stars"
        }
    }
}

// MARK: - Shortcuts

private struct ShortcutsPane: View {
    var body: some View {
        Form {
            Section {
                PaneHeader(pane: .shortcuts, subtitle: "Work from anywhere, even when Wintry is in the background.")
            }
            Section {
                KeyboardShortcuts.Recorder("Snow on or off", name: .toggleSnow)
                KeyboardShortcuts.Recorder("Lights on or off", name: .toggleLights)
                KeyboardShortcuts.Recorder("Pause everything", name: .pauseAll)
            } footer: {
                Text("Click a field and press the new combination. Delete clears it.")
                    .font(.caption).foregroundStyle(.secondary)
            }
        }
    }
}

// MARK: - About

private struct AboutPane: View {
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    private var version: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "dev"
    }

    private var build: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleVersion") as? String ?? "–"
    }

    private let repo = URL(string: "https://github.com/jx-grxf/wintry")!

    var body: some View {
        VStack(spacing: 0) {
            ZStack {
                AboutSnow(paused: reduceMotion)
                VStack(spacing: 10) {
                    Image(nsImage: NSApp.applicationIconImage)
                        .resizable()
                        .interpolation(.high)
                        .frame(width: 128, height: 128)
                        .shadow(color: .black.opacity(0.35), radius: 18, y: 8)
                    Text("Wintry").font(.system(size: 30, weight: .bold, design: .rounded))
                    Text("Version \(version) (\(build))")
                        .font(.callout.monospacedDigit())
                        .foregroundStyle(.secondary)
                        .textSelection(.enabled)
                }
            }
            .frame(height: 300)

            Text("Snow, string lights and pointer effects for the Mac desktop,\ndrawn on the GPU at your display's refresh rate.")
                .multilineTextAlignment(.center)
                .foregroundStyle(.secondary)
                .padding(.bottom, 22)

            HStack(spacing: 10) {
                Link(destination: repo) {
                    Label("Source Code", systemImage: "chevron.left.forwardslash.chevron.right")
                }
                Link(destination: repo.appending(path: "releases")) {
                    Label("Releases", systemImage: "shippingbox")
                }
                Link(destination: repo.appending(path: "issues/new")) {
                    Label("Report an Issue", systemImage: "exclamationmark.bubble")
                }
            }
            .buttonStyle(.bordered)
            .controlSize(.large)

            Spacer()

            Text("Free and open source under the MIT License · Made in Austria by Johannes Grof")
                .font(.caption)
                .foregroundStyle(.tertiary)
                .padding(.bottom, 18)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

/// A few slow flakes behind the icon.
private struct AboutSnow: View {
    let paused: Bool

    var body: some View {
        TimelineView(.animation(minimumInterval: 1.0 / 60, paused: paused)) { context in
            Canvas { ctx, size in
                let t = context.date.timeIntervalSinceReferenceDate.truncatingRemainder(dividingBy: 100_000)
                for i in 0..<70 {
                    let s = Double(i)
                    let depth = frac(s * 0.618)
                    let span = size.height + 20
                    let y = frac(s * 0.377 + t * (10 + 30 * depth) / span) * span - 10
                    let x = frac(s * 0.7548) * size.width + sin(t * 0.5 + s) * 10
                    let d = 2 + 4 * depth
                    ctx.fill(Path(ellipseIn: CGRect(x: x - d / 2, y: y - d / 2, width: d, height: d)),
                             with: .color(.primary.opacity(0.12 + 0.25 * depth)))
                }
            }
        }
        .mask(LinearGradient(colors: [.clear, .black, .black, .clear], startPoint: .top, endPoint: .bottom))
        .accessibilityHidden(true)
    }

    private func frac(_ v: Double) -> Double { v - v.rounded(.down) }
}
