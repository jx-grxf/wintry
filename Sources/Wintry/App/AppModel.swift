import AppKit
import KeyboardShortcuts
import Observation
import ServiceManagement

extension KeyboardShortcuts.Name {
    static let toggleSnow = Self("toggleSnow", default: .init(.s, modifiers: [.control, .option, .command]))
    static let toggleLights = Self("toggleLights", default: .init(.l, modifiers: [.control, .option, .command]))
    static let pauseAll = Self("pauseAll", default: .init(.p, modifiers: [.control, .option, .command]))
    static let fireworks = Self("fireworks", default: .init(.f, modifiers: [.control, .option, .command]))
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

    /// When the running fireworks show ends; drives the button in the panel.
    private(set) var fireworksUntil: Date?
    private var midnightTimer: Timer?
    private var fireworksEndTimer: Timer?

    private let overlays = OverlayManager()
    private let power = PowerMonitor()
    private var started = false

    private init() {
        settings = WintrySettings.load()
    }

    /// A snowstorm from Shortcuts overrides the snow without being saved, so
    /// quitting during one never leaves the user's settings in blizzard mode.
    private(set) var snowstormUntil: Date?
    private var snowstormTimer: Timer?

    func startSnowstorm(minutes: Double) {
        isPaused = false
        snowstormUntil = Date().addingTimeInterval(minutes * 60)
        snowstormTimer?.invalidate()
        snowstormTimer = Timer.scheduledTimer(withTimeInterval: minutes * 60, repeats: false) { [weak self] _ in
            MainActor.assumeIsolated {
                self?.snowstormUntil = nil
                self?.push()
            }
        }
        push()
    }

    var effectiveSettings: WintrySettings {
        var s = settings
        if snowstormUntil != nil {
            s.snow.enabled = true
            s.snow.amount = 0.95
            s.snow.fallSpeed = 0.8
            s.snow.wind = 0.65
            s.snow.flakeSize = max(s.snow.flakeSize, 0.4)
        }
        guard isPaused else { return s }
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
        _ = Updater.shared
        WelcomePresenter.showIfFirstLaunch()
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
        KeyboardShortcuts.onKeyUp(for: .fireworks) { [weak self] in
            guard let self else { return }
            isShowingFireworks ? stopFireworks() : launchFireworks(duration: 30)
        }

        scheduleMidnight()
        let center = NSWorkspace.shared.notificationCenter
        center.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.scheduleMidnight() }
        }
        NotificationCenter.default.addObserver(forName: .NSSystemClockDidChange, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.scheduleMidnight() }
        }
    }

    var isShowingFireworks: Bool { fireworksUntil.map { $0 > .now } ?? false }

    func launchFireworks(duration: Double? = nil) {
        let length = duration ?? settings.newYear.showLength
        overlays.launchFireworks(duration: length, intensity: settings.newYear.intensity,
                                 fullScreen: settings.showInFullScreenApps)
        fireworksUntil = Date().addingTimeInterval(length)
        fireworksEndTimer?.invalidate()
        fireworksEndTimer = Timer.scheduledTimer(withTimeInterval: length, repeats: false) { [weak self] _ in
            MainActor.assumeIsolated { self?.fireworksUntil = nil }
        }
    }

    func stopFireworks() {
        overlays.stopFireworks()
        fireworksEndTimer?.invalidate()
        fireworksUntil = nil
    }

    private func scheduleMidnight() {
        midnightTimer?.invalidate()
        let midnight = NewYear.nextMidnight()
        let timer = Timer(fire: midnight, interval: 0, repeats: false) { [weak self] _ in
            MainActor.assumeIsolated { self?.midnightReached(midnight) }
        }
        timer.tolerance = 0.2
        RunLoop.main.add(timer, forMode: .common)
        midnightTimer = timer
    }

    private func midnightReached(_ midnight: Date) {
        // A Mac that slept through midnight fires the timer on wake; a show
        // hours later would be a surprise, not a celebration.
        let late = Date().timeIntervalSince(midnight)
        if settings.newYear.fireworksAtMidnight, !isPaused, late < 15 * 60 {
            launchFireworks()
        }
        scheduleMidnight()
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
