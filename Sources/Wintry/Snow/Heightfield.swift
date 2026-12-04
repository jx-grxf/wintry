/// Settled snow along a horizontal surface, stored as column heights.
struct Heightfield {
    static let binWidth: Float = 3

    var originX: Float
    var baseY: Float
    var maxHeight: Float
    private(set) var heights: [Float]
    private(set) var total: Float = 0

    init(originX: Float, width: Float, baseY: Float, maxHeight: Float) {
        self.originX = originX
        self.baseY = baseY
        self.maxHeight = maxHeight
        heights = Array(repeating: 0, count: max(1, Int((width / Self.binWidth).rounded(.up))))
    }

    var count: Int { heights.count }
    var width: Float { Float(heights.count) * Self.binWidth }
    var maxX: Float { originX + width }
    var isEmpty: Bool { total < 0.5 }

    func contains(x: Float) -> Bool { x >= originX && x < maxX }

    func binCenter(_ i: Int) -> Float { originX + (Float(i) + 0.5) * Self.binWidth }

    func height(at x: Float) -> Float {
        let f = (x - originX) / Self.binWidth - 0.5
        let i = Int(f.rounded(.down))
        let t = f - Float(i)
        let a = heights[clamp(i, 0, heights.count - 1)]
        let b = heights[clamp(i + 1, 0, heights.count - 1)]
        return a + (b - a) * t
    }

    /// Height at the left edge of bin `i`, averaged with its neighbour so
    /// adjacent columns meet without steps.
    func edgeHeight(_ i: Int) -> Float {
        let left = i > 0 ? heights[i - 1] : 0
        let right = i < heights.count ? heights[i] : 0
        return (left + right) * 0.5
    }

    /// Corners of a window round off, and snow cannot hang in the air past them.
    private func limit(_ i: Int) -> Float {
        let fromEdge = Float(min(i, heights.count - 1 - i)) * Self.binWidth
        return min(maxHeight, fromEdge * 0.8 + 0.6)
    }

    /// Adds snow of the given area (square points). Returns the area that did not fit.
    @discardableResult
    mutating func deposit(at x: Float, area: Float) -> Float {
        let i = Int((x - originX) / Self.binWidth)
        guard i >= 0, i < heights.count else { return area }
        var spilled: Float = 0
        let rise = area / Self.binWidth
        for (offset, weight) in [(-2, Float(0.1)), (-1, 0.2), (0, 0.4), (1, 0.2), (2, 0.1)] {
            let j = i + offset
            guard j >= 0, j < heights.count else {
                spilled += rise * weight * Self.binWidth
                continue
            }
            let room = max(0, limit(j) - heights[j])
            let add = min(room, rise * weight)
            heights[j] += add
            total += add
            spilled += (rise * weight - add) * Self.binWidth
        }
        return spilled
    }

    /// Lets steep columns slide into their neighbours and evens out single
    /// flakes, so light snow reads as a thin blanket rather than dots.
    mutating func relax(maxSlope: Float = 1.1) {
        let maxStep = maxSlope * Self.binWidth
        guard heights.count > 2 else { return }
        var previous = heights[0]
        for i in 1..<(heights.count - 1) {
            let current = heights[i]
            heights[i] = current + 0.12 * (previous + heights[i + 1] - 2 * current)
            previous = current
        }
        for i in 0..<(heights.count - 1) {
            let diff = heights[i] - heights[i + 1]
            if diff > maxStep {
                let move = (diff - maxStep) * 0.5
                heights[i] -= move
                heights[i + 1] += move
            } else if -diff > maxStep {
                let move = (-diff - maxStep) * 0.5
                heights[i] += move
                heights[i + 1] -= move
            }
        }
    }

    /// Removes snow within `radius` of `x`, more at the centre. Returns the removed area.
    mutating func scoop(around x: Float, radius: Float, fraction: Float, below y: Float? = nil) -> Float {
        let lo = max(0, Int((x - radius - originX) / Self.binWidth))
        let hi = min(heights.count - 1, Int((x + radius - originX) / Self.binWidth))
        guard lo <= hi else { return 0 }
        var removed: Float = 0
        for i in lo...hi {
            let d = abs(binCenter(i) - x) / radius
            guard d < 1 else { continue }
            var take = heights[i] * fraction * (1 - d * d)
            if let y {
                // Only what lies above the cursor tip is pushed away.
                take = min(take, max(0, heights[i] - max(0, y - baseY)))
            }
            heights[i] -= take
            total -= take
            removed += take * Self.binWidth
        }
        return removed
    }

    mutating func melt(_ amount: Float) {
        total = 0
        for i in heights.indices {
            heights[i] = max(0, heights[i] - amount)
            total += heights[i]
        }
    }

    mutating func clear() -> [(x: Float, height: Float)] {
        var out: [(Float, Float)] = []
        for i in heights.indices where heights[i] > 0.3 {
            out.append((binCenter(i), heights[i]))
        }
        heights = Array(repeating: 0, count: heights.count)
        total = 0
        return out
    }
}

@inline(__always) func clamp<T: Comparable>(_ v: T, _ lo: T, _ hi: T) -> T { min(max(v, lo), hi) }
