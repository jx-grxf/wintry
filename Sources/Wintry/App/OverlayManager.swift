import AppKit

/// Creates and tears down overlay windows. Only structural changes (a feature
/// switched on, placement, screens, Dock position) rebuild windows; every
/// slider reaches the render thread through SharedState without a rebuild.
@MainActor
final class OverlayManager {
    private var snow: [OverlaySurface] = []
    private var menuBar: [OverlaySurface] = []
    private var dock: [OverlaySurface] = []
    private var pointer: [OverlaySurface] = []
    private var fireworks: [OverlaySurface] = []
    private var fireworksTeardown: DispatchWorkItem?

    private var applied: WintrySettings?
    private var screenSignature = ""
    private var dockFrame: CGRect?
    private var dockLayoutKey: String?
    private let windowTracker = WindowTracker()
    private let fullScreenMonitor = FullScreenMonitor()
    private var fullScreenState: FullScreenState = .none
    private var trackingWindows = false
    private var dockTimer: Timer?
    private var mouseMonitors: [Any] = []
    private var snowTeardown: DispatchWorkItem?

    func start(with settings: WintrySettings) {
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification,
                                               object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.screensChanged() }
        }
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.activeSpaceDidChangeNotification,
                                                          object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.rejoinStraySurfaces() }
        }
        let tracker = windowTracker
        let wake: (NSEvent) -> Void = { [weak self] event in
            // A drag may be moving a window: watch the window list closely.
            if event.type == .leftMouseDragged { tracker.hurry() }
            MainActor.assumeIsolated { self?.wakeSurfaces() }
        }
        if let global = NSEvent.addGlobalMonitorForEvents(matching: [.mouseMoved, .leftMouseDragged, .rightMouseDragged], handler: wake) {
            mouseMonitors.append(global)
        }
        if let local = NSEvent.addLocalMonitorForEvents(matching: [.mouseMoved, .leftMouseDragged], handler: { event in
            wake(event)
            return event
        }) {
            mouseMonitors.append(local)
        }
        updatePrimaryHeight()
        SharedState.shared.setCursor(NSEvent.mouseLocation)
        apply(settings)
    }

    func apply(_ settings: WintrySettings) {
        let old = applied
        applied = settings
        let screens = currentScreenSignature()
        let screensChanged = screens != screenSignature
        screenSignature = screens

        let snowLayout = { (s: WintrySettings) in "\(s.snow.enabled)|\(s.snow.placement)|\(s.showInFullScreenApps)" }
        if screensChanged || old.map(snowLayout) != snowLayout(settings) {
            rebuildSnow(settings, previouslyEnabled: old?.snow.enabled ?? false)
        }

        let menuLayout = { (s: WintrySettings) in "\(s.menuBarLights.enabled)|\(s.menuBarLights.placement)|\(s.showInFullScreenApps)" }
        if screensChanged || old.map(menuLayout) != menuLayout(settings) {
            rebuild(&menuBar, enabled: settings.menuBarLights.enabled) { makeMenuBarSurfaces(settings) }
        }

        if screensChanged || old?.dockLights.enabled != settings.dockLights.enabled
            || old?.dockLights.placement != settings.dockLights.placement {
            updateDockTracking(settings)
        }

        let pointerLayout = { (s: WintrySettings) in "\(s.pointer.enabled)|\(s.showInFullScreenApps)" }
        if screensChanged || old.map(pointerLayout) != pointerLayout(settings) {
            rebuild(&pointer, enabled: settings.pointer.enabled) { makePointerSurfaces(settings) }
        }

        if settings.showInFullScreenApps {
            fullScreenMonitor.stop()
            fullScreenState = .none
        } else {
            fullScreenMonitor.start { [weak self] state in
                self?.fullScreenChanged(state)
            }
        }

        updateWindowTracking(settings)
        applyFullScreenSuppression()

        // Settings changed: make idle surfaces draw once with the new values.
        for surface in snow + menuBar + dock + pointer where surface.isIdle && !surface.isSuppressed { surface.wake() }
    }

    private func fullScreenChanged(_ state: FullScreenState) {
        fullScreenState = state
        applyFullScreenSuppression()
        if let settings = applied {
            updateWindowTracking(settings)
        }
    }

    private func applyFullScreenSuppression() {
        let showInFullScreen = applied?.showInFullScreenApps ?? false
        for surface in snow + menuBar + dock + pointer + fireworks {
            let suppressed = !showInFullScreen && fullScreenState.suppresses(surface.displayID)
            surface.setSuppressed(suppressed)
        }
    }

    private func updateWindowTracking(_ settings: WintrySettings) {
        let wantsTracking = settings.snow.enabled
            && settings.snow.settleOnWindows
            && settings.snow.placement != .desktop
            && !(fullScreenState.pauseAll && !settings.showInFullScreenApps)
        if wantsTracking != trackingWindows {
            trackingWindows = wantsTracking
            wantsTracking ? windowTracker.start() : windowTracker.stop()
        }
    }

    // MARK: Building

    private func rebuild(_ group: inout [OverlaySurface], enabled: Bool, make: () -> [OverlaySurface]) {
        group.forEach { $0.stop() }
        group = enabled ? make() : []
        let showInFullScreen = applied?.showInFullScreenApps ?? false
        for surface in group {
            if !showInFullScreen && fullScreenState.suppresses(surface.displayID) {
                surface.setSuppressed(true)
            }
            surface.start()
        }
    }

    private func rebuildSnow(_ settings: WintrySettings, previouslyEnabled: Bool) {
        snowTeardown?.cancel()
        snowTeardown = nil
        if !settings.snow.enabled && previouslyEnabled && !snow.isEmpty {
            // Let the falling snow and the piles melt away before removing the windows.
            let work = DispatchWorkItem { [weak self] in
                MainActor.assumeIsolated {
                    guard let self, self.applied?.snow.enabled == false else { return }
                    self.snow.forEach { $0.stop() }
                    self.snow = []
                }
            }
            snowTeardown = work
            DispatchQueue.main.asyncAfter(deadline: .now() + 3, execute: work)
            return
        }
        rebuild(&snow, enabled: settings.snow.enabled) {
            NSScreen.screens.map { screen in
                OverlaySurface(frame: screen.frame, screen: screen,
                               level: Self.level(for: settings.snow.placement),
                               fullScreen: settings.showInFullScreenApps,
                               scene: SnowScene(frame: screen.frame,
                                                menuBarHeight: screen.frame.maxY - screen.visibleFrame.maxY,
                                                allowsWindowPiles: settings.snow.placement != .desktop),
                               capacity: SnowScene.capacity,
                               renderScale: max(1, screen.backingScaleFactor / 2))
            }
        }
    }

    private func makeMenuBarSurfaces(_ settings: WintrySettings) -> [OverlaySurface] {
        NSScreen.screens.map { screen in
            let f = screen.frame
            var menuBarHeight = f.maxY - screen.visibleFrame.maxY
            if menuBarHeight < 1 { menuBarHeight = NSStatusBar.system.thickness }
            let drop: CGFloat = 84
            let frame = CGRect(x: f.minX, y: f.maxY - menuBarHeight - drop, width: f.width, height: menuBarHeight + drop)
            let rail = LightRail(start: SIMD2(4, Float(drop)), end: SIMD2(Float(f.width) - 4, Float(drop)), hang: SIMD2(0, -1))
            let level = settings.menuBarLights.placement == .aboveEverything ? Self.aboveEverything : .floating
            return OverlaySurface(frame: frame, screen: screen, level: level, fullScreen: settings.showInFullScreenApps,
                                  scene: LightsScene(globalFrame: frame, rail: { _ in rail }) { $0.settings.menuBarLights },
                                  capacity: 4_000)
        }
    }

    /// The Dock window covers the whole band along the Dock's edge, so the
    /// string can follow the Dock as it grows and shrinks without a rebuild.
    private func makeDockSurfaces(_ settings: WintrySettings) -> [OverlaySurface] {
        guard let dockFrame,
              let screen = NSScreen.screens.first(where: { $0.frame.contains(CGPoint(x: dockFrame.midX, y: dockFrame.midY)) })
        else { return [] }
        let edge = DockLocator.edge(of: dockFrame, on: screen)
        let f = screen.frame
        let band: CGFloat = 200
        let frame: CGRect = switch edge {
        case .bottom: CGRect(x: f.minX, y: f.minY, width: f.width, height: band)
        case .left: CGRect(x: f.minX, y: f.minY, width: band, height: f.height)
        case .right: CGRect(x: f.maxX - band, y: f.minY, width: band, height: f.height)
        }
        let origin = frame.origin
        let railFor: (WorldSnapshot) -> LightRail? = { world in
            guard let d = world.dockFrame else { return nil }
            let r = d.offsetBy(dx: -origin.x, dy: -origin.y)
            // The string runs just outside the Dock so the bulb tips rest on its
            // edge instead of covering the icons.
            let lift = Float(14 + world.settings.dockLights.bulbSize * 14)
            switch edge {
            case .bottom:
                return LightRail(start: SIMD2(Float(r.minX) + 6, Float(r.maxY) + lift),
                                 end: SIMD2(Float(r.maxX) - 6, Float(r.maxY) + lift), hang: SIMD2(0, -1))
            case .left:
                return LightRail(start: SIMD2(Float(r.maxX) + lift, Float(r.minY) + 6),
                                 end: SIMD2(Float(r.maxX) + lift, Float(r.maxY) - 6), hang: SIMD2(-1, 0))
            case .right:
                return LightRail(start: SIMD2(Float(r.minX) - lift, Float(r.minY) + 6),
                                 end: SIMD2(Float(r.minX) - lift, Float(r.maxY) - 6), hang: SIMD2(1, 0))
            }
        }
        let level = settings.dockLights.placement == .aboveEverything
            ? Self.aboveEverything
            : NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.dockWindow)) + 1)
        dockLayoutKey = "\(screen.frame)|\(edge)"
        return [OverlaySurface(frame: frame, screen: screen, level: level, fullScreen: false,
                               scene: LightsScene(globalFrame: frame, rail: railFor) { $0.settings.dockLights },
                               capacity: 3_000)]
    }

    private func makePointerSurfaces(_ settings: WintrySettings) -> [OverlaySurface] {
        NSScreen.screens.map { screen in
            OverlaySurface(frame: screen.frame, screen: screen,
                           level: NSWindow.Level(rawValue: NSWindow.Level.popUpMenu.rawValue + 1),
                           fullScreen: settings.showInFullScreenApps,
                           scene: PointerScene(globalFrame: screen.frame), capacity: PointerScene.capacity)
        }
    }

    // MARK: Fireworks

    /// Fireworks windows exist only during a show. They are removed once the
    /// last spark has had time to fade.
    func launchFireworks(duration: Double, intensity: Double, fullScreen: Bool) {
        fireworksTeardown?.cancel()
        fireworks.forEach { $0.stop() }
        fireworks = NSScreen.screens.map { screen in
            OverlaySurface(frame: screen.frame, screen: screen, level: Self.aboveEverything, fullScreen: fullScreen,
                           scene: FireworksScene(frame: screen.frame, duration: duration, intensity: intensity),
                           capacity: FireworksScene.capacity)
        }
        for surface in fireworks {
            if !fullScreen && fullScreenState.suppresses(surface.displayID) {
                surface.setSuppressed(true)
            }
            surface.start()
        }
        let work = DispatchWorkItem { [weak self] in
            MainActor.assumeIsolated { self?.stopFireworks() }
        }
        fireworksTeardown = work
        DispatchQueue.main.asyncAfter(deadline: .now() + duration + 6, execute: work)
    }

    func stopFireworks() {
        fireworksTeardown?.cancel()
        fireworksTeardown = nil
        fireworks.forEach { $0.stop() }
        fireworks = []
    }

    var isShowingFireworks: Bool { !fireworks.isEmpty }

    // MARK: Dock

    private func updateDockTracking(_ settings: WintrySettings) {
        dockTimer?.invalidate()
        dockTimer = nil
        guard settings.dockLights.enabled else {
            rebuild(&dock, enabled: false) { [] }
            return
        }
        refreshDock(force: true)
        dockTimer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshDock(force: false) }
        }
    }

    private func refreshDock(force: Bool) {
        guard let settings = applied else { return }
        let height = SharedState.shared.read().primaryScreenHeight
        let frame = DockLocator.dockFrame(primaryScreenHeight: height)
        if frame != dockFrame {
            dockFrame = frame
            SharedState.shared.update { $0.dockFrame = frame }
            if let surface = dock.first, surface.isIdle { surface.wake() }
        }
        let key = frame.flatMap { d in
            NSScreen.screens.first { $0.frame.contains(CGPoint(x: d.midX, y: d.midY)) }
                .map { "\($0.frame)|\(DockLocator.edge(of: d, on: $0))" }
        }
        guard force || key != dockLayoutKey else { return }
        dockLayoutKey = key
        rebuild(&dock, enabled: settings.dockLights.enabled && frame != nil) { makeDockSurfaces(settings) }
    }

    // MARK: Events

    private func screensChanged() {
        updatePrimaryHeight()
        if let settings = applied {
            screenSignature = ""
            apply(settings)
        }
    }

    private func rejoinStraySurfaces() {
        for surface in snow + menuBar + dock + pointer + fireworks where !surface.window.isOnActiveSpace {
            surface.window.rejoinAllSpaces()
        }
    }

    private func wakeSurfaces() {
        let cursor = NSEvent.mouseLocation
        SharedState.shared.setCursor(cursor)
        for surface in menuBar + dock + pointer where surface.isIdle && !surface.isSuppressed && surface.sceneWantsWake(cursorGlobal: cursor) {
            surface.wake()
        }
    }

    private func updatePrimaryHeight() {
        let height = NSScreen.screens.first?.frame.height ?? 0
        SharedState.shared.update { $0.primaryScreenHeight = height }
    }

    private func currentScreenSignature() -> String {
        NSScreen.screens.map { "\($0.frame)@\($0.backingScaleFactor)" }.joined(separator: ";")
    }

    static let aboveEverything = NSWindow.Level(rawValue: NSWindow.Level.statusBar.rawValue + 1)

    static func level(for placement: OverlayPlacement) -> NSWindow.Level {
        switch placement {
        case .aboveEverything: aboveEverything
        case .aboveWindows: .floating
        case .desktop: NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopIconWindow)) + 1)
        }
    }
}
