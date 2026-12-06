import Combine
import KeyboardShortcuts
import SwiftUI

enum Pane: String, CaseIterable, Identifiable {
    case general, snow, menuBar, dock, pointer, newYear, energy, shortcuts, about
    var id: String { rawValue }

    var title: String {
        switch self {
        case .general: "General"
        case .snow: "Snow"
        case .menuBar: "Menu Bar"
        case .dock: "Dock"
        case .pointer: "Pointer"
        case .newYear: "New Year"
        case .energy: "Energy"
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
        case .newYear: "fireworks"
        case .energy: "bolt.fill"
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
        case .newYear: .pink
        case .energy: .teal
        }
    }
}

struct SettingsView: View {
    @Bindable var model: AppModel
    @AppStorage("settings.pane") private var pane = Pane.snow

    var body: some View {
        NavigationSplitView {
            List(selection: selection) {
                SidebarHeader()
                    .listRowSeparator(.hidden)
                ForEach(Pane.allCases) { pane in
                Label {
                    Text(pane.title)
                } icon: {
                    Image(systemName: pane.symbol)
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(.white)
                        .frame(width: 20, height: 20)
                        .background(pane.tint.gradient, in: .rect(cornerRadius: 5, style: .continuous))
                }
                .tag(pane)
                }
            }
            .navigationSplitViewColumnWidth(210)
            .toolbar(removing: .sidebarToggle)
        } detail: {
            content(for: pane)
                .formStyle(.grouped)
                .scrollContentBackground(.hidden)
                .navigationTitle(pane.title)
                .hidingToolbarTitle()
        }
        .frame(width: 780, height: 620)
        .onReceive(NotificationCenter.default.publisher(for: .wintryShowPane)) { note in
            if let target = note.object as? Pane { pane = target }
        }
    }

    /// List selection is optional; a click on empty space must not blank the pane.
    private var selection: Binding<Pane?> {
        Binding { pane } set: { if let new = $0 { pane = new } }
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
        case .newYear: NewYearPane(model: model)
        case .energy: EnergyPane(model: model)
        case .shortcuts: ShortcutsPane()
        case .about: AboutPane()
        }
    }
}

extension Notification.Name {
    static let wintryShowPane = Notification.Name("wintry.showPane")
}

extension Bundle {
    var shortVersion: String {
        object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "dev"
    }
}

// MARK: - Building blocks

private struct SidebarHeader: View {
    var body: some View {
        HStack(spacing: 10) {
            Image(nsImage: NSApp.applicationIconImage)
                .resizable()
                .interpolation(.high)
                .frame(width: 36, height: 36)
            VStack(alignment: .leading, spacing: 0) {
                Text("Wintry").font(.headline)
                Text("Version \(Bundle.main.shortVersion)").font(.caption).foregroundStyle(.secondary)
            }
        }
        .padding(.vertical, 6)
        .selectionDisabled()
        .accessibilityElement(children: .combine)
    }
}

private extension View {
    /// The pane header already names the pane; the toolbar repeats it otherwise.
    @ViewBuilder
    func hidingToolbarTitle() -> some View {
        if #available(macOS 15, *) {
            self.toolbar(removing: .title)
        } else {
            self
        }
    }
}

private struct PaneHeader: View {
    let pane: Pane
    let subtitle: String
    var isOn: Binding<Bool>?

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: pane.symbol)
                .font(.system(size: 22, weight: .semibold))
                .foregroundStyle(.white)
                .frame(width: 46, height: 46)
                .background(pane.tint.gradient, in: .rect(cornerRadius: 12, style: .continuous))
                .shadow(color: pane.tint.opacity(0.35), radius: 6, y: 3)
            VStack(alignment: .leading, spacing: 2) {
                Text(pane.title).font(.title2.weight(.bold))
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

/// The few controls most people change stay in view; the rest folds away.
private struct MoreOptionsToggle: View {
    @Binding var expanded: Bool
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        Section {
            Button {
                withAnimation(reduceMotion ? nil : .snappy(duration: 0.22)) { expanded.toggle() }
            } label: {
                HStack {
                    Text(expanded ? "Fewer Options" : "More Options")
                    Spacer()
                    Image(systemName: "chevron.down")
                        .rotationEffect(.degrees(expanded ? 180 : 0))
                        .foregroundStyle(.secondary)
                }
                .contentShape(.rect)
            }
            .buttonStyle(.plain)
            .accessibilityValue(expanded ? "Expanded" : "Collapsed")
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
                PaneHeader(pane: .general, subtitle: "Startup, full-screen apps, updates and permissions.")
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
            if Updater.shared.isAvailable {
                Section("Updates") {
                    Toggle(isOn: Bindable(Updater.shared).automaticallyChecks) {
                        Explained(title: "Check for updates automatically",
                                  detail: "Wintry asks before it installs anything.")
                    }
                    .toggleStyle(.switch)
                    LabeledContent {
                        Button("Check Now") { Updater.shared.checkForUpdates() }
                            .disabled(!Updater.shared.canCheckForUpdates)
                    } label: {
                        Explained(title: "Version \(Bundle.main.shortVersion)",
                                  detail: "Updates come from the GitHub releases.")
                    }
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
                LabeledContent {
                    Button("Show Welcome") { WelcomePresenter.show() }
                } label: {
                    Explained(title: "Welcome tour", detail: "The short introduction from the first launch.")
                }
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

enum SnowPreset: String, CaseIterable, Identifiable {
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
    @AppStorage("settings.more.snow") private var more = false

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
                SliderRow(title: "Wind", value: $snow.wind, range: -1...1, low: "arrow.left", high: "arrow.right")
                Toggle(isOn: $snow.settleOnWindows) {
                    Explained(title: "Settle on windows", detail: "Snow piles up on top of windows and slides off when you move them.")
                }
                .toggleStyle(.switch)
                .disabled(snow.placement == .desktop)
            }
            .disabled(!snow.enabled)
            MoreOptionsToggle(expanded: $more)
            if more {
                Section("Look") {
                    SliderRow(title: "Flake size", value: $snow.flakeSize, low: "circle.fill", high: "circle.fill")
                    SliderRow(title: "Fall speed", value: $snow.fallSpeed, low: "tortoise", high: "hare")
                    Toggle(isOn: $snow.capMenuBar) {
                        Explained(title: "Snow on the menu bar", detail: "A ragged layer of snow with icicles along the top of each screen.")
                    }
                    .toggleStyle(.switch)
                }
                .disabled(!snow.enabled)
                Section {
                    Toggle(isOn: $snow.settleAtBottom) {
                        Explained(title: "Settle at the bottom of the screen", detail: "Sweep it away with the pointer.")
                    }
                    .toggleStyle(.switch)
                    SliderRow(title: "Pointer pushes snow", value: $snow.repelStrength, low: "hand.raised", high: "wind")
                    Picker("Placement", selection: $snow.placement) {
                        ForEach(OverlayPlacement.allCases) { Text($0.title).tag($0) }
                    }
                } header: {
                    Text("Behaviour")
                } footer: {
                    Label("Shake the pointer left and right to whip up a flurry.", systemImage: "sparkles")
                        .font(.caption).foregroundStyle(.secondary)
                }
                .disabled(!snow.enabled)
            }
        }
    }
}

// MARK: - Lights

private struct LightsPane: View {
    @Binding var lights: LightSettings
    let pane: Pane
    let subtitle: String
    @AppStorage("settings.more.lights") private var more = false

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
                LabeledContent("Colours") {
                    PaletteRow(selection: $lights.palette)
                }
                Picker("Pattern", selection: $lights.pattern) {
                    ForEach(LightPattern.allCases) { Text($0.title).tag($0) }
                }
                SliderRow(title: "Opacity", value: $lights.opacity, low: "circle.dotted", high: "circle.fill")
            }
            MoreOptionsToggle(expanded: $more)
            if more {
                Section("Details") {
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
                }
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
                PointerPreview(settings: pointer)
                    .listRowInsets(EdgeInsets(top: 6, leading: 10, bottom: 10, trailing: 10))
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
        case .fireworks: "fireworks"
        }
    }
}

// MARK: - Energy

private struct EnergyPane: View {
    @Bindable var model: AppModel
    @State private var saving = SharedState.shared.read().power.saving
    private let monitor = ResourceMonitor.shared
    private let poll = Timer.publish(every: 2, on: .main, in: .common).autoconnect()

    var body: some View {
        Form {
            Section {
                PaneHeader(pane: .energy, subtitle: "What Wintry uses right now, and how to make it use less.")
            }
            Section {
                LabeledContent("Frame rate", value: monitor.usage.map { "\($0.frameRate) Hz" } ?? "…")
                LabeledContent("CPU", value: monitor.usage?.cpuText ?? "…")
                LabeledContent("Memory", value: monitor.usage?.memoryText ?? "…")
                LabeledContent("Power saving") {
                    Label(saving ? "On" : "Off", systemImage: saving ? "leaf.fill" : "leaf")
                        .foregroundStyle(saving ? Color.green : Color.secondary)
                }
            } header: {
                Text("Right now")
            } footer: {
                Text("Measured for Wintry alone. Memory includes a fixed share the graphics driver keeps for every app that draws with Metal.")
                    .font(.caption).foregroundStyle(.secondary)
            }
            .monospacedDigit()
            Section {
                Picker(selection: $model.settings.frameRate) {
                    ForEach(FrameRateLimit.allCases) { Text($0.title).tag($0) }
                } label: {
                    Explained(title: "Frame rate",
                              detail: "Falling snow looks smooth at 60 Hz and needs about half the CPU of 120 Hz.")
                }
                Picker(selection: $model.settings.powerSaving) {
                    ForEach(PowerMode.allCases) { Text($0.title).tag($0) }
                } label: {
                    Explained(title: "Save power", detail: "Halves the snow and caps the frame rate at 30 Hz.")
                }
            }
        }
        .onAppear { monitor.begin() }
        .onDisappear { monitor.end() }
        .onReceive(poll) { _ in saving = SharedState.shared.read().power.saving }
        .onChange(of: model.settings.powerSaving) { saving = SharedState.shared.read().power.saving }
    }
}

// MARK: - New Year

private struct NewYearPane: View {
    @Bindable var model: AppModel

    var body: some View {
        Form {
            Section {
                PaneHeader(pane: .newYear, subtitle: "Fireworks over the desktop when the year turns.")
                FireworksPreview(intensity: model.settings.newYear.intensity)
                    .listRowInsets(EdgeInsets(top: 6, leading: 10, bottom: 10, trailing: 10))
            }
            Section {
                Toggle(isOn: $model.settings.newYear.fireworksAtMidnight) {
                    Explained(title: "Fireworks at midnight",
                              detail: "A one-minute show over every screen at 0:00 on New Year's Day.")
                }
                Toggle(isOn: $model.settings.newYear.showCountdown) {
                    Explained(title: "Countdown on New Year's Eve",
                              detail: "The Wintry menu shows the time left until midnight.")
                }
            }
            .toggleStyle(.switch)
            Section {
                SliderRow(title: "Rockets", value: $model.settings.newYear.intensity, low: "sparkle", high: "fireworks")
                Picker("Length", selection: $model.settings.newYear.showLength) {
                    Text("30 seconds").tag(30.0)
                    Text("1 minute").tag(60.0)
                    Text("2 minutes").tag(120.0)
                    Text("5 minutes").tag(300.0)
                }
                LabeledContent {
                    if model.isShowingFireworks {
                        Button("Stop") { model.stopFireworks() }
                    } else {
                        Button("Launch Fireworks") { model.launchFireworks(duration: 15) }
                    }
                } label: {
                    Explained(title: "Try it now", detail: "A 15-second preview over every screen.")
                }
            } header: {
                Text("Show")
            } footer: {
                Text("The pointer has a fireworks effect too, under Pointer.")
                    .font(.caption).foregroundStyle(.secondary)
            }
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
                KeyboardShortcuts.Recorder("Launch fireworks", name: .fireworks)
            } footer: {
                Text("Click a field and press the new combination. Delete clears it.")
                    .font(.caption).foregroundStyle(.secondary)
            }
            Section {
                LabeledContent {
                    Button("Open Shortcuts") {
                        NSWorkspace.shared.open(URL(string: "shortcuts://")!)
                    }
                } label: {
                    Explained(title: "Shortcuts app",
                              detail: "Wintry adds actions to turn snow and lights on or off, start a snowstorm or launch fireworks.")
                }
            }
        }
    }
}

// MARK: - About

private struct AboutPane: View {
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    private var version: String { Bundle.main.shortVersion }

    private var build: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleVersion") as? String ?? "–"
    }

    private let repo = URL(string: "https://github.com/jx-grxf/wintry")!
    private let profile = URL(string: "https://github.com/jx-grxf")!

    var body: some View {
        VStack(spacing: 0) {
            ZStack {
                AboutSnow(paused: reduceMotion)
                VStack(spacing: 8) {
                    Image(nsImage: NSApp.applicationIconImage)
                        .resizable()
                        .interpolation(.high)
                        .frame(width: 136, height: 136)
                        .shadow(color: .black.opacity(0.35), radius: 22, y: 10)
                    Text("Wintry").font(.system(size: 34, weight: .bold, design: .rounded))
                    Text("Version \(version) (\(build))")
                        .font(.callout.monospacedDigit())
                        .foregroundStyle(.secondary)
                        .textSelection(.enabled)
                }
            }
            .frame(height: 300)

            Text("Snow, string lights and fireworks for the Mac desktop,\ndrawn on the GPU at your display's refresh rate.")
                .multilineTextAlignment(.center)
                .foregroundStyle(.secondary)
                .padding(.bottom, 20)

            HStack(spacing: 10) {
                Link(destination: repo) {
                    Label("Star on GitHub", systemImage: "star.fill")
                }
                .prominentGlassButton()
                if Updater.shared.isAvailable {
                    Button {
                        Updater.shared.checkForUpdates()
                    } label: {
                        Label("Check for Updates", systemImage: "arrow.down.circle")
                    }
                    .glassButton()
                    .disabled(!Updater.shared.canCheckForUpdates)
                }
            }
            .controlSize(.large)

            HStack(spacing: 18) {
                Link("Source Code", destination: repo)
                Link("Releases", destination: repo.appending(path: "releases"))
                Link("Report an Issue", destination: repo.appending(path: "issues/new"))
            }
            .font(.callout)
            .padding(.top, 16)

            Spacer()

            Link(destination: profile) {
                HStack(spacing: 8) {
                    Group {
                        // Bundled, so the About pane makes no network request.
                        if let url = Bundle.main.url(forResource: "author", withExtension: "png"),
                           let avatar = NSImage(contentsOf: url) {
                            Image(nsImage: avatar).resizable()
                        } else {
                            Image(systemName: "person.crop.circle.fill").resizable().foregroundStyle(.tertiary)
                        }
                    }
                    .frame(width: 22, height: 22)
                    .clipShape(.circle)
                    Text("Made in Austria by **Johannes Grof** · @jx-grxf")
                        .foregroundStyle(.secondary)
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 6)
                .cardBackground(radius: 20, interactive: true)
            }
            .buttonStyle(.plain)
            .help("github.com/jx-grxf")

            Text("Free and open source under the MIT License")
                .font(.caption)
                .foregroundStyle(.tertiary)
                .padding(.top, 10)
                .padding(.bottom, 18)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

/// A few slow flakes behind the icon.
struct AboutSnow: View {
    let paused: Bool
    var tint: Color = .primary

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
                             with: .color(tint.opacity(0.12 + 0.25 * depth)))
                }
            }
        }
        .mask(LinearGradient(colors: [.clear, .black, .black, .clear], startPoint: .top, endPoint: .bottom))
        .accessibilityHidden(true)
    }

    private func frac(_ v: Double) -> Double { v - v.rounded(.down) }
}
