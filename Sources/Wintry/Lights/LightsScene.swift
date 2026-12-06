import CoreGraphics
import simd

/// A string of lights along a straight edge (menu bar bottom, Dock edge),
/// draped in swags with bulbs hanging toward `hang`.
struct LightRail {
    var start: SIMD2<Float>
    var end: SIMD2<Float>
    var hang: SIMD2<Float>
}

private struct Bulb {
    var s: Float
    /// Real strings never hang perfectly straight.
    var rest: Float
    var angle: Float = 0
    var angularVelocity: Float = 0
    var fade: Float = 1
    var phase: Float
    var rate: Float
}

final class LightsScene: OverlayScene {
    private let globalFrame: CGRect
    private var rail = LightRail(start: .zero, end: SIMD2(1, 0), hang: SIMD2(0, -1))
    private let railFor: (WorldSnapshot) -> LightRail?
    private let pick: (WorldSnapshot) -> LightSettings
    private var settings: LightSettings
    private var bulbs: [Bulb] = []
    private var cable: [SIMD2<Float>] = []
    private var rng = RNG()
    private var flicker: (index: Int, start: Float)?
    private var nextFlicker: Float = 0
    private static let flickerLength: Float = 0.7

    /// `rail` is asked every frame, so a string can follow a moving edge
    /// (the Dock growing or shrinking) without rebuilding its window.
    init(globalFrame: CGRect, rail: @escaping (WorldSnapshot) -> LightRail?,
         settings: @escaping (WorldSnapshot) -> LightSettings) {
        self.globalFrame = globalFrame
        self.railFor = rail
        self.pick = settings
        self.settings = LightSettings(enabled: false)
    }

    func wantsWake(cursorGlobal: CGPoint) -> Bool {
        settings.mouseReaction != .none && globalFrame.insetBy(dx: -90, dy: -90).contains(cursorGlobal)
    }

    private var direction: SIMD2<Float> { simd_normalize(rail.end - rail.start) }
    private var length: Float { simd_length(rail.end - rail.start) }

    private func rebuild() {
        let spacing = 18 + Float(settings.spacing) * 32
        let count = max(2, Int(length / spacing))
        let step = length / Float(count)
        // Seeded by index: a rebuild (new spacing, Dock resized) keeps every
        // bulb's tilt and rhythm instead of reshuffling the whole string.
        bulbs = (0..<count).map { i in
            var rng = RNG(seed: UInt64(i) &* 0x9E37_79B9_7F4A_7C15 &+ 0x1234_5678)
            _ = rng.next()
            let rest = rng.signed() * 0.32
            return Bulb(s: step * (Float(i) + 0.5), rest: rest, angle: rest,
                        phase: rng.range(0, 2 * .pi), rate: rng.range(0.7, 2.2))
        }
        cable = []
        var s: Float = 0
        while s <= length {
            cable.append(point(at: s))
            s += 5
        }
        cable.append(point(at: length))
    }

    private func sag(at s: Float) -> Float {
        let swag = 70 + Float(settings.swagWidth) * 210
        let n = max(1, (length / swag).rounded())
        let w = length / n
        let u = (s.truncatingRemainder(dividingBy: w)) / w
        return 4 * u * (1 - u) * (3 + Float(settings.swagDepth) * 26)
    }

    private func point(at s: Float) -> SIMD2<Float> {
        rail.start + direction * s + rail.hang * sag(at: s)
    }

    func step(_ input: FrameInput, into batch: inout SpriteBatch) -> SceneActivity {
        let next = pick(input.world)
        // The Dock frame comes from Accessibility and can be momentarily empty
        // or garbage while the Dock animates; a zero-length rail has no direction.
        guard let nextRail = railFor(input.world),
              case let span = simd_distance(nextRail.start, nextRail.end), span >= 1, span.isFinite
        else { return .idle }
        let railMoved = simd_distance(nextRail.start, rail.start) > 0.5 || simd_distance(nextRail.end, rail.end) > 0.5
            || nextRail.hang != rail.hang
        let geometryChanged = railMoved || bulbs.isEmpty || next.spacing != settings.spacing
            || next.swagWidth != settings.swagWidth || next.swagDepth != settings.swagDepth
        settings = next
        if railMoved { rail = nextRail }
        if geometryChanged { rebuild() }
        guard settings.enabled, !input.world.power.displaysAsleep else { return .idle }

        let dt = input.dt
        // Float time loses precision after days of uptime and patterns start to
        // step; an hourly wrap costs one unnoticeable jump.
        let t = Float(input.time.truncatingRemainder(dividingBy: 3600))
        let moving = simulate(input, dt: dt)
        updateFlicker(time: t, enabled: settings.pattern != .steady && !input.world.reduceMotion)
        draw(time: t, into: &batch)

        if moving || flicker != nil { return .animating }
        switch settings.pattern {
        case .steady: return .still
        case .twinkle: return .ambient(fps: input.world.power.saving ? 15 : 30)
        case .wave, .chase, .alternate: return .ambient(fps: input.world.power.saving ? 24 : 60)
        }
    }

    /// Returns whether bulbs are still moving or fading.
    private func simulate(_ input: FrameInput, dt: Float) -> Bool {
        let cursor = input.cursor
        let cv = input.cursorVelocity
        let along = direction
        let bulbLength = bulbSize.y
        var moving = false

        for i in bulbs.indices {
            var b = bulbs[i]
            let hangPoint = point(at: b.s)
            let center = hangPoint + rotate(rail.hang, by: b.angle) * (bulbLength * 0.75)
            let delta = center - cursor
            let dist = simd_length(delta)

            switch settings.mouseReaction {
            case .swing:
                var push: Float = 0
                if dist < 70 {
                    let falloff = 1 - dist / 70
                    let side: Float = simd_dot(delta, along) >= 0 ? 1 : -1
                    push = side * falloff * falloff * 70 + simd_dot(cv, along) * falloff * 0.06
                }
                let accel = -38 * (b.angle - b.rest) - 3.2 * b.angularVelocity + push
                b.angularVelocity += accel * dt
                b.angle = clamp(b.angle + b.angularVelocity * dt, -1.2, 1.2)
                if abs(b.angle - b.rest) > 0.002 || abs(b.angularVelocity) > 0.01 || push != 0 { moving = true }
                b.fade = 1
            case .fade:
                let target: Float = dist < 120 ? clamp((dist - 30) / 90, 0, 1) : 1
                b.fade += (target - b.fade) * min(1, dt * 10)
                if abs(target - b.fade) > 0.005 { moving = true }
                b.angle = b.rest
            case .none:
                b.angle = b.rest
                b.fade = 1
            }
            bulbs[i] = b
        }
        return moving
    }

    /// Now and then one bulb has a loose contact.
    private func updateFlicker(time t: Float, enabled: Bool) {
        guard enabled, bulbs.count > 1 else {
            flicker = nil
            return
        }
        if let f = flicker, t - f.start > Self.flickerLength || t < f.start { flicker = nil }
        if nextFlicker == 0 || nextFlicker - t > 60 { nextFlicker = t + rng.range(12, 40) }
        if flicker == nil, t >= nextFlicker {
            flicker = (Int(rng.next() % UInt64(bulbs.count)), t)
            nextFlicker = t + rng.range(15, 45)
        }
    }

    private func flickerFactor(_ index: Int, time t: Float) -> Float {
        guard let f = flicker, f.index == index else { return 1 }
        let tick = Float(Int((t - f.start) * 22))
        let noise = (sinf(tick * 12.9898 + Float(index) * 78.233) * 43758.547)
        let u = noise - noise.rounded(.down)
        return u < 0.55 ? 0.12 : 1
    }

    private var bulbSize: SIMD2<Float> {
        let w = 6.5 + Float(settings.bulbSize) * 9
        switch settings.style {
        case .classic: return SIMD2(w, w * 1.55)
        case .small: return SIMD2(w * 0.72, w * 1.25)
        case .edison: return SIMD2(w, w * 1.45)
        case .fairy: return SIMD2(repeating: w * 0.55)
        case .globe: return SIMD2(repeating: w * 1.05)
        }
    }

    private func brightness(_ index: Int, _ b: Bulb, time t: Float) -> Float {
        settings.pattern.brightness(index: index, time: t, phase: b.phase, rate: b.rate,
                                    speed: Float(settings.patternSpeed))
    }

    private func draw(time t: Float, into batch: inout SpriteBatch) {
        let opacity = Float(settings.opacity)
        let thickness = 0.8 + Float(settings.cableThickness) * 1.8
        let cableRGB = settings.cableColor.rgb
        let palette = settings.palette.colors
        let size = bulbSize
        let baseRotation = atan2f(rail.hang.y, rail.hang.x) + .pi / 2
        let normal = SIMD2(-direction.y, direction.x)

        var lit: [(center: SIMD2<Float>, rgb: SIMD3<Float>, light: Float, alpha: Float)] = []
        lit.reserveCapacity(bulbs.count)
        for (i, b) in bulbs.enumerated() {
            let dir = rotate(rail.hang, by: b.angle)
            let neck = settings.style == .fairy ? size.x * 0.2 : size.x * 0.55
            let center = point(at: b.s) + dir * (neck + size.y * 0.45)
            lit.append((center, palette[i % palette.count], brightness(i, b, time: t) * flickerFactor(i, time: t),
                        opacity * b.fade))
        }

        // Contact shadows give the string depth over light windows.
        let shadowOffset = SIMD2<Float>(0.8, -1.6)
        for l in lit {
            batch.add(Sprite(kind: .shadow, center: l.center + shadowOffset, size: size * SIMD2(1.9, 1.5),
                             color: SIMD4(0, 0, 0, l.alpha), params: SIMD4(0.32, 0, 0, 0)))
        }

        // The spill carries alpha, so it reaches the menu bar and windows below.
        for l in lit where l.light > 0.05 {
            batch.add(Sprite(kind: .light, center: l.center, size: SIMD2(repeating: size.y * 5.5),
                             color: SIMD4(l.rgb, l.alpha), params: SIMD4(l.light * l.light * 0.2, 0, 0, 0)))
            batch.add(Sprite(kind: .light, center: l.center, size: SIMD2(repeating: size.y * 2.4),
                             color: SIMD4(l.rgb, l.alpha), params: SIMD4(l.light * l.light * 0.42, 0, 0, 0)))
        }

        // Two strands twisted around each other read as a real light cable.
        for strand in 0..<2 {
            let phase: Float = strand == 0 ? 0 : .pi
            let shade: Float = strand == 0 ? 1 : 0.78
            var previous: SIMD2<Float>?
            for (j, base) in cable.enumerated() {
                let s = Float(j) * 5
                let p = base + normal * (sinf(s * 0.55 + phase) * thickness * 0.45)
                if let a = previous {
                    let d = p - a
                    let center = (a + p) * 0.5
                    let rotation = atan2f(d.y, d.x)
                    let segment = SIMD2(simd_length(d) + thickness * 0.6, thickness * 0.8)
                    if strand == 0 {
                        batch.add(Sprite(kind: .roundedRect, center: center + shadowOffset * 0.6,
                                         size: segment, color: SIMD4(0, 0, 0, opacity * 0.22),
                                         rotation: rotation, params: SIMD4(thickness * 0.4, 0, 0, 0)))
                    }
                    batch.add(Sprite(kind: .tube, center: center, size: segment,
                                     color: SIMD4(cableRGB * shade, opacity), rotation: rotation,
                                     params: SIMD4(thickness * 0.4, 0, 0, 0)))
                }
                previous = p
            }
        }

        for (i, b) in bulbs.enumerated() {
            let l = lit[i]
            let dir = rotate(rail.hang, by: b.angle)
            let rotation = baseRotation + b.angle
            if settings.style != .fairy {
                let socketLength = size.x * 0.6
                batch.add(Sprite(kind: .tube, center: point(at: b.s) + dir * (socketLength * 0.5),
                                 size: SIMD2(socketLength, size.x * 0.58),
                                 color: SIMD4(cableRGB * 1.15 + 0.03, l.alpha), rotation: rotation + .pi / 2,
                                 params: SIMD4(1.4, 4, 0, 0)))
            }
            let kind: Sprite.Kind = switch settings.style {
            case .classic, .small: .bulb
            case .edison: .edison
            case .fairy: .fairy
            case .globe: .globe
            }
            let variant: Float = settings.style == .small ? 1 : 0
            batch.add(Sprite(kind: kind, center: l.center, size: size, color: SIMD4(l.rgb, l.alpha),
                             rotation: rotation, params: SIMD4(l.light, variant, 0, 0)))
        }

        // Tight bloom on top makes lit glass look bright rather than painted.
        for l in lit where l.light > 0.05 {
            batch.add(Sprite(kind: .glow, center: l.center, size: SIMD2(repeating: size.y * 2.6),
                             color: SIMD4(l.rgb, l.alpha), params: SIMD4(l.light * l.light * 0.5, 0, 0, 0)))
        }
    }
}

@inline(__always) func rotate(_ v: SIMD2<Float>, by angle: Float) -> SIMD2<Float> {
    let c = cosf(angle), s = sinf(angle)
    return SIMD2(v.x * c - v.y * s, v.x * s + v.y * c)
}

extension LightPattern {
    /// Shared by the overlay and the settings preview so both blink alike.
    func brightness(index: Int, time t: Float, phase: Float, rate: Float, speed patternSpeed: Float) -> Float {
        let speed = 0.3 + patternSpeed * 1.4
        switch self {
        case .steady:
            return 1
        case .twinkle:
            let wave = sinf(t * rate * speed + phase) * 0.5 + 0.5
            let dip = powf(sinf(t * rate * 0.37 * speed + phase * 1.7) * 0.5 + 0.5, 12)
            return 0.55 + 0.45 * wave - 0.45 * dip
        case .wave:
            return 0.25 + 0.75 * (sinf(t * 2.4 * speed - Float(index) * 0.5) * 0.5 + 0.5)
        case .chase:
            let phase = (t * speed * 1.1 - Float(index) / 7).truncatingRemainder(dividingBy: 1)
            let u = phase < 0 ? phase + 1 : phase
            return 0.15 + 0.85 * powf(1 - u, 4)
        case .alternate:
            return 0.2 + 0.8 * (cosf(.pi * (t * speed + Float(index % 2))) * 0.5 + 0.5)
        }
    }
}

extension CableColor {
    var rgb: SIMD3<Float> {
        switch self {
        case .pine: SIMD3(0.10, 0.25, 0.14)
        case .black: SIMD3(0.06, 0.06, 0.07)
        case .white: SIMD3(0.90, 0.91, 0.92)
        case .copper: SIMD3(0.70, 0.43, 0.24)
        }
    }
}

extension LightPalette {
    var colors: [SIMD3<Float>] {
        switch self {
        case .classic:
            [SIMD3(1.0, 0.18, 0.16), SIMD3(0.16, 0.85, 0.32), SIMD3(1.0, 0.72, 0.12),
             SIMD3(0.20, 0.45, 1.0), SIMD3(1.0, 0.36, 0.72)]
        case .warmWhite:
            [SIMD3(1.0, 0.82, 0.55)]
        case .coolWhite:
            [SIMD3(0.86, 0.93, 1.0)]
        case .candyCane:
            [SIMD3(1.0, 0.16, 0.18), SIMD3(1.0, 0.95, 0.92)]
        case .evergreen:
            [SIMD3(0.18, 0.80, 0.36), SIMD3(1.0, 0.76, 0.24), SIMD3(0.95, 0.20, 0.18)]
        case .rainbow:
            [SIMD3(1.0, 0.2, 0.2), SIMD3(1.0, 0.6, 0.1), SIMD3(1.0, 0.92, 0.2),
             SIMD3(0.2, 0.9, 0.35), SIMD3(0.2, 0.55, 1.0), SIMD3(0.62, 0.3, 1.0)]
        }
    }
}
