import AppKit

/// A menu bar app (LSUIElement) is never the active app, so the Settings
/// window would open behind whatever is in front. While it is open Wintry
/// becomes a regular app (Dock icon, Cmd-Tab) and returns to accessory mode
/// when the window closes.
@MainActor
enum SettingsPresenter {
    private static var closeObserver: NSObjectProtocol?

    static func willOpen() {
        NSApp.setActivationPolicy(.regular)
        NSApp.activate()
    }

    static func bringToFront() {
        // SwiftUI creates the window on the next run loop turn.
        DispatchQueue.main.async {
            guard let window = settingsWindow else { return }
            window.makeKeyAndOrderFront(nil)
            window.orderFrontRegardless()
            NSApp.activate()
            observeClose(of: window)
        }
    }

    private static var settingsWindow: NSWindow? {
        NSApp.windows.first { $0.identifier?.rawValue == "com_apple_SwiftUI_Settings_window" }
            ?? NSApp.windows.first { $0.isVisible && !($0 is OverlayWindow) && $0.styleMask.contains(.titled) }
    }

    private static func observeClose(of window: NSWindow) {
        guard closeObserver == nil else { return }
        closeObserver = NotificationCenter.default.addObserver(forName: NSWindow.willCloseNotification,
                                                               object: window, queue: .main) { _ in
            MainActor.assumeIsolated {
                if let observer = closeObserver { NotificationCenter.default.removeObserver(observer) }
                closeObserver = nil
                NSApp.setActivationPolicy(.accessory)
            }
        }
    }
}
