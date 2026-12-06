import AppKit

/// A window that takes keyboard focus without turning Wintry into a regular
/// app. Switching a menu bar app to a regular one adds a Dock icon and swaps
/// the menu bar, which stalls WindowServer for about 100 ms; every overlay and
/// the menu bar itself show that as a hitch.
final class KeyPanel: NSPanel {
    init(size: CGSize, styleMask extra: NSWindow.StyleMask = []) {
        super.init(contentRect: CGRect(origin: .zero, size: size),
                   styleMask: extra.union([.titled, .closable, .nonactivatingPanel]),
                   backing: .buffered, defer: false)
        isFloatingPanel = false
        hidesOnDeactivate = false
        becomesKeyOnlyIfNeeded = false
        isReleasedWhenClosed = false
        collectionBehavior = [.moveToActiveSpace, .fullScreenAuxiliary]
    }

    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { true }

    /// Wintry has no menu bar of its own while the panel has focus, so the
    /// usual window keys are handled here.
    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        if flags == .command {
            switch event.charactersIgnoringModifiers {
            case "w":
                performClose(nil)
                return true
            case "q":
                NSApp.terminate(nil)
                return true
            default:
                break
            }
        }
        return super.performKeyEquivalent(with: event)
    }

    func present() {
        orderFrontRegardless()
        makeKey()
    }
}
