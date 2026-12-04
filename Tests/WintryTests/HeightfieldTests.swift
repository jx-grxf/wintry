import Testing
@testable import Wintry

struct HeightfieldTests {
    @Test func depositKeepsAreaUntilFull() {
        var field = Heightfield(originX: 0, width: 300, baseY: 0, maxHeight: 20)
        let spilled = field.deposit(at: 150, area: 30)
        #expect(spilled == 0)
        #expect(abs(field.total * Heightfield.binWidth - 30) < 0.01)
    }

    @Test func cornersStayLow() {
        var field = Heightfield(originX: 0, width: 300, baseY: 0, maxHeight: 20)
        for _ in 0..<200 { field.deposit(at: 1, area: 20) }
        #expect(field.heights[0] <= 0.6 + 0.001)
        #expect(field.heights.max()! <= 20)
    }

    @Test func scoopOnlyTakesSnowAbovePointer() {
        var field = Heightfield(originX: 0, width: 300, baseY: 100, maxHeight: 20)
        for _ in 0..<400 { field.deposit(at: 150, area: 30) }
        field.relax()
        let before = field.height(at: 150)
        let removed = field.scoop(around: 150, radius: 10, fraction: 1, below: 100 + before + 5)
        #expect(removed == 0)
        let taken = field.scoop(around: 150, radius: 10, fraction: 1, below: 100)
        #expect(taken > 0)
    }

    @Test func clearReturnsColumnsAndEmpties() {
        var field = Heightfield(originX: 0, width: 90, baseY: 0, maxHeight: 10)
        for x in stride(from: Float(10), to: 80, by: 3) { field.deposit(at: x, area: 9) }
        let columns = field.clear()
        #expect(!columns.isEmpty)
        #expect(field.isEmpty)
    }
}
