import SwiftUI

struct MenuContent: View {
    @Bindable var model: AppModel
    @Environment(\.openSettings) private var openSettings
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            header
                .padding(.horizontal, 16)
                .padding(.top, 14)
                .padding(.bottom, 12)

            LazyVGrid(columns: [GridItem(.flexible(), spacing: 8), GridItem(.flexible(), spacing: 8)], spacing: 8) {
                FeatureTile(title: "Snow", symbol: "snowflake", isOn: $model.settings.snow.enabled)
                FeatureTile(title: "Menu Bar Lights", symbol: "lightbulb.2", isOn: $model.settings.menuBarLights.enabled)
                FeatureTile(title: "Dock Lights", symbol: "dock.rectangle", isOn: dockLights,
                            note: model.settings.dockLights.enabled && !dockAccess ? "Needs access" : nil)
                FeatureTile(title: "Pointer", symbol: "sparkles", isOn: $model.settings.pointer.enabled)
            }
            .glassGroup(spacing: 8)
            .padding(.horizontal, 12)
            .disabled(model.isPaused)
            .opacity(model.isPaused ? 0.45 : 1)

            NewYearRow(model: model)
                .padding(.horizontal, 12)
                .padding(.top, 8)

            VStack(alignment: .leading, spacing: 12) {
                VStack(alignment: .leading, spacing: 4) {
                    Text("Snowfall").font(.caption).foregroundStyle(.secondary)
                    Slider(value: $model.settings.snow.amount, in: 0...1) {
                        EmptyView()
                    } minimumValueLabel: {
                        Image(systemName: "snowflake").imageScale(.small).foregroundStyle(.secondary)
                    } maximumValueLabel: {
                        Image(systemName: "cloud.snow.fill").imageScale(.small).foregroundStyle(.secondary)
                    }
                    .disabled(!model.settings.snow.enabled || model.isPaused)
                }
                VStack(alignment: .leading, spacing: 6) {
                    Text("Light colours").font(.caption).foregroundStyle(.secondary)
                    PaletteRow(selection: palette)
                }
                .disabled(model.isPaused)
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 14)

            Divider()

            HStack(spacing: 4) {
                Toggle(isOn: $model.isPaused) {
                    Label(model.isPaused ? "Paused" : "Pause", systemImage: model.isPaused ? "play.fill" : "pause.fill")
                }
                .toggleStyle(.button)
                .buttonStyle(.borderless)
                .help("Hide everything without changing your settings")

                Spacer()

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
            .padding(.horizontal, 14)
            .padding(.vertical, 10)
        }
        .frame(width: 340)
        .background(MenuBarSnap())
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

    private var dockAccess: Bool { model.dockAccessGranted }

    private var dockLights: Binding<Bool> {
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

    /// One palette for both strings from the menu; Settings can still set them apart.
    private var palette: Binding<LightPalette> {
        Binding {
            model.settings.menuBarLights.palette
        } set: { value in
            model.settings.menuBarLights.palette = value
            model.settings.dockLights.palette = value
        }
    }
}

private struct FeatureTile: View {
    let title: String
    let symbol: String
    @Binding var isOn: Bool
    var note: String?
    @State private var hovering = false

    var body: some View {
        Button {
            isOn.toggle()
        } label: {
            VStack(alignment: .leading, spacing: 8) {
                Image(systemName: symbol)
                    .font(.system(size: 15, weight: .medium))
                    .foregroundStyle(isOn ? Color.white : Color.secondary)
                    .frame(width: 28, height: 28)
                    .background(isOn ? Color.accentColor : Color.primary.opacity(0.08), in: .circle)
                VStack(alignment: .leading, spacing: 1) {
                    Text(title).font(.callout.weight(.medium)).lineLimit(1)
                    if let note {
                        Label(note, systemImage: "exclamationmark.triangle.fill")
                            .font(.caption)
                            .foregroundStyle(.orange)
                            .labelStyle(.titleAndIcon)
                    } else {
                        Text(isOn ? "On" : "Off").font(.caption).foregroundStyle(.secondary)
                    }
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(10)
            .modifier(TileBackground(isOn: isOn, hovering: hovering))
            .contentShape(.rect(cornerRadius: 14, style: .continuous))
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        .animation(.snappy(duration: 0.16), value: hovering)
        .animation(.snappy(duration: 0.2), value: isOn)
        .accessibilityLabel(title)
        .accessibilityValue(note ?? (isOn ? "On" : "Off"))
        .accessibilityAddTraits(.isToggle)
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
