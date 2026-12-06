import CoreGraphics
import Foundation
import os

/// Finds the top edges snow can settle on, without Accessibility permission.
///
/// Every window-list call is a round trip to WindowServer, so the tracker
/// idles at 2 Hz with full scans. A mouse drag or a change it sees switches it
/// to 30 Hz: windows that carry snow are re-read by ID, with a full scan every
/// eighth tick, so a pile reacts the moment its window is dragged.
final class WindowTracker: @unchecked Sendable {
    private let queue = DispatchQueue(label: "wintry.windows", qos: .utility)
    private var timer: DispatchSourceTimer?
    private var tick = 0
    private var last: [TrackedWindow] = []
    private let ownPID = getpid()
    private var isFast = true
    /// Uptime until which the tracker stays fast. Written from any thread.
    private let fastUntil = OSAllocatedUnfairLock(initialState: 0.0)

    private static let fastInterval: DispatchTimeInterval = .milliseconds(33)
    private static let slowInterval: DispatchTimeInterval = .milliseconds(500)
    private static let fullScanEvery = 8
    /// How far above a top edge snow can reach; windows in front covering this
    /// band hide that part of the pile.
    private static let pileBand: CGFloat = 26

    func start() {
        queue.async { [self] in
            guard timer == nil else { return }
            let t = DispatchSource.makeTimerSource(queue: queue)
            t.schedule(deadline: .now(), repeating: Self.fastInterval, leeway: .milliseconds(4))
            t.setEventHandler { [weak self] in self?.poll() }
            timer = t
            isFast = true
            t.resume()
        }
    }

    /// Any thread. Called while the mouse drags.
    func hurry() {
        let now = ProcessInfo.processInfo.systemUptime
        let wasSlow = fastUntil.withLock { until in
            let slow = until < now
            until = now + 1
            return slow
        }
        if wasSlow { queue.async { [self] in setFast(true) } }
    }

    private func setFast(_ fast: Bool) {
        guard fast != isFast, let timer else { return }
        isFast = fast
        let interval = fast ? Self.fastInterval : Self.slowInterval
        timer.schedule(deadline: .now() + interval, repeating: interval,
                       leeway: fast ? .milliseconds(4) : .milliseconds(100))
    }

    func stop() {
        queue.async { [self] in
            timer?.cancel()
            timer = nil
            last = []
            SharedState.shared.update {
                $0.windows = []
                $0.windowsGeneration += 1
            }
        }
    }

    private func poll() {
        tick += 1
        let height = SharedState.shared.read().primaryScreenHeight
        guard height > 0 else { return }
        let windows: [TrackedWindow]
        if !isFast || tick % Self.fullScanEvery == 0 || last.isEmpty {
            windows = fullScan(primaryHeight: height)
        } else {
            windows = refresh(primaryHeight: height)
        }
        let now = ProcessInfo.processInfo.systemUptime
        if windows != last { fastUntil.withLock { $0 = max($0, now + 0.6) } }
        setFast(fastUntil.withLock { $0 } > now)
        guard windows != last else { return }
        last = windows
        SharedState.shared.update {
            $0.windows = windows
            $0.windowsGeneration += 1
        }
    }

    private func fullScan(primaryHeight: CGFloat) -> [TrackedWindow] {
        let options: CGWindowListOption = [.optionOnScreenOnly, .excludeDesktopElements]
        guard let list = CGWindowListCopyWindowInfo(options, kCGNullWindowID) as? [[String: Any]] else { return [] }
        return build(from: list, primaryHeight: primaryHeight)
    }

    private func refresh(primaryHeight: CGFloat) -> [TrackedWindow] {
        guard !last.isEmpty else { return [] }
        // The array holds raw CGWindowID values in pointer slots, not CFNumbers;
        // with NSNumbers the call silently returns nothing.
        var pointers = last.map { UnsafeRawPointer(bitPattern: UInt($0.id)) }
        guard let ids = CFArrayCreate(kCFAllocatorDefault, &pointers, pointers.count, nil),
              let list = CGWindowListCreateDescriptionFromArray(ids) as? [[String: Any]],
              !list.isEmpty else { return last }
        // Description order follows the ID array, which is the last scan's
        // front-to-back order, so occlusion stays valid until the next scan.
        let onScreen = list.filter { ($0[kCGWindowIsOnscreen as String] as? Bool) ?? true }
        return build(from: onScreen, primaryHeight: primaryHeight)
    }

    private func build(from list: [[String: Any]], primaryHeight: CGFloat) -> [TrackedWindow] {
        var result: [TrackedWindow] = []
        var inFront: [CGRect] = []
        for info in list {
            guard (info[kCGWindowLayer as String] as? Int) == 0,
                  (info[kCGWindowOwnerPID as String] as? Int32) != ownPID,
                  ((info[kCGWindowAlpha as String] as? Double) ?? 1) > 0.1,
                  let number = info[kCGWindowNumber as String] as? UInt32,
                  let boundsDict = info[kCGWindowBounds as String] as? NSDictionary,
                  let bounds = CGRect(dictionaryRepresentation: boundsDict),
                  bounds.width >= 120, bounds.height >= 60 else { continue }

            let frame = CGRect(x: bounds.minX, y: primaryHeight - bounds.maxY,
                               width: bounds.width, height: bounds.height)
            let top = frame.maxY
            var visible: [ClosedRange<CGFloat>] = [frame.minX...frame.maxX]
            for cover in inFront where cover.minY < top + Self.pileBand && cover.maxY > top {
                visible = subtract(cover.minX...cover.maxX, from: visible)
                if visible.isEmpty { break }
            }
            result.append(TrackedWindow(id: number, frame: frame, visibleTop: visible))
            inFront.append(frame)
        }
        return result
    }

    private func subtract(_ cut: ClosedRange<CGFloat>, from ranges: [ClosedRange<CGFloat>]) -> [ClosedRange<CGFloat>] {
        var out: [ClosedRange<CGFloat>] = []
        for r in ranges {
            if cut.upperBound <= r.lowerBound || cut.lowerBound >= r.upperBound {
                out.append(r)
                continue
            }
            if cut.lowerBound > r.lowerBound + 4 { out.append(r.lowerBound...cut.lowerBound) }
            if cut.upperBound < r.upperBound - 4 { out.append(cut.upperBound...r.upperBound) }
        }
        return out
    }
}
