#!/usr/bin/env xcrun swift
// Renders design/dmg/background.tiff (660×400 @1x and @2x).
// Finder draws icon labels in dark text on a picture background, even in Dark
// Mode, so the background stays light. Layout matches script/package-dmg.sh:
// app icon at (170, 190), Applications link at (490, 190).
import AppKit

let out = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
let size = CGSize(width: 660, height: 400)

func render(scale: CGFloat) -> Data {
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(size.width * scale), pixelsHigh: Int(size.height * scale),
                               bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                               colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    rep.size = size
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    let rect = CGRect(origin: .zero, size: size)

    NSGradient(colors: [NSColor(srgbRed: 0.86, green: 0.91, blue: 0.98, alpha: 1),
                        NSColor(srgbRed: 0.97, green: 0.98, blue: 1.0, alpha: 1)])!.draw(in: rect, angle: 90)

    var seed: UInt64 = 7
    func rand() -> CGFloat {
        seed = seed &* 6364136223846793005 &+ 1442695040888963407
        return CGFloat(seed >> 33) / CGFloat(1 << 31)
    }
    for _ in 0..<90 {
        let d = 2 + rand() * 6
        let p = CGPoint(x: rand() * size.width, y: 60 + rand() * (size.height - 60))
        NSColor(srgbRed: 0.55, green: 0.68, blue: 0.9, alpha: 0.12 + rand() * 0.2).setFill()
        NSBezierPath(ovalIn: CGRect(x: p.x - d / 2, y: p.y - d / 2, width: d, height: d)).fill()
    }

    let drift = NSBezierPath()
    drift.move(to: CGPoint(x: 0, y: 0))
    drift.line(to: CGPoint(x: 0, y: 58))
    drift.curve(to: CGPoint(x: 260, y: 52), controlPoint1: CGPoint(x: 80, y: 78), controlPoint2: CGPoint(x: 170, y: 40))
    drift.curve(to: CGPoint(x: 660, y: 64), controlPoint1: CGPoint(x: 380, y: 66), controlPoint2: CGPoint(x: 540, y: 86))
    drift.line(to: CGPoint(x: 660, y: 0))
    drift.close()
    NSColor.white.setFill()
    drift.fill()

    let arrow = NSBezierPath()
    arrow.lineWidth = 3
    arrow.lineCapStyle = .round
    arrow.lineJoinStyle = .round
    arrow.move(to: CGPoint(x: 280, y: 210))
    arrow.line(to: CGPoint(x: 378, y: 210))
    arrow.move(to: CGPoint(x: 364, y: 222))
    arrow.line(to: CGPoint(x: 380, y: 210))
    arrow.line(to: CGPoint(x: 364, y: 198))
    NSColor(srgbRed: 0.25, green: 0.38, blue: 0.62, alpha: 0.55).setStroke()
    arrow.stroke()

    let title = NSAttributedString(string: "Drag Wintry into Applications", attributes: [
        .font: NSFont.systemFont(ofSize: 17, weight: .semibold),
        .foregroundColor: NSColor(srgbRed: 0.12, green: 0.18, blue: 0.32, alpha: 1),
    ])
    let t = title.size()
    title.draw(at: CGPoint(x: (size.width - t.width) / 2, y: 330))

    NSGraphicsContext.restoreGraphicsState()
    return rep.representation(using: .png, properties: [:])!
}

try FileManager.default.createDirectory(at: out, withIntermediateDirectories: true)
try render(scale: 1).write(to: out.appendingPathComponent("background.png"))
try render(scale: 2).write(to: out.appendingPathComponent("background@2x.png"))
