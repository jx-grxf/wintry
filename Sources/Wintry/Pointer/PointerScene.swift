import CoreGraphics
import simd

private struct Mote {
    var p: SIMD2<Float>
    var v: SIMD2<Float>
    var size: Float
    var life: Float
    var maxLife: Float
    var rot: Float
    var spin: Float
    var color: SIMD3<Float>
}

/// Particles that follow the pointer. Only runs while the pointer moves or
/// particles are still alive.
final class PointerScene: OverlayScene {
    private let globalFrame: CGRect
    private var motes: [Mote] = []
    private var rng = RNG()
    private var lastCursor: SIMD2<Float>?
    private var carry: Float = 0

    static let capacity = 6_000

    init(globalFrame: CGRect) {
        self.globalFrame = globalFrame
    }

    func wantsWake(cursorGlobal: CGPoint) -> Bool {
        globalFrame.insetBy(dx: -4, dy: -4).contains(cursorGlobal)
    }

    func step(_ input: FrameInput, into batch: inout SpriteBatch) -> SceneActivity {
        let settings = input.world.settings.pointer
        let size = SIMD2(Float(globalFrame.width), Float(globalFrame.height))
        let cursor = input.cursor
        let inside = cursor.x >= 0 && cursor.y >= 0 && cursor.x <= size.x && cursor.y <= size.y

        if settings.enabled, inside, let last = lastCursor {
            let travel = simd_distance(cursor, last)
            if travel > 0.5, travel < 600 {
                let density: Float = input.world.power.saving ? 0.05 : 0.11
                carry += travel * density * (0.3 + Float(settings.intensity) * 1.4)
                while carry >= 1 {
                    carry -= 1
                    let along = last + (cursor - last) * rng.unit()
                    emit(settings.effect, at: along, velocity: input.cursorVelocity)
                }
            }
        }
        lastCursor = inside ? cursor : nil

        update(dt: input.dt, effect: settings.effect)
        draw(settings.effect, into: &batch)
        return motes.isEmpty && !(inside && simd_length(input.cursorVelocity) > 5) ? .idle : .animating
    }

    private func emit(_ effect: PointerEffect, at p: SIMD2<Float>, velocity: SIMD2<Float>) {
        guard motes.count < Self.capacity else { return }
        let back = -velocity * 0.08
        switch effect {
        case .snowfall:
            motes.append(Mote(p: p + SIMD2(rng.signed() * 6, rng.signed() * 6),
                              v: back * 0.5 + SIMD2(rng.signed() * 18, rng.range(-30, -8)),
                              size: rng.range(3, 7.5), life: 1.8, maxLife: 1.8,
                              rot: rng.range(0, 6.3), spin: rng.signed() * 2, color: SIMD3(0.95, 0.98, 1)))
        case .sparkles:
            let gold = rng.unit() < 0.6
            motes.append(Mote(p: p + SIMD2(rng.signed() * 9, rng.signed() * 9),
                              v: back * 0.3 + SIMD2(rng.signed() * 25, rng.signed() * 25),
                              size: rng.range(5, 12), life: rng.range(0.5, 1.0), maxLife: 1.0,
                              rot: rng.range(0, 0.8), spin: rng.signed() * 1.5,
                              color: gold ? SIMD3(1, 0.85, 0.45) : SIMD3(0.9, 0.95, 1)))
        case .confetti:
            let colors: [SIMD3<Float>] = [SIMD3(1, 0.25, 0.3), SIMD3(0.2, 0.8, 0.45), SIMD3(1, 0.8, 0.2),
                                          SIMD3(0.3, 0.55, 1), SIMD3(0.85, 0.35, 1)]
            motes.append(Mote(p: p, v: back + SIMD2(rng.signed() * 140, rng.range(60, 220)),
                              size: rng.range(4, 7), life: 2.2, maxLife: 2.2,
                              rot: rng.range(0, 6.3), spin: rng.signed() * 9,
                              color: colors[Int(rng.next() % UInt64(colors.count))]))
        case .comet:
            motes.append(Mote(p: p, v: back * 0.2, size: rng.range(16, 26), life: 0.45, maxLife: 0.45,
                              rot: 0, spin: 0, color: SIMD3(0.55, 0.8, 1)))
        case .fireworks:
            // Mostly a gold fuse trail, now and then a small burst.
            if rng.unit() < 0.08 {
                let color = FireworkPalette.colors[Int(rng.next() % UInt64(FireworkPalette.colors.count))]
                for k in 0..<18 {
                    let a = Float(k) / 18 * 2 * .pi + rng.range(-0.1, 0.1)
                    motes.append(Mote(p: p, v: SIMD2(cosf(a), sinf(a)) * rng.range(70, 110),
                                      size: rng.range(2.4, 3.2), life: rng.range(0.7, 1.0), maxLife: 1.0,
                                      rot: 0, spin: 0, color: color))
                }
            } else {
                motes.append(Mote(p: p + SIMD2(rng.signed() * 3, rng.signed() * 3),
                                  v: back * 0.2 + SIMD2(rng.signed() * 20, rng.range(-40, 0)),
                                  size: rng.range(1.6, 2.4), life: rng.range(0.3, 0.55), maxLife: 0.55,
                                  rot: 0, spin: 0, color: FireworkPalette.gold))
            }
        }
    }

    private func update(dt: Float, effect: PointerEffect) {
        var i = 0
        while i < motes.count {
            var m = motes[i]
            m.life -= dt
            if m.life <= 0 {
                motes.swapAt(i, motes.count - 1)
                motes.removeLast()
                continue
            }
            switch effect {
            case .snowfall:
                m.v.y += (-26 - m.v.y) * min(1, dt * 2)
                m.v.x *= 1 - dt
            case .sparkles:
                m.v *= 1 - 2 * dt
            case .confetti:
                m.v.y -= 420 * dt
                m.v *= 1 - 1.6 * dt
            case .comet:
                m.v *= 1 - 4 * dt
            case .fireworks:
                m.v *= max(0, 1 - 2.2 * dt)
                m.v.y -= 70 * dt
            }
            m.p += m.v * dt
            m.rot += m.spin * dt
            motes[i] = m
            i += 1
        }
    }

    private func draw(_ effect: PointerEffect, into batch: inout SpriteBatch) {
        for m in motes {
            let t = m.life / m.maxLife
            switch effect {
            case .snowfall:
                batch.add(Sprite(kind: .crystal, center: m.p, size: SIMD2(repeating: m.size),
                                 color: SIMD4(m.color, min(1, t * 2) * 0.9), rotation: m.rot))
            case .sparkles:
                let twinkle = 0.6 + 0.4 * sinf(m.life * 22)
                batch.add(Sprite(kind: .sparkle, center: m.p, size: SIMD2(repeating: m.size * (0.4 + 0.6 * t)),
                                 color: SIMD4(m.color, t * twinkle), rotation: m.rot))
            case .confetti:
                let flip = abs(cosf(m.rot * 0.7))
                batch.add(Sprite(kind: .roundedRect, center: m.p, size: SIMD2(m.size, m.size * 0.55 * (0.2 + 0.8 * flip)),
                                 color: SIMD4(m.color * (0.75 + 0.25 * flip), min(1, t * 3)), rotation: m.rot,
                                 params: SIMD4(0.8, 0, 0, 0)))
            case .comet:
                batch.add(Sprite(kind: .glow, center: m.p, size: SIMD2(repeating: m.size * (0.3 + 0.7 * t)),
                                 color: SIMD4(m.color, 1), params: SIMD4(t * 0.9, 0, 0, 0)))
            case .fireworks:
                let bright = min(1, t * 1.6) * (rng.unit() < 0.2 ? 0.3 : 1)
                batch.add(Sprite(kind: .light, center: m.p, size: SIMD2(repeating: m.size * 5),
                                 color: SIMD4(m.color, 1), params: SIMD4(bright * 0.55, 0, 0, 0)))
                batch.add(Sprite(kind: .light, center: m.p, size: SIMD2(repeating: m.size * 1.8),
                                 color: SIMD4(m.color * 0.35 + SIMD3(repeating: 0.65), 1),
                                 params: SIMD4(bright * 1.3, 0, 0, 0)))
            }
        }
    }
}
