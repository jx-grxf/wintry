import AppKit
import KeyboardShortcuts
import Observation
import ServiceManagement

extension KeyboardShortcuts.Name {
    static let toggleSnow = Self("toggleSnow", default: .init(.s, modifiers: [.control, .option, .command]))
    static let toggleLights = Self("toggleLights", default: .init(.l, modifiers: [.control, .option, .command]))
    static let pauseAll = Self("pauseAll", default: .init(.p, modifiers: [.control, .option, .command]))
}

@MainActor
@Observable
final class AppModel {
    static let shared = AppModel()

    var settings: WintrySettings {
        didSet {
            guard settings != oldValue else { return }
            settings.save()
            push()
        }
    }

    /// Hides everything without touching the saved settings.
    var isPaused = false {
        didSet { if isPaused != oldValue { push() } }
    }

    var launchAtLogin: Bool {
        get { SMAppService.mainApp.status == .enabled }
        set {
            do {
                if newValue { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
            } catch {
                launchAtLoginError = error.localizedDescription
            }
        }
    }
    var launchAtLoginError: String?

    /// Polled while the app runs; macOS posts no notification when the
    /// Accessibility grant changes.
    private(set) var dockAccessGranted = DockLocator.isTrusted
    private var accessTimer: Timer?

    private let overlays = OverlayManager()
    private let power = PowerMonitor()
    private var started = false

    private init() {
        settings = WintrySettings.load()
    }

    var effectiveSettings: WintrySettings {
        guard isPaused else { return settings }
        var s = settings
        s.snow.enabled = false
        s.menuBarLights.enabled = false
        s.dockLights.enabled = false
        s.pointer.enabled = false
        return s
    }

    func start() {
        guard !started else { return }
        started = true
        let effective = effectiveSettings
        SharedState.shared.update { $0.settings = effective }
        power.start()
        overlays.start(with: effective)
        if settings.dockLights.enabled && !DockLocator.isTrusted {
            DockLocator.requestAccess()
        }

        accessTimer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                let trusted = DockLocator.isTrusted
                if self?.dockAccessGranted != trusted { self?.dockAccessGranted = trusted }
            }
        }

        KeyboardShortcuts.onKeyUp(for: .toggleSnow) { [weak self] in self?.settings.snow.enabled.toggle() }
        KeyboardShortcuts.onKeyUp(for: .toggleLights) { [weak self] in
            guard let self else { return }
            let on = !(settings.menuBarLights.enabled || settings.dockLights.enabled)
            settings.menuBarLights.enabled = on
            if !on { settings.dockLights.enabled = false }
        }
        KeyboardShortcuts.onKeyUp(for: .pauseAll) { [weak self] in self?.isPaused.toggle() }
    }

    private func push() {
        let effective = effectiveSettings
        SharedState.shared.update { $0.settings = effective }
        power.refresh()
        overlays.apply(effective)
    }

    func resetToDefaults() {
        settings = WintrySettings()
    }
}
