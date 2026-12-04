import CoreGraphics
import Foundation

/// Finds the top edges snow can settle on, without Accessibility permission.
///
/// Two rates: a full on-screen scan a few times per second finds new, closed
/// and re-stacked windows; between scans only windows that carry snow are
/// re-read by ID, which is cheap enough to do at 30 Hz so a pile reacts the
/// moment its window is dragged.
final class WindowTracker: @unchecked Sendable {
    private let queue = DispatchQueue(label: "wintry.windows", qos: .utility)
    private var timer: DispatchSourceTimer?
    private var tick = 0
    private var last: [TrackedWindow] = []
    private let ownPID = getpid()

    private static let fastHz = 30
    private static let fullScanEvery = 8
    /// How far above a top edge snow can reach; windows in front covering this
    /// band hide that part of the pile.
    private static let pileBand: CGFloat = 26

    func start() {
        queue.async { [self] in
            guard timer == nil else { return }
            let t = DispatchSource.makeTimerSource(queue: queue)
            t.schedule(deadline: .now(), repeating: .milliseconds(1000 / Self.fastHz), leeway: .milliseconds(4))
            t.setEventHandler { [weak self] in self?.poll() }
            timer = t
            t.resume()
        }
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
        if tick % Self.fullScanEvery == 0 || last.isEmpty {
            windows = fullScan(primaryHeight: height)
        } else {
            windows = refresh(primaryHeight: height)
        }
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
