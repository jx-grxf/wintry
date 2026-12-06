import AppKit
import Metal
import QuartzCore
import os

struct FrameInput {
    let dt: Float
    let time: Double
    let world: WorldSnapshot
    /// Cursor relative to the surface origin, in points.
    let cursor: SIMD2<Float>
    let cursorVelocity: SIMD2<Float>
}

enum SceneActivity: Equatable {
    /// Something moves: run at the display's full rate.
    case animating
    /// Only slow changes (twinkling lights): a low rate is enough.
    case ambient(fps: Float)
    /// The picture stays as it is until woken (steady lights).
    case still
    /// Nothing to draw until woken.
    case idle
}

protocol OverlayScene: AnyObject {
    /// Called on the render thread only.
    func step(_ input: FrameInput, into batch: inout SpriteBatch) -> SceneActivity
    /// Called on the main thread when the cursor moves while the surface is idle.
    func wantsWake(cursorGlobal: CGPoint) -> Bool
}

final class OverlayWindow: NSWindow {
    init(frame: CGRect, level: NSWindow.Level, fullScreen: Bool) {
        super.init(contentRect: frame, styleMask: .borderless, backing: .buffered, defer: false)
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        ignoresMouseEvents = true
        isReleasedWhenClosed = false
        animationBehavior = .none
        self.level = level
        var behavior: NSWindow.CollectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        if fullScreen { behavior.insert(.fullScreenAuxiliary) }
        collectionBehavior = behavior
    }

    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

final class OverlaySurface: NSObject, CAMetalDisplayLinkDelegate, @unchecked Sendable {
    let window: OverlayWindow
    let frame: CGRect
    let scene: OverlayScene

    private let metalLayer = CAMetalLayer()
    private var link: CAMetalDisplayLink?
    private let maxFPS: Float
    private var buffers: [MTLBuffer] = []
    private var bufferIndex = 0
    private let inFlight = DispatchSemaphore(value: 3)
    private var batch: SpriteBatch
    private var lastTimestamp: CFTimeInterval = 0
    private var lastSpriteCount = 0
    private var lastCursor: SIMD2<Float>?
    private var smoothedVelocity: SIMD2<Float> = .zero
    private var activity: SceneActivity = .animating
    private let startTime = CACurrentMediaTime()
    private let pausedLock = OSAllocatedUnfairLock(initialState: false)
    /// CoreAnimation normally calls the link on the render thread, but on recent
    /// macOS it can also deliver a deferred frame from the main thread's
    /// transaction flush. Scenes are not thread-safe, so frames take turns.
    private let frameLock = NSLock()
    private var reportedForeignThread = false
    private static let log = Logger(subsystem: "me.johannesgrof.wintry", category: "render")

    init(frame: CGRect, screen: NSScreen, level: NSWindow.Level, fullScreen: Bool,
         scene: OverlayScene, capacity: Int) {
        self.frame = frame
        self.scene = scene
        self.window = OverlayWindow(frame: frame, level: level, fullScreen: fullScreen)
        let screenMax = Float(max(screen.maximumFramesPerSecond, 60))
        let override = ProcessInfo.processInfo.environment["WINTRY_MAX_FPS"].flatMap(Float.init)
        self.maxFPS = min(screenMax, override ?? screenMax)
        self.batch = SpriteBatch(capacity: capacity)
        super.init()

        let device = MetalContext.shared.device
        metalLayer.device = device
        metalLayer.pixelFormat = .bgra8Unorm
        metalLayer.isOpaque = false
        metalLayer.framebufferOnly = true
        metalLayer.maximumDrawableCount = 3
        metalLayer.contentsScale = screen.backingScaleFactor
        metalLayer.drawableSize = CGSize(width: frame.width * screen.backingScaleFactor,
                                         height: frame.height * screen.backingScaleFactor)
        metalLayer.allowsNextDrawableTimeout = false

        let view = NSView(frame: CGRect(origin: .zero, size: frame.size))
        view.wantsLayer = true
        view.layer = metalLayer
        window.contentView = view

        let length = MemoryLayout<Sprite>.stride * capacity
        buffers = (0..<3).map { _ in device.makeBuffer(length: length, options: .storageModeShared)! }
    }

    func start() {
        window.orderFrontRegardless()
        let link = CAMetalDisplayLink(metalLayer: metalLayer)
        link.preferredFrameRateRange = CAFrameRateRange(minimum: 30, maximum: maxFPS, preferred: maxFPS)
        link.delegate = self
        self.link = link
        RenderThread.shared.async {
            link.add(to: RenderThread.shared.runLoop, forMode: .default)
        }
    }

    func stop() {
        let link = self.link
        self.link = nil
        RenderThread.shared.async { link?.invalidate() }
        window.orderOut(nil)
    }

    /// Main thread. Resumes an idle surface, e.g. when the cursor comes close.
    func wake() {
        let wasPaused = pausedLock.withLock { paused in
            let was = paused
            paused = false
            return was
        }
        guard wasPaused, let link else { return }
        RenderThread.shared.async { [self] in
            frameLock.withLock { lastTimestamp = 0 }
            link.isPaused = false
        }
    }

    var isIdle: Bool { pausedLock.withLock { $0 } }

    /// Main thread. Asks the scene while no frame is running.
    func sceneWantsWake(cursorGlobal: CGPoint) -> Bool {
        frameLock.withLock { scene.wantsWake(cursorGlobal: cursorGlobal) }
    }

    func metalDisplayLink(_ link: CAMetalDisplayLink, needsUpdate update: CAMetalDisplayLink.Update) {
        frameLock.lock()
        defer { frameLock.unlock() }
        if !reportedForeignThread, Thread.current !== RenderThread.shared {
            reportedForeignThread = true
            Self.log.notice("display link delivered a frame off the render thread")
        }
        let now = update.targetPresentationTimestamp
        let dt = lastTimestamp == 0 ? 1 / maxFPS : Float(min(max(now - lastTimestamp, 0.001), 0.05))
        lastTimestamp = now

        let world = SharedState.shared.read()
        let global = SharedState.shared.cursorLocation
        let cursor = SIMD2(Float(global.x - frame.minX), Float(global.y - frame.minY))
        if let last = lastCursor {
            let raw = (cursor - last) / dt
            smoothedVelocity = smoothedVelocity * 0.6 + raw * 0.4
        }
        lastCursor = cursor

        batch.reset()
        let input = FrameInput(dt: dt, time: now - startTime, world: world,
                               cursor: cursor, cursorVelocity: smoothedVelocity)
        let next = scene.step(input, into: &batch)
        applyActivity(next, link: link, saving: world.power.saving)

        let count = batch.sprites.count
        if count == 0 && lastSpriteCount == 0 { return }
        lastSpriteCount = count
        draw(drawable: update.drawable, count: count)
    }

    private func applyActivity(_ next: SceneActivity, link: CAMetalDisplayLink, saving: Bool) {
        let cap: Float = saving ? min(60, maxFPS) : maxFPS
        let range: CAFrameRateRange
        switch next {
        case .animating:
            range = CAFrameRateRange(minimum: min(30, cap), maximum: cap, preferred: cap)
        case .ambient(let fps):
            let f = min(fps, cap)
            range = CAFrameRateRange(minimum: min(10, f), maximum: f, preferred: f)
        case .still:
            pause(link)
            activity = next
            return
        case .idle:
            // Draw one more (empty) frame so the last image is cleared, then pause.
            if lastSpriteCount == 0 { pause(link) }
            activity = next
            return
        }
        if next != activity || link.preferredFrameRateRange.maximum != range.maximum {
            link.preferredFrameRateRange = range
        }
        activity = next
    }

    private func pause(_ link: CAMetalDisplayLink) {
        pausedLock.withLock { $0 = true }
        link.isPaused = true
    }

    private func draw(drawable: CAMetalDrawable, count: Int) {
        guard inFlight.wait(timeout: .now()) == .success else { return }
        let buffer = buffers[bufferIndex]
        bufferIndex = (bufferIndex + 1) % buffers.count
        if count > 0 {
            batch.sprites.withUnsafeBytes { raw in
                buffer.contents().copyMemory(from: raw.baseAddress!, byteCount: raw.count)
            }
        }

        let pass = MTLRenderPassDescriptor()
        pass.colorAttachments[0].texture = drawable.texture
        pass.colorAttachments[0].loadAction = .clear
        pass.colorAttachments[0].storeAction = .store
        pass.colorAttachments[0].clearColor = MTLClearColor(red: 0, green: 0, blue: 0, alpha: 0)

        guard let commands = MetalContext.shared.queue.makeCommandBuffer(),
              let encoder = commands.makeRenderCommandEncoder(descriptor: pass) else {
            inFlight.signal()
            return
        }
        if count > 0 {
            var uniforms = SIMD4<Float>(Float(frame.width), Float(frame.height), 0, 0)
            encoder.setRenderPipelineState(MetalContext.shared.pipeline)
            encoder.setVertexBuffer(buffer, offset: 0, index: 0)
            encoder.setVertexBytes(&uniforms, length: MemoryLayout<SIMD4<Float>>.size, index: 1)
            encoder.drawPrimitives(type: .triangleStrip, vertexStart: 0, vertexCount: 4, instanceCount: count)
        }
        encoder.endEncoding()
        let semaphore = inFlight
        commands.addCompletedHandler { _ in semaphore.signal() }
        commands.present(drawable)
        commands.commit()
    }
}
