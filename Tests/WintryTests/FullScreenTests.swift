import CoreGraphics
import Testing
@testable import Wintry

struct FullScreenTests {
    private let mainScreen = FullScreenScreen(
        displayID: 1,
        frame: CGRect(x: 0, y: 0, width: 1728, height: 1117),
        notchHeight: 37,
        hasVisibleMenuBar: true
    )

    private let secondScreen = FullScreenScreen(
        displayID: 2,
        frame: CGRect(x: 1728, y: 0, width: 2560, height: 1440),
        notchHeight: 0,
        hasVisibleMenuBar: true
    )

    @Test func borderlessVideoHidesOnlyThatMonitor() {
        let youtube = FullScreenCandidate(
            frame: secondScreen.frame,
            layer: 0,
            alpha: 1,
            ownerName: "Google Chrome",
            ownerPID: 500,
            isGame: false
        )
        let state = FullScreenMonitor.evaluate(screens: [mainScreen, secondScreen], windows: [youtube], ownPID: 1)
        #expect(!state.pauseAll)
        #expect(!state.suppresses(mainScreen.displayID))
        #expect(state.suppresses(secondScreen.displayID))
    }

    @Test func maximizedWindowBelowMenuBarDoesNotSuppress() {
        let maximized = FullScreenCandidate(
            frame: CGRect(x: 0, y: 0, width: 1728, height: 1117 - 37),
            layer: 0,
            alpha: 1,
            ownerName: "Safari",
            ownerPID: 501,
            isGame: false
        )
        let state = FullScreenMonitor.evaluate(screens: [mainScreen, secondScreen], windows: [maximized], ownPID: 1)
        #expect(state == .none)
    }

    @Test func notchedFullScreenWithoutMenuBarSuppressesThatMonitor() {
        let notchedScreen = FullScreenScreen(
            displayID: 1,
            frame: CGRect(x: 0, y: 0, width: 1728, height: 1117),
            notchHeight: 37,
            hasVisibleMenuBar: false
        )
        let video = FullScreenCandidate(
            frame: CGRect(x: 0, y: 0, width: 1728, height: 1117 - 37),
            layer: 0,
            alpha: 1,
            ownerName: "Safari",
            ownerPID: 502,
            isGame: false
        )
        let state = FullScreenMonitor.evaluate(screens: [notchedScreen, secondScreen], windows: [video], ownPID: 1)
        #expect(!state.pauseAll)
        #expect(state.suppresses(notchedScreen.displayID))
        #expect(!state.suppresses(secondScreen.displayID))
    }

    @Test func gamePausesAllMonitors() {
        let game = FullScreenCandidate(
            frame: secondScreen.frame,
            layer: 0,
            alpha: 1,
            ownerName: "Baldur's Gate 3",
            ownerPID: 600,
            isGame: true
        )
        let state = FullScreenMonitor.evaluate(screens: [mainScreen, secondScreen], windows: [game], ownPID: 1)
        #expect(state.pauseAll)
        #expect(state.suppresses(mainScreen.displayID))
        #expect(state.suppresses(secondScreen.displayID))
    }

    @Test func ignoresOwnWindowsAndSystemOverlays() {
        let own = FullScreenCandidate(
            frame: secondScreen.frame,
            layer: 0,
            alpha: 1,
            ownerName: "Wintry",
            ownerPID: 42,
            isGame: false
        )
        let dock = FullScreenCandidate(
            frame: secondScreen.frame,
            layer: 0,
            alpha: 1,
            ownerName: "Dock",
            ownerPID: 100,
            isGame: false
        )
        let state = FullScreenMonitor.evaluate(screens: [mainScreen, secondScreen], windows: [own, dock], ownPID: 42)
        #expect(state == .none)
    }
}
