import AppKit
import IOKit.ps

/// Decides when Wintry runs in power-saving mode (half the snow, 60 Hz cap)
/// and pauses everything while the displays sleep. Also passes on Reduce Motion.
@MainActor
final class PowerMonitor {
    private var timer: Timer?
    private var observers: [NSObjectProtocol] = []
    private var displaysAsleep = false

    func start() {
        let center = NSWorkspace.shared.notificationCenter
        observers.append(center.addObserver(forName: NSWorkspace.screensDidSleepNotification, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.displaysAsleep = true; self?.refresh() }
        })
        observers.append(center.addObserver(forName: NSWorkspace.screensDidWakeNotification, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.displaysAsleep = false; self?.refresh() }
        })
        observers.append(NotificationCenter.default.addObserver(forName: .NSProcessInfoPowerStateDidChange, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.refresh() }
        })
        observers.append(center.addObserver(forName: NSWorkspace.accessibilityDisplayOptionsDidChangeNotification,
                                            object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.refresh() }
        })
        timer = Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refresh() }
        }
        refresh()
    }

    func refresh() {
        let mode = SharedState.shared.read().settings.powerSaving
        let saving: Bool
        switch mode {
        case .never:
            saving = false
        case .always:
            saving = true
        case .onBattery:
            saving = Self.battery().onBattery || ProcessInfo.processInfo.isLowPowerModeEnabled
        case .onLowBattery:
            let battery = Self.battery()
            saving = ProcessInfo.processInfo.isLowPowerModeEnabled || (battery.onBattery && battery.level < 0.2)
        }
        let state = PowerState(saving: saving, displaysAsleep: displaysAsleep)
        let reduceMotion = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        SharedState.shared.update {
            $0.power = state
            $0.reduceMotion = reduceMotion
        }
    }

    private static func battery() -> (onBattery: Bool, level: Double) {
        guard let info = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
              let list = IOPSCopyPowerSourcesList(info)?.takeRetainedValue() as? [CFTypeRef] else {
            return (false, 1)
        }
        for source in list {
            guard let d = IOPSGetPowerSourceDescription(info, source)?.takeUnretainedValue() as? [String: Any],
                  (d[kIOPSTypeKey] as? String) == kIOPSInternalBatteryType else { continue }
            let onBattery = (d[kIOPSPowerSourceStateKey] as? String) == kIOPSBatteryPowerValue
            let current = d[kIOPSCurrentCapacityKey] as? Double ?? 100
            let max = d[kIOPSMaxCapacityKey] as? Double ?? 100
            return (onBattery, max > 0 ? current / max : 1)
        }
        return (false, 1)
    }
}
