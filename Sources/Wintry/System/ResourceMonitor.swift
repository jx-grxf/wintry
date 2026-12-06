import AppKit
import Darwin
import Observation

struct ResourceUsage: Equatable {
    var cpuPercent: Double?
    var memoryBytes: UInt64
    var frameRate: Int
}

/// Wintry's own CPU and memory, read from the kernel, so the menu and Settings
/// show measured numbers. It samples only while someone is looking.
@MainActor
@Observable
final class ResourceMonitor {
    static let shared = ResourceMonitor()

    private(set) var usage: ResourceUsage?
    @ObservationIgnored private var timer: Timer?
    @ObservationIgnored private var viewers = 0
    @ObservationIgnored private var lastCPU: Double = 0
    @ObservationIgnored private var lastUptime: Double = 0

    func begin() {
        viewers += 1
        guard viewers == 1 else { return }
        lastCPU = Self.cpuSeconds()
        lastUptime = ProcessInfo.processInfo.systemUptime
        usage = ResourceUsage(cpuPercent: nil, memoryBytes: Self.footprint(), frameRate: Self.frameRate())
        timer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.sample() }
        }
    }

    func end() {
        viewers = max(0, viewers - 1)
        guard viewers == 0 else { return }
        timer?.invalidate()
        timer = nil
    }

    private func sample() {
        let cpu = Self.cpuSeconds()
        let now = ProcessInfo.processInfo.systemUptime
        let percent = now > lastUptime ? (cpu - lastCPU) / (now - lastUptime) * 100 : nil
        lastCPU = cpu
        lastUptime = now
        usage = ResourceUsage(cpuPercent: percent, memoryBytes: Self.footprint(), frameRate: Self.frameRate())
    }

    /// The cap the overlays run at right now: setting, display and power saving.
    static func frameRate() -> Int {
        let world = SharedState.shared.read()
        let display = Float(NSScreen.screens.map(\.maximumFramesPerSecond).max() ?? 60)
        var hz = min(display, world.settings.frameRate.fps)
        if world.power.saving { hz = min(hz, 30) }
        return Int(hz)
    }

    private static func cpuSeconds() -> Double {
        var usage = rusage()
        getrusage(RUSAGE_SELF, &usage)
        func seconds(_ t: timeval) -> Double { Double(t.tv_sec) + Double(t.tv_usec) / 1_000_000 }
        return seconds(usage.ru_utime) + seconds(usage.ru_stime)
    }

    /// The same number Activity Monitor shows as Memory.
    private static func footprint() -> UInt64 {
        var info = task_vm_info_data_t()
        var count = mach_msg_type_number_t(MemoryLayout<task_vm_info_data_t>.size / MemoryLayout<natural_t>.size)
        let result = withUnsafeMutablePointer(to: &info) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) {
                task_info(mach_task_self_, task_flavor_t(TASK_VM_INFO), $0, &count)
            }
        }
        return result == KERN_SUCCESS ? info.phys_footprint : 0
    }
}

extension ResourceUsage {
    var cpuText: String {
        cpuPercent.map { String(format: "%.0f %%", max(0, $0).rounded()) } ?? "…"
    }

    var memoryText: String {
        ByteCountFormatter.string(fromByteCount: Int64(memoryBytes), countStyle: .memory)
    }
}
