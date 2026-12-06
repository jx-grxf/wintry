import CoreGraphics
import simd

private struct Rocket {
    var p: SIMD2<Float>
    var v: SIMD2<Float>
    var burstAt: Float
    var shell: Shell
    var color: SIMD3<Float>
    var trailCarry: Float = 0
}

private struct Spark {
    var p: SIMD2<Float>
    var v: SIMD2<Float>
    var life: Float
    var maxLife: Float
    var size: Float
    var color: SIMD3<Float>
    var drag: Float
    var gravity: Float
    /// Glitter sparks flicker instead of fading smoothly.
    var flicker: Bool
    var trails: Bool
}

enum Shell: CaseIterable {
    case peony, ring, willow, crackle, palm
}

enum FireworkPalette {
    static let colors: [SIMD3<Float>] = [
        SIMD3(1.0, 0.3, 0.32), SIMD3(0.3, 0.85, 0.5), SIMD3(1.0, 0.78, 0.3),
        SIMD3(0.35, 0.6, 1.0), SIMD3(0.85, 0.4, 1.0), SIMD3(0.95, 0.95, 1.0),
        SIMD3(1.0, 0.55, 0.2),
    ]
    static let gold = SIMD3<Float>(1.0, 0.72, 0.32)
}

/// Rockets rise from the bottom of the screen and burst into sparks. A show
/// runs for `duration` seconds, ends with a short finale and goes idle once
/// the last spark has faded.
final class FireworksScene: OverlayScene {
    private let size: SIMD2<Float>
    private let duration: Float
    private let intensity: Float
    private var elapsed: Float = 0
    private var nextLaunch: Float = 0.2
    private var rockets: [Rocket] = []
    private var sparks: [Spark] = []
    private var rng = RNG()

    static let capacity = 12_000

    init(frame: CGRect, duration: Double, intensity: Double) {
        size = SIMD2(Float(frame.width), Float(frame.height))
        self.duration = Float(duration)
        self.intensity = Float(intensity)
    }

    func wantsWake(cursorGlobal: CGPoint) -> Bool { false }

    func step(_ input: FrameInput, into batch: inout SpriteBatch) -> SceneActivity {
        let dt = input.dt
        elapsed += dt
        let saving = input.world.power.saving
        let finale = elapsed > duration - 4 && elapsed < duration

        if elapsed < duration {
            nextLaunch -= dt
            if nextLaunch <= 0 {
                let volley = finale ? Int(rng.range(2, 4)) : (rng.unit() < 0.2 ? 2 : 1)
                for _ in 0..<volley { launch() }
                let base: Float = finale ? 0.18 : 1.25 - 0.8 * intensity
                nextLaunch = base * rng.range(0.6, 1.4) * (saving ? 1.8 : 1)
            }
        }

        updateRockets(dt: dt)
        updateSparks(dt: dt)
        draw(into: &batch)

        if elapsed >= duration && rockets.isEmpty && sparks.isEmpty { return .idle }
        return .animating
    }

    var isFinished: Bool { elapsed >= duration && rockets.isEmpty && sparks.isEmpty }

    // MARK: Simulation

    private func launch() {
        let x = rng.range(0.12, 0.88) * size.x
        let apex = rng.range(0.52, 0.86) * size.y
        // Speed that reaches the apex under gravity: v = sqrt(2 g h).
        let g: Float = 260
        let vy = sqrtf(2 * g * apex)
        let color = FireworkPalette.colors[Int(rng.next() % UInt64(FireworkPalette.colors.count))]
        rockets.append(Rocket(p: SIMD2(x, -4), v: SIMD2(rng.signed() * 30, vy),
                              burstAt: vy / g * rng.range(0.92, 1.0),
                              shell: Shell.allCases[Int(rng.next() % UInt64(Shell.allCases.count))],
                              color: color))
    }

    private func updateRockets(dt: Float) {
        var i = 0
        while i < rockets.count {
            var r = rockets[i]
            r.v.y -= 260 * dt
            r.p += r.v * dt
            r.burstAt -= dt
            r.trailCarry += dt * 70
            while r.trailCarry >= 1 {
                r.trailCarry -= 1
                sparks.append(Spark(p: r.p + SIMD2(rng.signed() * 1.5, rng.range(-4, 0)),
                                    v: SIMD2(rng.signed() * 12, rng.range(-50, -10)),
                                    life: rng.range(0.3, 0.6), maxLife: 0.6, size: rng.range(1.6, 2.6),
                                    color: FireworkPalette.gold, drag: 2, gravity: 60,
                                    flicker: true, trails: false))
            }
            if r.burstAt <= 0 {
                burst(r)
                rockets.swapAt(i, rockets.count - 1)
                rockets.removeLast()
                continue
            }
            rockets[i] = r
            i += 1
        }
    }

    private func burst(_ r: Rocket) {
        // Each spark draws up to three sprites.
        let room = Self.capacity / 3 - sparks.count
        guard room > 40 else { return }
        let scale = min(size.x, size.y) / 900
        let speed = rng.range(170, 260) * max(0.7, scale)
        switch r.shell {
        case .peony, .crackle:
            let count = min(room, Int(rng.range(130, 190)))
            let second = rng.unit() < 0.35
                ? FireworkPalette.colors[Int(rng.next() % UInt64(FireworkPalette.colors.count))] : r.color
            for k in 0..<count {
                // Uniform on a sphere, projected: looks round instead of a flat disc.
                let z = rng.signed()
                let a = rng.range(0, 2 * .pi)
                let rr = sqrtf(max(0, 1 - z * z))
                let dir = SIMD2(cosf(a) * rr, sinf(a) * rr)
                sparks.append(Spark(p: r.p, v: dir * speed * rng.range(0.72, 1.05) + r.v * 0.2,
                                    life: rng.range(1.4, 2.0), maxLife: 2.0, size: rng.range(2.6, 3.6),
                                    color: k % 2 == 0 ? r.color : second, drag: 1.6, gravity: 70,
                                    flicker: r.shell == .crackle, trails: true))
            }
        case .ring:
            let count = min(room, 70)
            let tilt = rng.range(0, .pi)
            let squash = rng.range(0.35, 1)
            for k in 0..<count {
                let a = Float(k) / Float(count) * 2 * .pi
                var dir = SIMD2(cosf(a), sinf(a) * squash)
                dir = SIMD2(dir.x * cosf(tilt) - dir.y * sinf(tilt), dir.x * sinf(tilt) + dir.y * cosf(tilt))
                sparks.append(Spark(p: r.p, v: dir * speed, life: rng.range(1.3, 1.7), maxLife: 1.7,
                                    size: 3.2, color: r.color, drag: 1.5, gravity: 55,
                                    flicker: false, trails: true))
            }
        case .willow:
            let count = min(room, 110)
            for _ in 0..<count {
                let a = rng.range(0, 2 * .pi)
                let s = speed * rng.range(0.5, 0.85)
                sparks.append(Spark(p: r.p, v: SIMD2(cosf(a), sinf(a)) * s, life: rng.range(2.6, 3.4),
                                    maxLife: 3.4, size: 2.6, color: FireworkPalette.gold, drag: 2.4,
                                    gravity: 45, flicker: true, trails: true))
            }
        case .palm:
            let arms = 7
            for arm in 0..<arms {
                let a = Float(arm) / Float(arms) * 2 * .pi + rng.range(-0.15, 0.15)
                for j in 0..<10 {
                    let s = speed * (0.6 + Float(j) * 0.05)
                    sparks.append(Spark(p: r.p, v: SIMD2(cosf(a), sinf(a)) * s, life: rng.range(1.6, 2.2),
                                        maxLife: 2.2, size: 3.4 - Float(j) * 0.12, color: r.color,
                                        drag: 1.8, gravity: 80, flicker: false, trails: true))
                }
            }
        }
        // A white flash, then the colour lights up the sky around the burst.
        sparks.append(Spark(p: r.p, v: .zero, life: 0.16, maxLife: 0.16, size: 140 * max(0.7, scale),
                            color: SIMD3(1, 0.96, 0.9), drag: 0, gravity: 0, flicker: false, trails: false))
        let sky = r.shell == .willow ? FireworkPalette.gold : r.color
        sparks.append(Spark(p: r.p, v: .zero, life: 0.9, maxLife: 0.9, size: 520 * max(0.7, scale),
                            color: sky, drag: 0, gravity: 0, flicker: false, trails: false))
    }

    private func updateSparks(dt: Float) {
        var i = 0
        while i < sparks.count {
            var s = sparks[i]
            s.life -= dt
            if s.life <= 0 {
                sparks.swapAt(i, sparks.count - 1)
                sparks.removeLast()
                continue
            }
            s.v *= max(0, 1 - s.drag * dt)
            s.v.y -= s.gravity * dt
            s.p += s.v * dt
            sparks[i] = s
            i += 1
        }
    }

    // MARK: Drawing

    private func draw(into batch: inout SpriteBatch) {
        for r in rockets {
            batch.add(Sprite(kind: .light, center: r.p, size: SIMD2(repeating: 22),
                             color: SIMD4(FireworkPalette.gold, 1), params: SIMD4(1.4, 0, 0, 0)))
        }
        for s in sparks {
            let t = s.life / s.maxLife
            var bright = min(1, t * 1.6)
            if s.flicker { bright *= rng.unit() < 0.35 ? 0.15 : 1 }
            if s.size > 40 {
                batch.add(Sprite(kind: .light, center: s.p, size: SIMD2(repeating: s.size),
                                 color: SIMD4(s.color, 1), params: SIMD4(t * t * (s.size > 300 ? 0.22 : 0.6), 0, 0, 0)))
                continue
            }
            let speed = simd_length(s.v)
            if s.trails && speed > 20 {
                // A streak stretched along the velocity reads as motion blur.
                let length = min(60, 6 + speed * 0.12)
                let angle = atan2f(s.v.y, s.v.x)
                batch.add(Sprite(kind: .light, center: s.p - simd_normalize(s.v) * length * 0.35,
                                 size: SIMD2(length, s.size * 2.6), color: SIMD4(s.color, 1),
                                 rotation: angle, params: SIMD4(bright * 1.1, 0, 0, 0)))
            }
            batch.add(Sprite(kind: .light, center: s.p, size: SIMD2(repeating: s.size * 7),
                             color: SIMD4(s.color, 1), params: SIMD4(bright * 0.7, 0, 0, 0)))
            let hot = s.color * 0.3 + SIMD3(repeating: 0.7)
            batch.add(Sprite(kind: .light, center: s.p, size: SIMD2(repeating: s.size * 2.2),
                             color: SIMD4(hot, 1), params: SIMD4(bright * 1.7, 0, 0, 0)))
        }
    }
}
