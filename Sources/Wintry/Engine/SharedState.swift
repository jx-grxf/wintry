import CoreGraphics
import os

struct TrackedWindow: Equatable {
    let id: CGWindowID
    /// Cocoa global coordinates (origin bottom-left of the primary screen).
    let frame: CGRect
    /// Parts of the top edge not covered by a window in front, as x ranges.
    let visibleTop: [ClosedRange<CGFloat>]
}

struct PowerState: Equatable {
    var saving = false
    var displaysAsleep = false
}

struct WorldSnapshot {
    var settings = WintrySettings()
    var windows: [TrackedWindow] = []
    var windowsGeneration = 0
    var dockFrame: CGRect?
    var hasDockFrame: Bool { dockFrame != nil }
    var power = PowerState()
    var reduceMotion = false
    var primaryScreenHeight: CGFloat = 0
}

/// The one place main-thread producers (settings, window tracker, power) hand
/// data to the render thread. Readers copy the snapshot; arrays are shared
/// copy-on-write, so a read is a few reference counts.
final class SharedState: @unchecked Sendable {
    static let shared = SharedState()

    private let lock = OSAllocatedUnfairLock(initialState: WorldSnapshot())

    func read() -> WorldSnapshot { lock.withLock { $0 } }

    func update(_ body: (inout WorldSnapshot) -> Void) {
        lock.withLock { body(&$0) }
    }

    /// Cursor in Cocoa global coordinates, written by the main thread's mouse
    /// monitors. Querying it per frame (CGEvent) would be an IPC round trip to
    /// WindowServer for every surface at up to 144 Hz.
    private let cursor = OSAllocatedUnfairLock(initialState: CGPoint(x: -10_000, y: -10_000))

    var cursorLocation: CGPoint { cursor.withLock { $0 } }

    func setCursor(_ point: CGPoint) { cursor.withLock { $0 = point } }
}
