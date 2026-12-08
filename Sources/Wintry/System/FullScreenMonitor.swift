import AppKit
import CoreGraphics

struct FullScreenScreen: Equatable {
    let displayID: CGDirectDisplayID
    /// Cocoa global coordinates (origin bottom-left of primary screen).
    let frame: CGRect
    /// Top inset reserved by a hardware notch, if any.
    let notchHeight: CGFloat
    /// True when the system menu bar is currently visible on this display.
    let hasVisibleMenuBar: Bool
}

struct FullScreenCandidate: Equatable {
    /// Cocoa global coordinates.
    let frame: CGRect
    let layer: Int
    let alpha: Double
    let ownerName: String
    let ownerPID: Int32
    let isGame: Bool
}

struct FullScreenState: Equatable {
    let pauseAll: Bool
    let suppressedDisplays: Set<CGDirectDisplayID>

    static let none = FullScreenState(pauseAll: false, suppressedDisplays: [])

    func suppresses(_ displayID: CGDirectDisplayID) -> Bool {
        pauseAll || suppressedDisplays.contains(displayID)
    }
}

/// Detects native full-screen Spaces, borderless full-screen videos/games, and
/// exclusively captured displays without Accessibility permission.
///
/// - Videos / presentations on one monitor hide and pause only that monitor.
/// - Games or display-captured apps pause all monitors so GPU and CPU usage drop to zero.
@MainActor
final class FullScreenMonitor {
    private var timer: Timer?
    private var observers: [NSObjectProtocol] = []
    private var onChange: ((FullScreenState) -> Void)?
    private var state: FullScreenState = .none
    private var gamePIDCache: [Int32: Bool] = [:]
    private let ownPID = getpid()
    /// While a Space switch animates, the window list briefly shows windows of
    /// both Spaces, among them screen-sized ones that are not full screen.
    private var settleUntil: TimeInterval = 0
    private var settleRefresh: DispatchWorkItem?
    private static let spaceSwitchSettle: TimeInterval = 0.8

    private nonisolated static let ignoredOwners: Set<String> = [
        "Window Server",
        "Dock",
        "Wallpaper",
        "SystemUIServer",
        "Control Center",
        "Notification Center",
        "Spotlight",
        "loginwindow",
        "ScreenSaverEngine",
    ]

    func start(onChange: @escaping (FullScreenState) -> Void) {
        self.onChange = onChange
        guard timer == nil else {
            refresh()
            return
        }
        let center = NSWorkspace.shared.notificationCenter
        observers.append(center.addObserver(forName: NSWorkspace.didActivateApplicationNotification,
                                            object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.refresh() }
        })
        observers.append(center.addObserver(forName: NSWorkspace.activeSpaceDidChangeNotification,
                                            object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.spaceDidChange() }
        })
        timer = Timer.scheduledTimer(withTimeInterval: 1.0, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refresh() }
        }
        timer?.tolerance = 0.2
        refresh()
    }

    func stop() {
        timer?.invalidate()
        timer = nil
        settleRefresh?.cancel()
        settleRefresh = nil
        settleUntil = 0
        let center = NSWorkspace.shared.notificationCenter
        observers.forEach(center.removeObserver)
        observers = []
        gamePIDCache.removeAll()
        if state != .none {
            state = .none
            onChange?(.none)
        }
        onChange = nil
    }

    private func spaceDidChange() {
        settleUntil = ProcessInfo.processInfo.systemUptime + Self.spaceSwitchSettle
        settleRefresh?.cancel()
        let work = DispatchWorkItem { [weak self] in
            MainActor.assumeIsolated { self?.refresh() }
        }
        settleRefresh = work
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.spaceSwitchSettle + 0.05, execute: work)
    }

    func refresh() {
        guard ProcessInfo.processInfo.systemUptime >= settleUntil else { return }
        let next = probe()
        guard next != state else { return }
        state = next
        onChange?(next)
    }

    private func probe() -> FullScreenState {
        let primaryHeight = NSScreen.screens.first?.frame.height ?? 0
        guard primaryHeight > 0 else { return .none }

        let options: CGWindowListOption = [.optionOnScreenOnly, .excludeDesktopElements]
        let list = (CGWindowListCopyWindowInfo(options, kCGNullWindowID) as? [[String: Any]]) ?? []
        let menuBarLevel = Int(CGWindowLevelForKey(.mainMenuWindow))
        let shieldLevel = Int(CGShieldingWindowLevel())

        var menuBarFrames: [CGRect] = []
        var candidates: [FullScreenCandidate] = []
        var activePIDs = Set<Int32>()

        for info in list {
            let layer = (info[kCGWindowLayer as String] as? Int) ?? 0
            let alpha = (info[kCGWindowAlpha as String] as? Double) ?? 1
            guard alpha > 0.1,
                  let boundsDict = info[kCGWindowBounds as String] as? NSDictionary,
                  let cgBounds = CGRect(dictionaryRepresentation: boundsDict),
                  cgBounds.width >= 200, cgBounds.height >= 16 else { continue }

            let frame = CGRect(x: cgBounds.minX,
                               y: primaryHeight - cgBounds.maxY,
                               width: cgBounds.width,
                               height: cgBounds.height)
            let ownerName = (info[kCGWindowOwnerName as String] as? String) ?? ""

            if layer == menuBarLevel && ownerName == "Window Server" {
                menuBarFrames.append(frame)
                continue
            }

            let isCapturedWindow = layer >= shieldLevel
            guard layer >= 0, (layer < menuBarLevel || isCapturedWindow),
                  let pid = info[kCGWindowOwnerPID as String] as? Int32,
                  pid != ownPID,
                  !Self.ignoredOwners.contains(ownerName) else { continue }

            activePIDs.insert(pid)
            candidates.append(FullScreenCandidate(frame: frame, layer: layer, alpha: alpha,
                                                  ownerName: ownerName, ownerPID: pid,
                                                  isGame: isCapturedWindow || isGameApp(pid: pid)))
        }

        if gamePIDCache.count > 64 {
            gamePIDCache = gamePIDCache.filter { activePIDs.contains($0.key) }
        }

        let screens: [FullScreenScreen] = NSScreen.screens.map { screen in
            let id = Self.displayID(for: screen)
            let f = screen.frame
            let hasMenuBar = menuBarFrames.contains { bar in
                bar.midX >= f.minX && bar.midX <= f.maxX && bar.maxY >= f.maxY - 4
            }
            return FullScreenScreen(displayID: id,
                                    frame: f,
                                    notchHeight: screen.safeAreaInsets.top,
                                    hasVisibleMenuBar: hasMenuBar)
        }

        return Self.evaluate(screens: screens, windows: candidates, ownPID: ownPID)
    }

    private func isGameApp(pid: Int32) -> Bool {
        if let cached = gamePIDCache[pid] { return cached }
        let app = NSRunningApplication(processIdentifier: pid)
        let info = app?.bundleURL.flatMap { Bundle(url: $0)?.infoDictionary }
        let category = info?["LSApplicationCategoryType"] as? String
        let gameMode = info?["LSSupportsGameMode"] as? Bool ?? false
        let isGame = gameMode || category?.hasPrefix("public.app-category.games") == true
        gamePIDCache[pid] = isGame
        return isGame
    }

    nonisolated static func displayID(for screen: NSScreen) -> CGDirectDisplayID {
        (screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value ?? 0
    }

    /// Pure decision logic for unit testing.
    nonisolated static func evaluate(screens: [FullScreenScreen],
                                     windows: [FullScreenCandidate],
                                     ownPID: Int32) -> FullScreenState {
        var pauseAll = false
        var suppressed = Set<CGDirectDisplayID>()

        let tolerance: CGFloat = 2
        for w in windows {
            guard w.ownerPID != ownPID,
                  w.alpha > 0.1,
                  w.layer >= 0,
                  !ignoredOwners.contains(w.ownerName) else { continue }

            for screen in screens {
                let f = screen.frame
                let coversHorizontally = w.frame.minX <= f.minX + tolerance && w.frame.maxX >= f.maxX - tolerance
                guard coversHorizontally, w.frame.minY <= f.minY + tolerance else { continue }

                let coversFullScreen = w.frame.maxY >= f.maxY - tolerance
                let coversNotchedFullScreen = screen.notchHeight > 0
                    && !screen.hasVisibleMenuBar
                    && w.frame.maxY >= f.maxY - screen.notchHeight - tolerance

                if coversFullScreen || coversNotchedFullScreen {
                    suppressed.insert(screen.displayID)
                    if w.isGame { pauseAll = true }
                }
            }
        }

        if pauseAll {
            suppressed = Set(screens.map(\.displayID))
        }
        return FullScreenState(pauseAll: pauseAll, suppressedDisplays: suppressed)
    }
}
