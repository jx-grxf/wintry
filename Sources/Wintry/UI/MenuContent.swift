import SwiftUI

enum MenuFeature: String, CaseIterable, Identifiable {
    case snow, menuBarLights, dockLights, pointer
    var id: String { rawValue }

    var title: String {
        switch self {
        case .snow: "Snow"
        case .menuBarLights: "Menu Bar Lights"
        case .dockLights: "Dock Lights"
        case .pointer: "Pointer"
        }
    }

    var symbol: String {
        switch self {
        case .snow: "snowflake"
        case .menuBarLights: "lightbulb.2"
        case .dockLights: "dock.rectangle"
        case .pointer: "sparkles"
        }
    }
}

struct MenuContent: View {
    @Bindable var model: AppModel
    @Environment(\.openSettings) private var openSettings
    @Environment(\.dismiss) private var dismiss
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @AppStorage("menu.selected") private var selected = MenuFeature.snow
    private let monitor = ResourceMonitor.shared

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            header
                .padding(.horizontal, 16)
                .padding(.top, 14)
                .padding(.bottom, 12)

            VStack(spacing: 8) {
                LazyVGrid(columns: [GridItem(.flexible(), spacing: 8), GridItem(.flexible(), spacing: 8)], spacing: 8) {
                    ForEach(MenuFeature.allCases) { feature in
                        FeatureTile(feature: feature, isOn: binding(for: feature), value: value(for: feature),
                                    warning: warning(for: feature), isSelected: selected == feature) {
                            selected = feature
                        }
                    }
                }
                .glassGroup(spacing: 8)

                QuickControls(feature: selected, settings: $model.settings)
                    .disabled(!binding(for: selected).wrappedValue)
                    .padding(12)
                    .frame(maxWidth: .infinity, minHeight: 118, alignment: .topLeading)
                    .cardBackground(radius: 14)
                    .animation(reduceMotion ? nil : .snappy(duration: 0.22), value: selected)

                NewYearRow(model: model)
            }
            .padding(.horizontal, 12)
            .padding(.bottom, 12)
            .disabled(model.isPaused)
            .opacity(model.isPaused ? 0.45 : 1)

            Divider()

            footer
                .padding(.horizontal, 14)
                .padding(.vertical, 10)
        }
        .frame(width: 360)
        .background(MenuBarSnap())
        .onAppear { monitor.begin() }
        .onDisappear { monitor.end() }
    }

    private var header: some View {
        HStack(spacing: 10) {
            Image(nsImage: NSApp.applicationIconImage)
                .resizable()
                .interpolation(.high)
                .frame(width: 32, height: 32)
            VStack(alignment: .leading, spacing: 1) {
                Text("Wintry").font(.headline)
                Text(status).font(.caption).foregroundStyle(.secondary)
            }
        }
    }

    private var footer: some View {
        HStack(spacing: 4) {
            Toggle(isOn: $model.isPaused) {
                Label(model.isPaused ? "Paused" : "Pause", systemImage: model.isPaused ? "play.fill" : "pause.fill")
            }
            .toggleStyle(.button)
            .buttonStyle(.borderless)
            .help("Hide everything without changing your settings")

            Spacer()

            if let usage = monitor.usage {
                Text("\(usage.frameRate) Hz · \(usage.cpuText) · \(usage.memoryText)")
                    .font(.caption.monospacedDigit())
                    .foregroundStyle(.secondary)
                    .help("Frame rate, CPU and memory Wintry uses right now")
                    .accessibilityLabel("\(usage.frameRate) hertz, \(usage.cpuText) CPU, \(usage.memoryText) memory")
                    .padding(.trailing, 6)
            }

            Button {
                dismiss()
                SettingsPresenter.willOpen()
                openSettings()
                SettingsPresenter.bringToFront()
            } label: {
                Image(systemName: "gearshape")
            }
            .buttonStyle(.borderless)
            .help("Settings")
            .accessibilityLabel("Settings")
            .keyboardShortcut(",")

            Button {
                NSApp.terminate(nil)
            } label: {
                Image(systemName: "power")
            }
            .buttonStyle(.borderless)
            .help("Quit Wintry")
            .accessibilityLabel("Quit Wintry")
            .keyboardShortcut("q")
        }
        .font(.callout)
    }

    private var status: String {
        if model.isPaused { return "Paused" }
        let s = model.settings
        var parts: [String] = []
        if s.snow.enabled { parts.append("Snowing") }
        let lights = [s.menuBarLights.enabled, s.dockLights.enabled].filter { $0 }.count
        if lights > 0 { parts.append(lights == 1 ? "1 light string" : "\(lights) light strings") }
        if s.pointer.enabled { parts.append(s.pointer.effect.title) }
        return parts.isEmpty ? "Everything is off" : parts.joined(separator: " · ")
    }

    private func binding(for feature: MenuFeature) -> Binding<Bool> {
        switch feature {
        case .snow: $model.settings.snow.enabled
        case .menuBarLights: $model.settings.menuBarLights.enabled
        case .pointer: $model.settings.pointer.enabled
        case .dockLights:
            Binding {
                model.settings.dockLights.enabled
            } set: { on in
                model.settings.dockLights.enabled = on
                if on && !DockLocator.isTrusted {
                    DockLocator.requestAccess()
                    DockLocator.openAccessibilitySettings()
                }
            }
        }
    }

    private func value(for feature: MenuFeature) -> String {
        let s = model.settings
        guard binding(for: feature).wrappedValue else { return "Off" }
        switch feature {
        case .snow:
            return SnowPreset.allCases.first { $0.matches(s.snow) }?.title
                ?? (s.snow.amount < 0.2 ? "Light" : s.snow.amount < 0.55 ? "Moderate" : "Heavy")
        case .menuBarLights: return s.menuBarLights.pattern.title
        case .dockLights: return s.dockLights.pattern.title
        case .pointer: return s.pointer.effect.title
        }
    }

    private func warning(for feature: MenuFeature) -> String? {
        feature == .dockLights && model.settings.dockLights.enabled && !model.dockAccessGranted ? "Needs access" : nil
    }
}

/// Click the symbol to switch a feature; click the tile to show its controls
/// below, as in Control Center.
private struct FeatureTile: View {
    let feature: MenuFeature
    @Binding var isOn: Bool
    let value: String
    let warning: String?
    let isSelected: Bool
    let select: () -> Void
    @State private var hovering = false

    var body: some View {
        ZStack(alignment: .topLeading) {
            Button(action: select) {
                VStack(alignment: .leading, spacing: 1) {
                    Spacer().frame(height: 36)
                    Text(feature.title).font(.callout.weight(.medium)).lineLimit(1)
                    if let warning {
                        Label(warning, systemImage: "exclamationmark.triangle.fill")
                            .font(.caption)
                            .foregroundStyle(.orange)
                    } else {
                        Text(value).font(.caption).foregroundStyle(.secondary).lineLimit(1)
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(10)
                .contentShape(.rect(cornerRadius: 14, style: .continuous))
            }
            .buttonStyle(.plain)
            .accessibilityLabel("\(feature.title) controls")
            .accessibilityValue(warning ?? value)
            .accessibilityAddTraits(isSelected ? .isSelected : [])

            Button {
                isOn.toggle()
                if isOn { select() }
            } label: {
                Image(systemName: feature.symbol)
                    .font(.system(size: 15, weight: .medium))
                    .foregroundStyle(isOn ? Color.white : Color.secondary)
                    .frame(width: 30, height: 30)
                    .background(isOn ? Color.accentColor : Color.primary.opacity(0.08), in: .circle)
                    .contentShape(.circle)
            }
            .buttonStyle(.plain)
            .padding(10)
            .help(isOn ? "Turn \(feature.title) off" : "Turn \(feature.title) on")
            .accessibilityLabel(feature.title)
            .accessibilityValue(isOn ? "On" : "Off")
            .accessibilityAddTraits(.isToggle)
        }
        // Inside the glass: Liquid Glass draws over overlays added after it.
        // Neutral, so it shows on the accent-tinted tile of a feature that is on.
        .overlay {
            RoundedRectangle(cornerRadius: 14, style: .continuous)
                .strokeBorder(isSelected ? Color.primary.opacity(0.55) : .clear, lineWidth: 1.5)
        }
        .modifier(TileBackground(isOn: isOn, hovering: hovering))
        .onHover { hovering = $0 }
        .animation(.snappy(duration: 0.16), value: hovering)
        .animation(.snappy(duration: 0.2), value: isOn)
        .animation(.snappy(duration: 0.16), value: isSelected)
    }
}

private struct TileBackground: ViewModifier {
    let isOn: Bool
    let hovering: Bool

    func body(content: Content) -> some View {
        if #available(macOS 26, *) {
            content.glassEffect(.regular.tint(isOn ? Color.accentColor.opacity(0.22) : nil).interactive(),
                                in: .rect(cornerRadius: 14, style: .continuous))
        } else {
            content.background(Color.primary.opacity(hovering ? 0.09 : 0.05),
                               in: .rect(cornerRadius: 14, style: .continuous))
        }
    }
}

/// The few controls people reach for most, for the selected tile.
private struct QuickControls: View {
    let feature: MenuFeature
    @Binding var settings: WintrySettings

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            switch feature {
            case .snow: snow
            case .menuBarLights: lights($settings.menuBarLights)
            case .dockLights: lights($settings.dockLights)
            case .pointer: pointer
            }
        }
        .font(.callout)
        .transition(.opacity)
        .id(feature)
    }

    private var snowPreset: Binding<SnowPreset?> {
        Binding {
            SnowPreset.allCases.first { $0.matches(settings.snow) }
        } set: { preset in
            guard let v = preset?.values else { return }
            settings.snow.amount = v.amount
            settings.snow.flakeSize = v.size
            settings.snow.fallSpeed = v.speed
            settings.snow.wind = v.wind
        }
    }

    @ViewBuilder private var snow: some View {
        Picker("Preset", selection: snowPreset) {
            ForEach(SnowPreset.allCases) { Text($0.title).tag(Optional($0)) }
        }
        .pickerStyle(.segmented)
        .labelsHidden()
        QuickSlider(title: "Amount", value: $settings.snow.amount, low: "snowflake", high: "cloud.snow.fill")
        QuickSlider(title: "Wind", value: $settings.snow.wind, range: -1...1, low: "arrow.left", high: "arrow.right")
    }

    @ViewBuilder private func lights(_ lights: Binding<LightSettings>) -> some View {
        HStack(spacing: 8) {
            Picker("Style", selection: lights.style) {
                ForEach(LightStyle.allCases) { Text($0.title).tag($0) }
            }
            Picker("Pattern", selection: lights.pattern) {
                ForEach(LightPattern.allCases) { Text($0.title).tag($0) }
            }
        }
        .labelsHidden()
        .pickerStyle(.menu)
        PaletteRow(selection: lights.palette)
        QuickSlider(title: "Opacity", value: lights.opacity, range: 0.2...1, low: "circle.dotted", high: "circle.fill")
    }

    @ViewBuilder private var pointer: some View {
        Picker("Effect", selection: $settings.pointer.effect) {
            ForEach(PointerEffect.allCases) { Text($0.title).tag($0) }
        }
        .pickerStyle(.menu)
        .labelsHidden()
        .fixedSize()
        QuickSlider(title: "Intensity", value: $settings.pointer.intensity, low: "sparkle", high: "sparkles")
    }
}

private struct QuickSlider: View {
    let title: String
    @Binding var value: Double
    var range: ClosedRange<Double> = 0...1
    let low: String
    let high: String

    var body: some View {
        HStack(spacing: 8) {
            Text(title).foregroundStyle(.secondary).frame(width: 72, alignment: .leading)
            Slider(value: $value, in: range) {
                Text(title)
            } minimumValueLabel: {
                Image(systemName: low).imageScale(.small).foregroundStyle(.secondary)
            } maximumValueLabel: {
                Image(systemName: high).imageScale(.small).foregroundStyle(.secondary)
            }
            .labelsHidden()
        }
    }
}

/// Launches fireworks any time; counts down to midnight on New Year's Eve.
private struct NewYearRow: View {
    @Bindable var model: AppModel

    var body: some View {
        TimelineView(.periodic(from: .now, by: 1)) { context in
            HStack(spacing: 10) {
                Image(systemName: "fireworks")
                    .font(.system(size: 15, weight: .medium))
                    .foregroundStyle(.white)
                    .frame(width: 28, height: 28)
                    .background(Color.pink.gradient, in: .circle)
                VStack(alignment: .leading, spacing: 1) {
                    title(at: context.date)
                    Text(subtitle(at: context.date)).font(.caption).foregroundStyle(.secondary).lineLimit(1)
                }
                Spacer(minLength: 8)
                if model.isShowingFireworks {
                    Button("Stop") { model.stopFireworks() }
                        .glassButton()
                } else {
                    Button("Launch") { model.launchFireworks(duration: 30) }
                        .glassButton()
                        .help("A 30-second show over every screen")
                }
            }
            .padding(10)
            .cardBackground(radius: 14)
        }
    }

    @ViewBuilder
    private func title(at now: Date) -> some View {
        if model.settings.newYear.showCountdown, let target = NewYear.countdownTarget(now: now) {
            Text(Self.countdown(target.timeIntervalSince(now)))
                .font(.callout.weight(.semibold).monospacedDigit())
                .contentTransition(.numericText(countsDown: true))
                .accessibilityLabel("\(Self.countdown(target.timeIntervalSince(now))) until midnight")
        } else if NewYear.isCelebrating(now: now) {
            Text("Happy New Year \(String(NewYear.year(of: now)))!").font(.callout.weight(.medium))
        } else {
            Text("Fireworks").font(.callout.weight(.medium))
        }
    }

    private func subtitle(at now: Date) -> String {
        if model.isShowingFireworks { return "Show is running" }
        if model.settings.newYear.showCountdown, let target = NewYear.countdownTarget(now: now) {
            return "until \(String(NewYear.year(of: target)))"
                + (model.settings.newYear.fireworksAtMidnight ? ", then fireworks" : "")
        }
        return model.settings.newYear.fireworksAtMidnight ? "Automatic at midnight, Dec 31" : "Launch a show any time"
    }

    static func countdown(_ seconds: TimeInterval) -> String {
        let total = max(0, Int(seconds.rounded(.up)))
        return String(format: "%02d:%02d:%02d", total / 3600, total % 3600 / 60, total % 60)
    }
}

/// macOS leaves a gap between the menu bar and a MenuBarExtra window, which
/// shows the light string through it. This pulls the panel up to the menu bar.
struct MenuBarSnap: NSViewRepresentable {
    func makeNSView(context: Context) -> SnapView { SnapView() }
    func updateNSView(_ nsView: SnapView, context: Context) {}

    final class SnapView: NSView {
        private var observers: [NSObjectProtocol] = []

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            observers.forEach(NotificationCenter.default.removeObserver)
            observers = []
            guard let window else { return }
            snap(window)
            for name in [NSWindow.didBecomeKeyNotification, NSWindow.didMoveNotification, NSWindow.didResizeNotification] {
                observers.append(NotificationCenter.default.addObserver(forName: name, object: window, queue: .main) { [weak self] _ in
                    MainActor.assumeIsolated {
                        guard let window = self?.window else { return }
                        self?.snap(window)
                    }
                })
            }
        }

        private func snap(_ window: NSWindow) {
            guard let screen = window.screen ?? NSScreen.main else { return }
            let menuBarBottom = screen.visibleFrame.maxY
            // An auto-hidden menu bar reports no height; leave those alone.
            guard menuBarBottom < screen.frame.maxY - 1 else { return }
            let top = menuBarBottom - 1
            guard abs(window.frame.maxY - top) > 0.5 else { return }
            window.setFrameTopLeftPoint(NSPoint(x: window.frame.minX, y: top))
        }
    }
}
