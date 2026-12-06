import simd

// Layout must match `struct Sprite` in Shaders.swift (64-byte stride).
struct Sprite {
    enum Kind: UInt32 {
        case softFlake = 0
        case crystal = 1
        case pileColumn = 2
        case roundedRect = 3
        case bulb = 4
        case glow = 5
        case sparkle = 6
        case fairy = 7
        case globe = 8
        case light = 9
        case tube = 10
        case shadow = 11
        case edison = 12
    }

    var center: SIMD2<Float>
    var size: SIMD2<Float>
    var color: SIMD4<Float>
    var params: SIMD4<Float> = .zero
    var rotation: Float = 0
    var kind: UInt32
    var pad: SIMD2<Float> = .zero

    init(kind: Kind, center: SIMD2<Float>, size: SIMD2<Float>, color: SIMD4<Float>,
         rotation: Float = 0, params: SIMD4<Float> = .zero) {
        self.kind = kind.rawValue
        self.center = center
        self.size = size
        self.color = color
        self.rotation = rotation
        self.params = params
    }
}

struct SpriteBatch {
    private(set) var sprites: [Sprite] = []
    let capacity: Int

    init(capacity: Int) {
        self.capacity = capacity
        sprites.reserveCapacity(capacity)
    }

    var isFull: Bool { sprites.count >= capacity }

    mutating func reset() { sprites.removeAll(keepingCapacity: true) }

    mutating func add(_ sprite: Sprite) {
        guard sprites.count < capacity else { return }
        sprites.append(sprite)
    }
}

struct RNG {
    private var state: UInt64

    init(seed: UInt64 = UInt64.random(in: 1...UInt64.max)) { state = seed }

    mutating func next() -> UInt64 {
        state ^= state << 13
        state ^= state >> 7
        state ^= state << 17
        return state
    }

    mutating func unit() -> Float { Float(next() >> 40) / Float(1 << 24) }

    mutating func range(_ lo: Float, _ hi: Float) -> Float { lo + (hi - lo) * unit() }

    mutating func signed() -> Float { unit() * 2 - 1 }
}
