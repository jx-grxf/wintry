import AppKit
import Metal
import QuartzCore
import SwiftUI

extension LightPalette {
    var swiftUIColors: [Color] {
        colors.map { Color(red: Double($0.x), green: Double($0.y), blue: Double($0.z)) }
    }
}

/// Palette choice as colour chips instead of a text menu.
struct PaletteRow: View {
    @Binding var selection: LightPalette

    var body: some View {
        HStack(spacing: 8) {
            ForEach(LightPalette.allCases) { palette in
                Button {
                    selection = palette
                } label: {
                    HStack(spacing: -3) {
                        ForEach(Array(palette.swiftUIColors.prefix(4).enumerated()), id: \.offset) { _, color in
                            Circle()
                                .fill(color)
                                .frame(width: 11, height: 11)
                                .overlay(Circle().strokeBorder(.black.opacity(0.25), lineWidth: 0.5))
                        }
                    }
                    .padding(.horizontal, 7)
                    .frame(height: 24)
                    .background(Color.primary.opacity(selection == palette ? 0.12 : 0.04), in: .capsule)
                    .overlay(Capsule().strokeBorder(selection == palette ? Color.accentColor : .clear, lineWidth: 1.5))
                }
                .buttonStyle(.plain)
                .help(palette.title)
                .accessibilityLabel(palette.title)
                .accessibilityAddTraits(selection == palette ? .isSelected : [])
            }
        }
        .animation(.snappy(duration: 0.16), value: selection)
    }
}

/// A small live string of lights, drawn by the overlay's own scene and shaders
/// so it always looks exactly like the real thing.
struct LightPreview: View {
    let settings: LightSettings
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        LightPreviewSurface(settings: settings, reduceMotion: reduceMotion)
            .frame(height: 92)
            .background(Color.black.opacity(0.85))
            .clipShape(.rect(cornerRadius: 11, style: .continuous))
            .opacity(settings.enabled ? 1 : 0.45)
            .accessibilityElement()
            .accessibilityLabel("Preview of the light string")
    }
}

private struct LightPreviewSurface: NSViewRepresentable {
    let settings: LightSettings
    let reduceMotion: Bool

    func makeNSView(context: Context) -> LightPreviewView { LightPreviewView() }

    func updateNSView(_ view: LightPreviewView, context: Context) {
        var shown = settings
        // The scene draws nothing while disabled; the preview dims instead.
        shown.enabled = true
        view.update(settings: shown, reduceMotion: reduceMotion)
    }
}

final class LightPreviewView: NSView {
    private let metalLayer = CAMetalLayer()
    private var link: CADisplayLink?
    private var scene: LightsScene?
    private var sceneSize: CGSize = .zero
    private var world = WorldSnapshot()
    private var batch = SpriteBatch(capacity: 4_000)
    private let startTime = CACurrentMediaTime()
    private var lastTimestamp: CFTimeInterval = 0
    private var lastCursor: SIMD2<Float>?
    private var cursorVelocity: SIMD2<Float> = .zero
    private var needsFrame = true

    init() {
        super.init(frame: .zero)
        metalLayer.device = MetalContext.shared.device
        metalLayer.pixelFormat = .bgra8Unorm
        metalLayer.isOpaque = false
        metalLayer.framebufferOnly = true
        layer = metalLayer
        wantsLayer = true
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) is not used") }

    func update(settings: LightSettings, reduceMotion: Bool) {
        world.settings.menuBarLights = settings
        world.reduceMotion = reduceMotion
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

    private func updateDrawableSize() {
        let scale = window?.backingScaleFactor ?? 2
        metalLayer.contentsScale = scale
        metalLayer.drawableSize = CGSize(width: bounds.width * scale, height: bounds.height * scale)
        if bounds.size != sceneSize {
            scene = nil
            needsFrame = true
        }
    }

    @objc private func tick(_ link: CADisplayLink) {
        guard bounds.width > 20, bounds.height > 20 else { return }
        if world.reduceMotion && !needsFrame { return }
        needsFrame = false

        let scene = self.scene ?? makeScene()
        let now = link.targetTimestamp
        let dt = lastTimestamp == 0 ? Float(1.0 / 60) : Float(min(max(now - lastTimestamp, 0.001), 0.05))
        lastTimestamp = now

        let mouse = window.map { convert($0.mouseLocationOutsideOfEventStream, from: nil) } ?? CGPoint(x: -10_000, y: -10_000)
        let cursor = SIMD2(Float(mouse.x), Float(mouse.y))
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
        context.encodeSprites(into: commands, texture: drawable.texture, buffer: buffer, count: count, viewport: bounds.size)
        commands.present(drawable)
        commands.commit()
    }

    private func makeScene() -> LightsScene {
        let size = bounds.size
        let y = Float(size.height) - 14
        let rail = LightRail(start: SIMD2(6, y), end: SIMD2(Float(size.width) - 6, y), hang: SIMD2(0, -1))
        let scene = LightsScene(globalFrame: .zero, rail: { _ in rail }) { $0.settings.menuBarLights }
        self.scene = scene
        sceneSize = size
        return scene
    }
}
