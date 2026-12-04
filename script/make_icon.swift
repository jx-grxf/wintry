import AppKit

// Renders Resources/AppIcon.icns: a night-blue squircle with a white snowflake.
let sizes = [16, 32, 64, 128, 256, 512, 1024]
let out = URL(fileURLWithPath: CommandLine.arguments[1])
try? FileManager.default.createDirectory(at: out, withIntermediateDirectories: true)

func render(_ px: Int) -> Data {
    let s = CGFloat(px)
    let image = NSImage(size: NSSize(width: s, height: s), flipped: false) { rect in
        let inset = s * 0.1
        let body = rect.insetBy(dx: inset, dy: inset)
        let path = NSBezierPath(roundedRect: body, xRadius: body.width * 0.225, yRadius: body.width * 0.225)
        NSGraphicsContext.current?.saveGraphicsState()
        let shadow = NSShadow()
        shadow.shadowBlurRadius = s * 0.025
        shadow.shadowOffset = NSSize(width: 0, height: -s * 0.01)
        shadow.shadowColor = NSColor.black.withAlphaComponent(0.35)
        shadow.set()
        NSColor(red: 0.07, green: 0.12, blue: 0.26, alpha: 1).setFill()
        path.fill()
        NSGraphicsContext.current?.restoreGraphicsState()
        NSGradient(colors: [NSColor(red: 0.16, green: 0.30, blue: 0.58, alpha: 1),
                            NSColor(red: 0.05, green: 0.09, blue: 0.22, alpha: 1)])!.draw(in: path, angle: -90)
        let config = NSImage.SymbolConfiguration(pointSize: body.width * 0.52, weight: .medium)
            .applying(.init(paletteColors: [.white]))
        if let flake = NSImage(systemSymbolName: "snowflake", accessibilityDescription: nil)?.withSymbolConfiguration(config) {
            let f = flake.size
            flake.draw(in: NSRect(x: rect.midX - f.width / 2, y: rect.midY - f.height / 2, width: f.width, height: f.height))
        }
        return true
    }
    let rep = NSBitmapImageRep(data: image.tiffRepresentation!)!
    return rep.representation(using: .png, properties: [:])!
}

for px in sizes {
    let data = render(px)
    if px <= 512 { try! data.write(to: out.appendingPathComponent("icon_\(px)x\(px).png")) }
    if px >= 32 { try! data.write(to: out.appendingPathComponent("icon_\(px / 2)x\(px / 2)@2x.png")) }
}
