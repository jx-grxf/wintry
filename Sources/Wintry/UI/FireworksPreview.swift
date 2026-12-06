import SwiftUI

/// A small looping show for the New Year pane. Every burst is a closed-form
/// function of time, so the preview needs no state and costs nothing when paused.
struct FireworksPreview: View {
    var intensity: Double
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    private static let colors: [Color] = FireworkPalette.colors.map {
        Color(red: Double($0.x), green: Double($0.y), blue: Double($0.z))
    }

    var body: some View {
        TimelineView(.animation(minimumInterval: 1.0 / 60, paused: reduceMotion)) { context in
            Canvas { ctx, size in
                ctx.blendMode = .plusLighter
                draw(in: &ctx, size: size, time: context.date.timeIntervalSinceReferenceDate.truncatingRemainder(dividingBy: 10_000))
            }
        }
        .frame(height: 150)
        .background(
            LinearGradient(colors: [Color(red: 0.02, green: 0.02, blue: 0.07), Color(red: 0.07, green: 0.06, blue: 0.18)],
                           startPoint: .top, endPoint: .bottom),
            in: .rect(cornerRadius: 11, style: .continuous))
        .clipShape(.rect(cornerRadius: 11, style: .continuous))
        .accessibilityLabel("Preview of the fireworks")
    }

    private func draw(in ctx: inout GraphicsContext, size: CGSize, time: Double) {
        let interval = 1.5 - intensity * 0.9
        let current = Int(time / interval)
        // Bursts live 2.6 s, so the last few launches are still visible.
        let alive = Int((2.6 / interval).rounded(.up))
        for n in max(0, current - alive)...current {
            let age = time - Double(n) * interval
            guard age >= 0 else { continue }
            drawBurst(n, age: age, in: &ctx, size: size)
        }
    }

    private func drawBurst(_ n: Int, age: Double, in ctx: inout GraphicsContext, size: CGSize) {
        let seed = Double(n)
        let rise = 0.7
        let x = (0.15 + 0.7 * frac(seed * 0.618)) * size.width
        let apex = (0.25 + 0.3 * frac(seed * 0.377)) * size.height
        let color = Self.colors[n % Self.colors.count]

        if age < rise {
            let u = age / rise
            let y = size.height - (size.height - apex) * (1 - (1 - u) * (1 - u))
            dot(&ctx, CGPoint(x: x, y: y), radius: 2.2, color: Color(red: 1, green: 0.75, blue: 0.35), alpha: 1)
            return
        }
        let t = age - rise
        let life = 1.9
        guard t < life else { return }
        let fade = 1 - t / life
        if t < 0.5 {
            dot(&ctx, CGPoint(x: x, y: apex), radius: 60, color: color, alpha: 0.18 * (1 - t / 0.5))
        }
        let count = 44
        let speed = 55 + 25 * frac(seed * 0.91)
        // Drag slows the sparks; gravity pulls them down as they fade.
        let travel = speed * (1 - exp(-2.2 * t)) / 2.2 * 1.6
        let drop = 14 * t * t
        for k in 0..<count {
            let a = Double(k) / Double(count) * 2 * .pi
            let r = travel * (0.75 + 0.25 * frac(Double(k) * 0.7548 + seed))
            let p = CGPoint(x: x + cos(a) * r, y: apex + sin(a) * r + drop)
            let flicker = frac(Double(k) * 0.31 + t * 9) < 0.15 ? 0.3 : 1
            dot(&ctx, p, radius: 1.6, color: color, alpha: fade * flicker)
        }
    }

    private func dot(_ ctx: inout GraphicsContext, _ p: CGPoint, radius: Double, color: Color, alpha: Double) {
        let glow = radius * 3.5
        ctx.fill(Path(ellipseIn: CGRect(x: p.x - glow, y: p.y - glow, width: glow * 2, height: glow * 2)),
                 with: .radialGradient(Gradient(colors: [color.opacity(alpha * 0.55), color.opacity(0)]),
                                       center: p, startRadius: 0, endRadius: glow))
        ctx.fill(Path(ellipseIn: CGRect(x: p.x - radius, y: p.y - radius, width: radius * 2, height: radius * 2)),
                 with: .color(.white.opacity(alpha * 0.9)))
    }

    private func frac(_ v: Double) -> Double { v - v.rounded(.down) }
}
