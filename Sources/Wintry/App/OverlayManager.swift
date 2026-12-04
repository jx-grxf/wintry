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

    private var applied: WintrySettings?
    private var screenSignature = ""
    private var dockFrame: CGRect?
    private let windowTracker = WindowTracker()
    private var trackingWindows = false
    private var dockTimer: Timer?
    private var mouseMonitors: [Any] = []
    private var snowTeardown: DispatchWorkItem?

    func start(with settings: WintrySettings) {
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification,
                                               object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.screensChanged() }
        }
        let wake: (NSEvent) -> Void = { [weak self] _ in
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

        let wantsTracking = settings.snow.enabled && settings.snow.settleOnWindows && settings.snow.placement != .desktop
        if wantsTracking != trackingWindows {
            trackingWindows = wantsTracking
            wantsTracking ? windowTracker.start() : windowTracker.stop()
        }

        // Settings changed: make idle surfaces draw once with the new values.
        for surface in snow + menuBar + dock + pointer where surface.isIdle { surface.wake() }
    }

    // MARK: Building

    private func rebuild(_ group: inout [OverlaySurface], enabled: Bool, make: () -> [OverlaySurface]) {
        group.forEach { $0.stop() }
        group = enabled ? make() : []
        group.forEach { $0.start() }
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
                               capacity: SnowScene.capacity)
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
                                  scene: LightsScene(globalFrame: frame, rail: rail) { $0.settings.menuBarLights },
                                  capacity: 4_000)
        }
    }

    private func makeDockSurfaces(_ settings: WintrySettings) -> [OverlaySurface] {
        guard let dockFrame,
              let screen = NSScreen.screens.first(where: { $0.frame.contains(CGPoint(x: dockFrame.midX, y: dockFrame.midY)) })
        else { return [] }
        let frame: CGRect
        let rail: LightRail
        let inset: CGFloat = 70
        let outset: CGFloat = 40
        switch DockLocator.edge(of: dockFrame, on: screen) {
        case .bottom:
            frame = CGRect(x: dockFrame.minX - 30, y: dockFrame.maxY - inset, width: dockFrame.width + 60, height: inset + outset)
            rail = LightRail(start: SIMD2(30, Float(inset)), end: SIMD2(Float(frame.width) - 30, Float(inset)), hang: SIMD2(0, -1))
        case .left:
            frame = CGRect(x: dockFrame.maxX - inset, y: dockFrame.minY - 30, width: inset + outset, height: dockFrame.height + 60)
            rail = LightRail(start: SIMD2(Float(inset), 30), end: SIMD2(Float(inset), Float(frame.height) - 30), hang: SIMD2(-1, 0))
        case .right:
            frame = CGRect(x: dockFrame.minX - outset, y: dockFrame.minY - 30, width: inset + outset, height: dockFrame.height + 60)
            rail = LightRail(start: SIMD2(Float(outset), 30), end: SIMD2(Float(outset), Float(frame.height) - 30), hang: SIMD2(1, 0))
        }
        let level = settings.dockLights.placement == .aboveEverything
            ? Self.aboveEverything
            : NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.dockWindow)) + 1)
        return [OverlaySurface(frame: frame, screen: screen, level: level, fullScreen: false,
                               scene: LightsScene(globalFrame: frame, rail: rail) { $0.settings.dockLights },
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

    // MARK: Dock

    private func updateDockTracking(_ settings: WintrySettings) {
        dockTimer?.invalidate()
        dockTimer = nil
        guard settings.dockLights.enabled else {
            rebuild(&dock, enabled: false) { [] }
            return
        }
        refreshDock(force: true)
        dockTimer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshDock(force: false) }
        }
    }

    private func refreshDock(force: Bool) {
        guard let settings = applied else { return }
        let height = SharedState.shared.read().primaryScreenHeight
        let frame = DockLocator.dockFrame(primaryScreenHeight: height)
        let changed: Bool
        switch (frame, dockFrame) {
        case let (new?, old?):
            changed = abs(new.minX - old.minX) > 2 || abs(new.minY - old.minY) > 2
                || abs(new.width - old.width) > 2 || abs(new.height - old.height) > 2
        case (nil, nil):
            changed = false
        default:
            changed = true
        }
        guard force || changed else { return }
        dockFrame = frame
        SharedState.shared.update { $0.dockFrame = frame }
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

    private func wakeSurfaces() {
        let cursor = NSEvent.mouseLocation
        SharedState.shared.setCursor(cursor)
        for surface in menuBar + dock + pointer where surface.isIdle && surface.scene.wantsWake(cursorGlobal: cursor) {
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
