import AppKit
import SwiftUI

/// Settings live in a `KeyPanel`, so opening them never makes Wintry a
/// regular app. The panel is rebuilt on every open and dropped on close, which
/// also stops the live previews while Settings is closed.
@MainActor
enum SettingsPresenter {
    private static var panel: KeyPanel?
    private static var closeObserver: NSObjectProtocol?

    static func show() {
        if let panel {
            panel.present()
            return
        }
        let hosting = NSHostingController(rootView: SettingsView(model: AppModel.shared))
        hosting.sceneBridgingOptions = [.toolbars]
        let panel = KeyPanel(size: CGSize(width: 780, height: 620), styleMask: [.miniaturizable, .fullSizeContentView])
        panel.contentViewController = hosting
        panel.title = "Wintry Settings"
        panel.titleVisibility = .hidden
        panel.toolbarStyle = .unified
        if !panel.setFrameUsingName(frameName) { panel.center() }
        panel.setFrameAutosaveName(frameName)
        self.panel = panel

        closeObserver = NotificationCenter.default.addObserver(forName: NSWindow.willCloseNotification,
                                                               object: panel, queue: .main) { _ in
            // The panel is still closing; let it finish before dropping its views.
            DispatchQueue.main.async { MainActor.assumeIsolated { tearDown() } }
        }
        panel.present()
    }

    private static let frameName = "WintrySettings"

    private static func tearDown() {
        if let closeObserver { NotificationCenter.default.removeObserver(closeObserver) }
        closeObserver = nil
        panel?.contentViewController = nil
        panel = nil
    }
}
