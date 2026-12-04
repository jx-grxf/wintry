import SwiftUI

extension LightPalette {
    var swiftUIColors: [Color] {
        colors.map { Color(red: Double($0.x), green: Double($0.y), blue: Double($0.z)) }
    }
}

/// Palette choice as colour chips instead of a text menu.
struct PaletteRow: View {
    @Binding var selection: LightPalette

    var body: some View {
        HStack(spacing: 8) {
            ForEach(LightPalette.allCases) { palette in
                Button {
                    selection = palette
                } label: {
                    HStack(spacing: -3) {
                        ForEach(Array(palette.swiftUIColors.prefix(4).enumerated()), id: \.offset) { _, color in
                            Circle()
                                .fill(color)
                                .frame(width: 11, height: 11)
                                .overlay(Circle().strokeBorder(.black.opacity(0.25), lineWidth: 0.5))
                        }
                    }
                    .padding(.horizontal, 7)
                    .frame(height: 24)
                    .background(Color.primary.opacity(selection == palette ? 0.12 : 0.04), in: .capsule)
                    .overlay(Capsule().strokeBorder(selection == palette ? Color.accentColor : .clear, lineWidth: 1.5))
                }
                .buttonStyle(.plain)
                .help(palette.title)
                .accessibilityLabel(palette.title)
                .accessibilityAddTraits(selection == palette ? .isSelected : [])
            }
        }
        .animation(.snappy(duration: 0.16), value: selection)
    }
}

/// A small live string of lights that follows the current settings.
struct LightPreview: View {
    let settings: LightSettings
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    private let phases: [(Float, Float)] = (0..<40).map { i in
        let x = Float(i)
        return ((x * 2.399).truncatingRemainder(dividingBy: 6.283), 0.7 + (x * 0.618).truncatingRemainder(dividingBy: 1.5))
    }

    var body: some View {
        TimelineView(.animation(minimumInterval: 1.0 / 30, paused: reduceMotion || settings.pattern == .steady)) { context in
            Canvas { ctx, size in
                draw(in: &ctx, size: size, time: Float(context.date.timeIntervalSinceReferenceDate.truncatingRemainder(dividingBy: 10_000)))
            }
        }
        .frame(height: 92)
        .background(Color.black.opacity(0.85), in: .rect(cornerRadius: 11, style: .continuous))
        .opacity(settings.enabled ? 1 : 0.45)
        .accessibilityLabel("Preview of the light string")
    }

    private func draw(in ctx: inout GraphicsContext, size: CGSize, time: Float) {
        let colors = settings.palette.swiftUIColors
        let top: CGFloat = 18
        let width = size.width
        let swag = 70 + settings.swagWidth * 210
        let swags = max(1, (width / swag).rounded())
        let swagWidth = width / swags
        let depth = 3 + settings.swagDepth * 26
        func y(_ x: CGFloat) -> CGFloat {
            let u = x.truncatingRemainder(dividingBy: swagWidth) / swagWidth
            return top + 4 * u * (1 - u) * depth
        }

        var cable = Path()
        cable.move(to: CGPoint(x: 0, y: top))
        stride(from: CGFloat(0), through: width, by: 4).forEach { cable.addLine(to: CGPoint(x: $0, y: y($0))) }
        let cableRGB = settings.cableColor.rgb
        ctx.stroke(cable, with: .color(Color(red: Double(cableRGB.x), green: Double(cableRGB.y), blue: Double(cableRGB.z))),
                   lineWidth: 0.8 + settings.cableThickness * 1.8)

        let spacing = 18 + settings.spacing * 32
        let count = max(2, Int(width / spacing))
        let step = width / CGFloat(count)
        let w = 6.5 + settings.bulbSize * 9
        let bulb: CGSize = switch settings.style {
        case .classic: CGSize(width: w, height: w * 1.55)
        case .fairy: CGSize(width: w * 0.55, height: w * 0.55)
        case .globe: CGSize(width: w * 1.05, height: w * 1.05)
        }

        for i in 0..<count {
            let x = step * (CGFloat(i) + 0.5)
            let hang = CGPoint(x: x, y: y(x))
            let (phase, rate) = phases[i % phases.count]
            let light = CGFloat(settings.pattern.brightness(index: i, time: time, phase: phase, rate: rate,
                                                            speed: Float(settings.patternSpeed)))
            let color = colors[i % colors.count]
            let neck: CGFloat = settings.style == .fairy ? w * 0.1 : w * 0.55
            let center = CGPoint(x: hang.x, y: hang.y + neck + bulb.height * 0.45)

            if settings.style != .fairy {
                let socket = CGRect(x: hang.x - w * 0.29, y: hang.y, width: w * 0.58, height: w * 0.6)
                ctx.fill(Path(roundedRect: socket, cornerRadius: 1.4),
                         with: .color(Color(red: Double(cableRGB.x) * 1.15 + 0.03, green: Double(cableRGB.y) * 1.15 + 0.03,
                                            blue: Double(cableRGB.z) * 1.15 + 0.03)))
            }
            let rect = CGRect(x: center.x - bulb.width / 2, y: center.y - bulb.height / 2, width: bulb.width, height: bulb.height)
            var glow = ctx
            glow.addFilter(.blur(radius: bulb.height * 0.9))
            glow.fill(Path(ellipseIn: rect.insetBy(dx: -bulb.width * 0.4, dy: -bulb.height * 0.3)),
                      with: .color(color.opacity(Double(light) * 0.85)))
            let shape = settings.style == .classic ? Path(roundedRect: rect, cornerSize: CGSize(width: bulb.width / 2, height: bulb.height / 2.4))
                                                   : Path(ellipseIn: rect)
            ctx.fill(shape, with: .color(color.opacity(0.35 + Double(light) * 0.65)))
            ctx.fill(Path(ellipseIn: rect.insetBy(dx: bulb.width * 0.3, dy: bulb.height * 0.3)),
                     with: .color(.white.opacity(Double(light) * 0.55)))
        }
    }
}
