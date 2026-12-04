import Metal
import Testing
@testable import Wintry

struct ShaderTests {
    @Test func shaderSourceCompiles() throws {
        let device = try #require(MTLCreateSystemDefaultDevice())
        let library = try device.makeLibrary(source: Shaders.source, options: nil)
        #expect(library.makeFunction(name: "spriteVertex") != nil)
        #expect(library.makeFunction(name: "spriteFragment") != nil)
    }

    @Test func spriteStrideMatchesShader() {
        #expect(MemoryLayout<Sprite>.stride == 64)
    }
}
