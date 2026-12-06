import AppKit
import Metal
import QuartzCore
import SwiftUI

/// Runs an overlay scene with the overlay's own renderer inside Settings, so a
/// preview shows exactly what the overlay will draw.
///
/// `zoom` below 1 shows a miniature: the scene sees a larger area and draws it
/// smaller, so snow keeps the density it has on screen.
struct ScenePreview: NSViewRepresentable {
    /// A new key rebuilds the scene, for settings a scene only reads at init.
    var key: AnyHashable = 0
    var world: WorldSnapshot
    var zoom: CGFloat = 1
    var capacity = 6_000
    let makeScene: (CGSize) -> OverlayScene

    func makeNSView(context: Context) -> ScenePreviewView {
        ScenePreviewView(capacity: capacity)
    }

    func updateNSView(_ view: ScenePreviewView, context: Context) {
        view.zoom = zoom
        view.makeScene = makeScene
        view.update(world: world, key: key)
    }
}

final class ScenePreviewView: NSView {
    var zoom: CGFloat = 1
    var makeScene: ((CGSize) -> OverlayScene)?

    private let metalLayer = CAMetalLayer()
    private var link: CADisplayLink?
    private var scene: OverlayScene?
    private var sceneSize: CGSize = .zero
    private var sceneKey: AnyHashable?
    private var world = WorldSnapshot()
    private var batch: SpriteBatch
    private let startTime = CACurrentMediaTime()
    private var lastTimestamp: CFTimeInterval = 0
    private var lastCursor: SIMD2<Float>?
    private var cursorVelocity: SIMD2<Float> = .zero
    private var needsFrame = true

    init(capacity: Int) {
        batch = SpriteBatch(capacity: capacity)
        super.init(frame: .zero)
        metalLayer.device = MetalContext.shared.device
        metalLayer.pixelFormat = .bgra8Unorm
        metalLayer.isOpaque = false
        metalLayer.framebufferOnly = true
        metalLayer.maximumDrawableCount = 2
        // SwiftUI's clipShape does not reach into an NSView's own layer.
        metalLayer.cornerRadius = PreviewStage<EmptyView>.radius
        metalLayer.cornerCurve = .continuous
        metalLayer.masksToBounds = true
        layer = metalLayer
        wantsLayer = true
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) is not used") }

    func update(world: WorldSnapshot, key: AnyHashable) {
        self.world = world
        if key != sceneKey {
            sceneKey = key
            scene = nil
        }
        needsFrame = true
    }

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        // The link holds its target strongly; dropping it here ends the cycle.
        link?.invalidate()
        link = nil
        guard window != nil else { return }
        let link = displayLink(target: self, selector: #selector(tick(_:)))
        link.preferredFrameRateRange = CAFrameRateRange(minimum: 30, maximum: 60, preferred: 60)
        link.add(to: .main, forMode: .common)
        self.link = link
        updateDrawableSize()
    }

    override func layout() {
        super.layout()
        updateDrawableSize()
    }

    override func viewDidChangeBackingProperties() {
        super.viewDidChangeBackingProperties()
        updateDrawableSize()
    }

    private var virtualSize: CGSize {
        CGSize(width: bounds.width / zoom, height: bounds.height / zoom)
    }

    private func updateDrawableSize() {
        let scale = window?.backingScaleFactor ?? 2
        metalLayer.contentsScale = scale
        metalLayer.drawableSize = CGSize(width: bounds.width * scale, height: bounds.height * scale)
        if virtualSize != sceneSize {
            scene = nil
            needsFrame = true
        }
    }

    @objc private func tick(_ link: CADisplayLink) {
        guard bounds.width > 20, bounds.height > 20, let makeScene else { return }
        if world.reduceMotion && !needsFrame { return }
        needsFrame = false

        let size = virtualSize
        let scene = self.scene ?? {
            let made = makeScene(size)
            self.scene = made
            sceneSize = size
            return made
        }()

        let now = link.targetTimestamp
        let dt = lastTimestamp == 0 ? Float(1.0 / 60) : Float(min(max(now - lastTimestamp, 0.001), 0.05))
        lastTimestamp = now

        let mouse = window.map { convert($0.mouseLocationOutsideOfEventStream, from: nil) } ?? CGPoint(x: -10_000, y: -10_000)
        let cursor = SIMD2(Float(mouse.x / zoom), Float(mouse.y / zoom))
        if let last = lastCursor { cursorVelocity = cursorVelocity * 0.6 + (cursor - last) / dt * 0.4 }
        lastCursor = cursor

        batch.reset()
        _ = scene.step(FrameInput(dt: dt, time: now - startTime, world: world, cursor: cursor,
                                  cursorVelocity: cursorVelocity), into: &batch)

        let context = MetalContext.shared
        guard let drawable = metalLayer.nextDrawable(), let commands = context.queue.makeCommandBuffer() else { return }
        let count = batch.sprites.count
        let buffer = batch.sprites.withUnsafeBytes { raw in
            raw.baseAddress.flatMap { context.device.makeBuffer(bytes: $0, length: raw.count, options: .storageModeShared) }
        }
        context.encodeSprites(into: commands, texture: drawable.texture, buffer: buffer, count: count, viewport: size)
        commands.present(drawable)
        commands.commit()
    }
}

/// The rounded dark stage every preview sits on.
struct PreviewStage<Content: View>: View {
    static var radius: CGFloat { 11 }
    var height: CGFloat
    var colors: [Color] = [Color.black.opacity(0.85)]
    var dimmed = false
    var label: String
    @ViewBuilder var content: Content

    var body: some View {
        content
            .frame(height: height)
            .background(LinearGradient(colors: colors, startPoint: .top, endPoint: .bottom))
            .clipShape(.rect(cornerRadius: Self.radius, style: .continuous))
            .opacity(dimmed ? 0.45 : 1)
            .accessibilityElement()
            .accessibilityLabel(label)
    }
}

struct SnowPreview: View {
    let settings: SnowSettings
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        PreviewStage(height: 130,
                     colors: [Color(red: 0.04, green: 0.07, blue: 0.16), Color(red: 0.12, green: 0.2, blue: 0.4)],
                     dimmed: !settings.enabled, label: "Preview of the snowfall") {
            ScenePreview(world: world, zoom: 0.5, capacity: SnowScene.capacity) { size in
                SnowScene(frame: CGRect(origin: .zero, size: size), menuBarHeight: 0, allowsWindowPiles: false)
            }
        }
    }

    private var world: WorldSnapshot {
        var world = WorldSnapshot()
        world.settings.snow = settings
        world.settings.snow.enabled = true
        world.reduceMotion = reduceMotion
        return world
    }
}

struct LightPreview: View {
    let settings: LightSettings
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        PreviewStage(height: 92, dimmed: !settings.enabled, label: "Preview of the light string") {
            ScenePreview(world: world, capacity: 4_000) { size in
                let y = Float(size.height) - 14
                let rail = LightRail(start: SIMD2(6, y), end: SIMD2(Float(size.width) - 6, y), hang: SIMD2(0, -1))
                return LightsScene(globalFrame: .zero, rail: { _ in rail }) { $0.settings.menuBarLights }
            }
        }
    }

    private var world: WorldSnapshot {
        var world = WorldSnapshot()
        // The scene draws nothing while disabled; the stage dims instead.
        world.settings.menuBarLights = settings
        world.settings.menuBarLights.enabled = true
        world.reduceMotion = reduceMotion
        return world
    }
}

struct PointerPreview: View {
    let settings: PointerSettings
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        PreviewStage(height: 120, dimmed: !settings.enabled, label: "Area to try the pointer effect") {
            ZStack {
                Text("Move the pointer here")
                    .font(.callout)
                    .foregroundStyle(.white.opacity(0.4))
                ScenePreview(world: world, capacity: PointerScene.capacity) { size in
                    PointerScene(globalFrame: CGRect(origin: .zero, size: size))
                }
            }
        }
    }

    private var world: WorldSnapshot {
        var world = WorldSnapshot()
        world.settings.pointer = settings
        world.settings.pointer.enabled = true
        world.reduceMotion = reduceMotion
        return world
    }
}

struct FireworksPreview: View {
    var intensity: Double
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        PreviewStage(height: 150,
                     colors: [Color(red: 0.02, green: 0.02, blue: 0.07), Color(red: 0.07, green: 0.06, blue: 0.18)],
                     label: "Preview of the fireworks") {
            // An endless show; a new intensity starts a new one.
            ScenePreview(key: intensity, world: world, zoom: 0.5, capacity: FireworksScene.capacity) { size in
                FireworksScene(frame: CGRect(origin: .zero, size: size), duration: 86_400, intensity: intensity)
            }
        }
    }

    private var world: WorldSnapshot {
        var world = WorldSnapshot()
        world.reduceMotion = reduceMotion
        return world
    }
}
