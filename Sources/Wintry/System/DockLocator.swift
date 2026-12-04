import AppKit
import ApplicationServices

/// The Dock's icon strip is only exposed through Accessibility, so Dock
/// lights need that permission; everything else in Wintry works without it.
enum DockLocator {
    static var isTrusted: Bool { AXIsProcessTrusted() }

    static func requestAccess() {
        let key = kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String
        _ = AXIsProcessTrustedWithOptions([key: true] as CFDictionary)
    }

    static func openAccessibilitySettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") {
            NSWorkspace.shared.open(url)
        }
    }

    enum Edge { case bottom, left, right }

    /// Frame of the Dock's icon list in Cocoa global coordinates.
    static func dockFrame(primaryScreenHeight: CGFloat) -> CGRect? {
        guard isTrusted,
              let dock = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.dock").first
        else { return nil }
        let app = AXUIElementCreateApplication(dock.processIdentifier)
        var children: CFTypeRef?
        guard AXUIElementCopyAttributeValue(app, kAXChildrenAttribute as CFString, &children) == .success,
              let list = (children as? [AXUIElement])?.first(where: { role(of: $0) == kAXListRole as String })
        else { return nil }

        var positionValue: CFTypeRef?
        var sizeValue: CFTypeRef?
        guard AXUIElementCopyAttributeValue(list, kAXPositionAttribute as CFString, &positionValue) == .success,
              AXUIElementCopyAttributeValue(list, kAXSizeAttribute as CFString, &sizeValue) == .success
        else { return nil }
        var origin = CGPoint.zero
        var size = CGSize.zero
        AXValueGetValue(positionValue as! AXValue, .cgPoint, &origin)
        AXValueGetValue(sizeValue as! AXValue, .cgSize, &size)
        guard size.width > 10, size.height > 10 else { return nil }
        return CGRect(x: origin.x, y: primaryScreenHeight - origin.y - size.height,
                      width: size.width, height: size.height)
    }

    static func edge(of dock: CGRect, on screen: NSScreen) -> Edge {
        let f = screen.frame
        if abs(dock.minY - f.minY) < 40 || dock.width > dock.height { return .bottom }
        return abs(dock.minX - f.minX) < abs(f.maxX - dock.maxX) ? .left : .right
    }

    private static func role(of element: AXUIElement) -> String? {
        var value: CFTypeRef?
        AXUIElementCopyAttributeValue(element, kAXRoleAttribute as CFString, &value)
        return value as? String
    }
}
