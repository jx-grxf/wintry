import CoreGraphics
import simd

private struct Flake {
    enum Kind: UInt8 { case soft, crystal, bokeh }
    var p: SIMD2<Float>
    var v: SIMD2<Float>
    var size: Float
    var depth: Float
    var speed: Float
    var phase: Float
    var swayRate: Float
    var rot: Float
    var spin: Float
    var kind: Kind
}

private struct Particle {
    enum Kind: UInt8 { case chunk, puff }
    var p: SIMD2<Float>
    var v: SIMD2<Float>
    var size: Float
    var life: Float
    var maxLife: Float
    var kind: Kind
}

private struct WindowPile {
    var field: Heightfield
    var top: Float
    var minX: Float
    var width: Float
    var visible: [ClosedRange<Float>]

    func isVisible(_ x: Float) -> Bool {
        for r in visible where r.contains(x) { return true }
        return false
    }
}

final class SnowScene: OverlayScene {
    private let origin: CGPoint
    private let size: SIMD2<Float>
    private let allowsWindowPiles: Bool
    /// Window tops at or above this line touch the menu bar (maximised
    /// windows); snow there would cover the menu bar.
    private let highestSurface: Float
    private var cap: [Float] = []
    private var icicles: [(x: Float, length: Float, width: Float)] = []

    private var rng = RNG()
    private var flakes: [Flake] = []
    private var particles: [Particle] = []
    private var piles: [CGWindowID: WindowPile] = [:]
    private var bottom: Heightfield?
    private var windowsGeneration = -1
    private var lastWindowSync: Double = 0
    private var frame = 0

    private var settings = SnowSettings()
    private var desiredCount = 0
    private var hasFilled = false

    private var gustX: Float = -10_000
    private var gustDir: Float = 1
    private var gustStrength: Float = 0
    private var flurryUntil: Double = 0
    private var shakeTimes: [Double] = []
    private var lastShakeSign: Float = 0

    static let capacity = 20_000

    init(frame: CGRect, menuBarHeight: CGFloat, allowsWindowPiles: Bool) {
        origin = frame.origin
        size = SIMD2(Float(frame.width), Float(frame.height))
        self.allowsWindowPiles = allowsWindowPiles
        highestSurface = Float(frame.height - menuBarHeight) - 2
        buildCap()
    }

    /// A fixed ragged profile; it never changes, so it costs one sprite per column.
    private func buildCap() {
        let count = Int(size.x / Heightfield.binWidth) + 1
        let p1 = rng.range(0, 6.3), p2 = rng.range(0, 6.3), p3 = rng.range(0, 6.3)
        cap = (0..<count).map { i in
            let x = Float(i) * Heightfield.binWidth
            let wave = sinf(x * 0.011 + p1) * 1.2 + sinf(x * 0.047 + p2) * 0.8 + sinf(x * 0.13 + p3) * 0.45
            return max(0.8, 3.2 + wave)
        }
        var x: Float = rng.range(20, 120)
        while x < size.x - 10 {
            icicles.append((x, rng.range(3, 11), rng.range(1.6, 2.8)))
            x += rng.range(60, 260)
        }
    }

    func wantsWake(cursorGlobal: CGPoint) -> Bool { false }

    // MARK: Frame

    func step(_ input: FrameInput, into batch: inout SpriteBatch) -> SceneActivity {
        frame += 1
        settings = input.world.settings.snow
        let enabled = settings.enabled && !input.world.power.displaysAsleep
        let dt = input.dt
        let time = input.time
        let flurry = time < flurryUntil

        desiredCount = enabled ? flakeCount(saving: input.world.power.saving, flurry: flurry) : 0
        fillFlakes()
        detectShake(input)

        if input.world.windowsGeneration != windowsGeneration {
            let elapsed = Float(max(time - lastWindowSync, 1.0 / 60))
            syncPiles(input.world, enabled: enabled, elapsed: elapsed)
            windowsGeneration = input.world.windowsGeneration
            lastWindowSync = time
        }
        updateBottom(enabled: enabled)

        let wind = windField(time: Float(time), dt: dt, flurry: flurry)
        updateFlakes(input, wind: wind)
        sweepPiles(input)
        updateParticles(dt: dt, wind: wind.base)

        if !enabled {
            for i in piles.values.indices { piles.values[i].field.melt(24 * dt) }
            bottom?.melt(24 * dt)
            piles = piles.filter { !$0.value.field.isEmpty }
            if bottom?.isEmpty == true { bottom = nil }
        } else if frame % 3 == 0 {
            for i in piles.values.indices { piles.values[i].field.relax() }
            bottom?.relax(maxSlope: 0.9)
        }

        emit(into: &batch, time: Float(time))

        if enabled || !flakes.isEmpty || !particles.isEmpty || !piles.isEmpty || bottom != nil {
            return .animating
        }
        return .idle
    }

    // MARK: Flakes

    private var baseSize: Float { 3.2 + Float(settings.flakeSize) * 8 }
    private var baseFall: Float { 22 + Float(settings.fallSpeed) * 150 }

    private func flakeCount(saving: Bool, flurry: Bool) -> Int {
        let megaPoints = size.x * size.y / 1_000_000
        // Curved so the lower half of the slider stays calm: 0.3 gives about
        // 250 flakes on a 1080p screen, the full slider about 1 700.
        let a = Float(settings.amount)
        var count = (20 + powf(a, 1.7) * 800) * megaPoints
        if saving { count *= 0.5 }
        if flurry { count *= 1.8 }
        return min(Int(count), 4_500)
    }

    private func fillFlakes() {
        guard flakes.count < desiredCount else { return }
        let anywhere = !hasFilled
        let add = anywhere ? desiredCount - flakes.count : min(desiredCount - flakes.count, 40)
        for _ in 0..<add { flakes.append(makeFlake(anywhere: anywhere)) }
        hasFilled = true
    }

    private func makeFlake(anywhere: Bool) -> Flake {
        var kind = Flake.Kind.soft
        var depth = powf(rng.unit(), 0.6)
        var s = baseSize * (0.5 + 0.5 * depth) * rng.range(0.75, 1.25)
        var speed = baseFall * (0.4 + 0.75 * depth) * rng.range(0.85, 1.15)
        if rng.unit() < 0.025 {
            kind = .bokeh
            depth = 1
            s = baseSize * rng.range(2.6, 4.2)
            speed *= 1.7
        } else if s > 5.5, rng.unit() < 0.55 {
            kind = .crystal
            s *= 1.35
        }
        let y = anywhere ? rng.range(0, size.y) : size.y + s + rng.range(0, 80)
        return Flake(p: SIMD2(rng.range(-60, size.x + 60), y),
                     v: SIMD2(0, -speed), size: s, depth: depth, speed: speed,
                     phase: rng.range(0, 2 * .pi), swayRate: rng.range(0.6, 1.8),
                     rot: rng.range(0, 2 * .pi), spin: rng.signed() * 1.2, kind: kind)
    }

    private struct Wind {
        var base: Float
        var gustX: Float
        var gust: Float
        var turbulence: Float
        var time: Float

        @inline(__always) func at(_ p: SIMD2<Float>) -> Float {
            let g = (p.x - gustX) / 340
            var w = base + gust * expf(-g * g)
            if turbulence > 0 { w += turbulence * sinf(p.y * 0.012 + time * 2.1) }
            return w
        }
    }

    private func windField(time: Float, dt: Float, flurry: Bool) -> Wind {
        let base = Float(settings.wind) * 160
        gustX += gustDir * 420 * dt
        if gustX < -900 || gustX > size.x + 900 {
            gustDir = settings.wind > 0.05 ? 1 : settings.wind < -0.05 ? -1 : (rng.unit() < 0.5 ? -1 : 1)
            gustX = gustDir > 0 ? -rng.range(600, 2_400) : size.x + rng.range(600, 2_400)
            gustStrength = rng.range(30, 90) * (0.6 + abs(Float(settings.wind)))
        }
        return Wind(base: base, gustX: gustX, gust: gustStrength * gustDir,
                    turbulence: flurry ? 170 : 0, time: time)
    }

    private func updateFlakes(_ input: FrameInput, wind: Wind) {
        let dt = input.dt
        let t = Float(input.time)
        let cursor = input.cursor
        let cv = input.cursorVelocity
        let cursorSpeed = simd_length(cv)
        let repel = Float(settings.repelStrength)
        let reach = (60 + repel * 90) * (cursorSpeed > 500 ? 1.7 : 1)
        let reach2 = reach * reach
        let ease = min(1, dt * 1.6)
        let canLand = settings.enabled

        var i = 0
        while i < flakes.count {
            var f = flakes[i]
            let d = f.depth
            let sway = sinf(t * f.swayRate + f.phase) * 16 * (0.4 + d)
            let target = SIMD2(wind.at(f.p) * (0.3 + 0.7 * d) + sway, -f.speed)
            f.v += (target - f.v) * ease

            if repel > 0 {
                let dv = f.p - cursor
                let d2 = simd_length_squared(dv)
                if d2 < reach2, d2 > 1 {
                    let dist = d2.squareRoot()
                    let falloff = 1 - dist / reach
                    let w = falloff * falloff * (0.3 + 0.7 * d)
                    f.v += dv / dist * (w * repel * 900 * dt)
                    f.v += cv * (w * 0.1)
                }
            }

            let prevY = f.p.y
            f.p += f.v * dt
            f.rot += f.spin * dt

            if f.p.x < -140 { f.p.x += size.x + 260 } else if f.p.x > size.x + 140 { f.p.x -= size.x + 260 }

            var gone = f.p.y < -f.size * 2
            if canLand, f.kind != .bokeh, d > 0.5,
               land(at: f.p, prevY: prevY, area: f.size * f.size * 0.14) {
                gone = true
            }
            if gone {
                if i >= desiredCount {
                    flakes.swapAt(i, flakes.count - 1)
                    flakes.removeLast()
                    continue
                }
                f = makeFlake(anywhere: false)
            }
            flakes[i] = f
            i += 1
        }
    }

    /// Deposits snow if the point crossed a surface this frame.
    private func land(at p: SIMD2<Float>, prevY: Float, area: Float) -> Bool {
        if var b = bottom, b.contains(x: p.x) {
            let surface = b.baseY + b.height(at: p.x)
            if p.y <= surface {
                b.deposit(at: p.x, area: area)
                bottom = b
                return true
            }
        }
        guard !piles.isEmpty else { return false }
        for i in piles.values.indices {
            let pile = piles.values[i]
            guard p.x >= pile.minX, p.x < pile.minX + pile.width else { continue }
            let surface = pile.top + pile.field.height(at: p.x)
            guard prevY >= surface - 1, p.y <= surface, pile.isVisible(p.x) else { continue }
            piles.values[i].field.deposit(at: p.x, area: area)
            return true
        }
        return false
    }

    // MARK: Piles

    private func syncPiles(_ world: WorldSnapshot, enabled: Bool, elapsed: Float) {
        guard allowsWindowPiles, enabled, settings.settleOnWindows else {
            for id in Array(piles.keys) { release(id, velocity: .zero) }
            return
        }
        let maxHeight = 7 + Float(settings.flakeSize) * 9
        var seen = Set<CGWindowID>()
        for w in world.windows {
            let top = Float(w.frame.maxY - origin.y)
            let minX = Float(w.frame.minX - origin.x)
            let width = Float(w.frame.width)
            guard top > 0, top < highestSurface, minX + width > 0, minX < size.x else { continue }
            seen.insert(w.id)
            let visible = w.visibleTop.map { Float($0.lowerBound - origin.x)...Float($0.upperBound - origin.x) }

            if var pile = piles[w.id] {
                let moved = SIMD2(minX - pile.minX, top - pile.top)
                if abs(moved.x) > 0.5 || abs(moved.y) > 0.5 || abs(width - pile.width) > 0.5 {
                    release(w.id, velocity: moved / elapsed)
                    pile = WindowPile(field: Heightfield(originX: minX, width: width, baseY: top, maxHeight: maxHeight),
                                      top: top, minX: minX, width: width, visible: visible)
                }
                pile.visible = visible
                piles[w.id] = pile
            } else {
                piles[w.id] = WindowPile(field: Heightfield(originX: minX, width: width, baseY: top, maxHeight: maxHeight),
                                         top: top, minX: minX, width: width, visible: visible)
            }
        }
        for id in Array(piles.keys) where !seen.contains(id) { release(id, velocity: .zero) }
    }

    /// Snow slides off as falling clumps when its window moves or closes.
    private func release(_ id: CGWindowID, velocity: SIMD2<Float>) {
        guard var pile = piles.removeValue(forKey: id) else { return }
        let carry = simd_clamp(velocity * 0.45, SIMD2(repeating: -900), SIMD2(repeating: 900))
        for column in pile.field.clear() where pile.isVisible(column.x) {
            let n = min(4, Int((column.height * Heightfield.binWidth / 7).rounded(.up)))
            for _ in 0..<n {
                spawn(.chunk, at: SIMD2(column.x + rng.signed() * 1.5, pile.top + rng.unit() * column.height),
                      velocity: carry + SIMD2(rng.signed() * 30, rng.range(-10, 50)),
                      size: rng.range(2.2, 4.4), life: 6)
            }
        }
    }

    private func updateBottom(enabled: Bool) {
        if enabled, settings.settleAtBottom {
            if bottom == nil {
                bottom = Heightfield(originX: 0, width: size.x, baseY: 0,
                                     maxHeight: 9 + Float(settings.amount) * 13)
            }
        }
        if !settings.settleAtBottom, var b = bottom {
            b.melt(30 / 60)
            bottom = b.isEmpty ? nil : b
        }
    }

    private func sweepPiles(_ input: FrameInput) {
        let cv = input.cursorVelocity
        let speed = simd_length(cv)
        guard speed > 30 else { return }
        let c = input.cursor
        let radius = 14 + min(speed * 0.02, 20)
        let fraction = min(1, (0.15 + speed / 1_100) * input.dt * 14)

        func scoop(_ field: inout Heightfield) -> Float {
            guard c.x > field.originX - radius, c.x < field.maxX + radius,
                  c.y > field.baseY - 10, c.y < field.baseY + field.maxHeight + 14 else { return 0 }
            return field.scoop(around: c.x, radius: radius, fraction: fraction, below: c.y)
        }

        var removed: [(Float, Float)] = []
        if var b = bottom {
            let r = scoop(&b)
            if r > 0 { removed.append((r, b.baseY)) }
            bottom = b
        }
        for i in piles.values.indices where piles.values[i].isVisible(c.x) {
            var field = piles.values[i].field
            let r = scoop(&field)
            if r > 0 {
                piles.values[i].field = field
                removed.append((r, field.baseY))
            }
        }
        for (area, base) in removed {
            let n = min(30, Int(area / 6) + 1)
            for _ in 0..<n {
                spawn(.chunk, at: SIMD2(c.x + rng.signed() * radius, base + rng.range(0, 8)),
                      velocity: cv * rng.range(0.35, 0.65) + SIMD2(rng.signed() * 40, rng.range(40, 170)),
                      size: rng.range(1.8, 3.8), life: 6)
            }
        }
    }

    // MARK: Particles

    private func spawn(_ kind: Particle.Kind, at p: SIMD2<Float>, velocity: SIMD2<Float>, size: Float, life: Float) {
        guard particles.count < 6_000 else { return }
        particles.append(Particle(p: p, v: velocity, size: size, life: life, maxLife: life, kind: kind))
    }

    private func updateParticles(dt: Float, wind: Float) {
        var i = 0
        while i < particles.count {
            var q = particles[i]
            q.life -= dt
            var dead = q.life <= 0
            switch q.kind {
            case .chunk:
                let prevY = q.p.y
                q.v.y -= 900 * dt
                q.v *= 1 - 0.7 * dt
                q.v.x += wind * 0.3 * dt
                q.p += q.v * dt
                if q.p.y < -10 {
                    dead = true
                } else if q.v.y < 0, land(at: q.p, prevY: prevY, area: q.size * q.size * 0.6) {
                    dead = true
                    if q.v.y < -160 { puff(at: q.p, count: 3) }
                }
            case .puff:
                q.v *= 1 - 2.5 * dt
                q.v.y += 12 * dt
                q.p += q.v * dt
            }
            if dead {
                particles.swapAt(i, particles.count - 1)
                particles.removeLast()
                continue
            }
            particles[i] = q
            i += 1
        }
    }

    private func puff(at p: SIMD2<Float>, count: Int) {
        for _ in 0..<count {
            spawn(.puff, at: p, velocity: SIMD2(rng.signed() * 45, rng.range(10, 45)),
                  size: rng.range(2, 4), life: rng.range(0.3, 0.55))
        }
    }

    // MARK: Gestures

    /// Shaking the pointer left and right whips up a short flurry.
    private func detectShake(_ input: FrameInput) {
        let vx = input.cursorVelocity.x
        guard abs(vx) > 1_100 else { return }
        let sign: Float = vx > 0 ? 1 : -1
        guard sign != lastShakeSign else { return }
        lastShakeSign = sign
        shakeTimes.append(input.time)
        shakeTimes.removeAll { input.time - $0 > 0.9 }
        guard shakeTimes.count >= 5, input.time > flurryUntil else { return }
        shakeTimes.removeAll()
        flurryUntil = input.time + 4
        let c = input.cursor
        for _ in 0..<160 {
            var f = makeFlake(anywhere: true)
            let angle = rng.range(0, 2 * .pi)
            f.p = c + SIMD2(cosf(angle), sinf(angle)) * rng.range(5, 40)
            f.v = SIMD2(cosf(angle), sinf(angle)) * rng.range(150, 520)
            flakes.append(f)
        }
    }

    // MARK: Drawing

    private func emit(into batch: inout SpriteBatch, time: Float) {
        for f in flakes where f.depth < 0.5 && f.kind != .bokeh { emit(f, into: &batch) }

        if settings.capMenuBar && settings.enabled {
            let w = Heightfield.binWidth
            for i in 0..<(cap.count - 1) {
                let hl = cap[i], hr = cap[i + 1]
                let column = max(hl, hr) + 0.6
                // Rotated half a turn: the pile shader's top edge becomes the lower, ragged edge.
                batch.add(Sprite(kind: .pileColumn,
                                 center: SIMD2((Float(i) + 0.5) * w, size.y - column * 0.5 + 0.3),
                                 size: SIMD2(w + 0.8, column), color: SIMD4(1, 1, 1, 0.97),
                                 rotation: .pi, params: SIMD4(hr + 0.3, hl + 0.3, 0, 0)))
            }
            for icicle in icicles {
                let top = size.y - 2
                batch.add(Sprite(kind: .roundedRect,
                                 center: SIMD2(icicle.x, top - icicle.length * 0.5),
                                 size: SIMD2(icicle.width, icicle.length),
                                 color: SIMD4(0.86, 0.93, 1, 0.85), params: SIMD4(icicle.width * 0.5, 0, 0, 0)))
            }
        }

        if let b = bottom { emitPile(b, visible: nil, into: &batch) }
        for pile in piles.values { emitPile(pile.field, visible: pile, into: &batch) }

        for q in particles {
            let alpha: Float = q.kind == .puff ? (q.life / q.maxLife) * 0.55 : 0.95
            batch.add(Sprite(kind: .softFlake, center: q.p, size: SIMD2(repeating: q.size),
                             color: SIMD4(1, 1, 1, alpha), params: SIMD4(0.45, 0, 0, 0)))
        }

        for f in flakes where f.depth >= 0.5 && f.kind != .bokeh { emit(f, into: &batch) }
        for f in flakes where f.kind == .bokeh { emit(f, into: &batch) }
    }

    @inline(__always) private func emit(_ f: Flake, into batch: inout SpriteBatch) {
        let d = f.depth
        switch f.kind {
        case .soft:
            batch.add(Sprite(kind: .softFlake, center: f.p, size: SIMD2(repeating: f.size),
                             color: SIMD4(0.92 + 0.08 * d, 0.95 + 0.05 * d, 1, 0.5 + 0.5 * d),
                             params: SIMD4(0.3 + 0.38 * d, 0, 0, 0)))
        case .crystal:
            let glint = 0.8 + 0.2 * cosf(f.rot * 3)
            batch.add(Sprite(kind: .crystal, center: f.p, size: SIMD2(repeating: f.size),
                             color: SIMD4(0.95, 0.98, 1, (0.45 + 0.5 * d) * glint), rotation: f.rot))
            if glint > 0.995 {
                batch.add(Sprite(kind: .sparkle, center: f.p, size: SIMD2(repeating: f.size * 1.8),
                                 color: SIMD4(1, 1, 1, 0.8)))
            }
        case .bokeh:
            batch.add(Sprite(kind: .softFlake, center: f.p, size: SIMD2(repeating: f.size),
                             color: SIMD4(0.92, 0.95, 1, 0.16), params: SIMD4(0, 0, 0, 0)))
        }
    }

    private func emitPile(_ field: Heightfield, visible pile: WindowPile?, into batch: inout SpriteBatch) {
        let w = Heightfield.binWidth
        for i in 0..<field.count {
            let h = field.heights[i]
            let hl = field.edgeHeight(i)
            let hr = field.edgeHeight(i + 1)
            let top = max(h, max(hl, hr))
            guard top > 0.25 else { continue }
            let x = field.binCenter(i)
            if let pile, !pile.isVisible(x) { continue }
            let column = top + 0.6
            batch.add(Sprite(kind: .pileColumn,
                             center: SIMD2(x, field.baseY + column * 0.5 - 0.3),
                             size: SIMD2(w + 0.8, column),
                             color: SIMD4(1, 1, 1, 0.97),
                             params: SIMD4(hl + 0.3, hr + 0.3, 0, 0)))
        }
    }
}
