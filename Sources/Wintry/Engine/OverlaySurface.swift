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

    /// A window ordered in while a Space switch is still animating can end up
    /// on that one Space instead of all of them. Setting the behaviour again
    /// puts it back on every Space.
    func rejoinAllSpaces() {
        let behavior = collectionBehavior
        collectionBehavior = []
        collectionBehavior = behavior
        orderFrontRegardless()
    }

    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

final class OverlaySurface: NSObject, CAMetalDisplayLinkDelegate, @unchecked Sendable {
    let window: OverlayWindow
    let frame: CGRect
    let displayID: CGDirectDisplayID
    let scene: OverlayScene

    private let metalLayer = CAMetalLayer()
    private var link: CAMetalDisplayLink?
    private let maxFPS: Float
    private var buffers: [MTLBuffer] = []
    private var bufferIndex = 0
    private let inFlight = DispatchSemaphore(value: 2)
    private let fullDrawableSize: CGSize
    /// A surface with nothing to show shrinks its drawables to one pixel, so
    /// the full-screen buffers go back to the system until it wakes.
    private var drawablesReleased = false
    private var batch: SpriteBatch
    private var lastTimestamp: CFTimeInterval = 0
    private var lastSpriteCount = 0
    private var lastCursor: SIMD2<Float>?
    private var smoothedVelocity: SIMD2<Float> = .zero
    private var activity: SceneActivity = .animating
    private let startTime = CACurrentMediaTime()
    private let pausedLock = OSAllocatedUnfairLock(initialState: false)
    private let suppressedLock = OSAllocatedUnfairLock(initialState: false)
    /// CoreAnimation normally calls the link on the render thread, but on recent
    /// macOS it can also deliver a deferred frame from the main thread's
    /// transaction flush. Scenes are not thread-safe, so frames take turns.
    private let frameLock = NSLock()
    private var reportedForeignThread = false
    private static let log = Logger(subsystem: "me.johannesgrof.wintry", category: "render")

    /// `renderScale` below the screen's backing scale trades sharpness for
    /// memory and GPU time (soft snow does not need Retina pixels).
    init(frame: CGRect, screen: NSScreen, level: NSWindow.Level, fullScreen: Bool,
         scene: OverlayScene, capacity: Int, renderScale: CGFloat? = nil) {
        self.frame = frame
        self.displayID = FullScreenMonitor.displayID(for: screen)
        self.scene = scene
        self.window = OverlayWindow(frame: frame, level: level, fullScreen: fullScreen)
        let screenMax = Float(max(screen.maximumFramesPerSecond, 60))
        let override = ProcessInfo.processInfo.environment["WINTRY_MAX_FPS"].flatMap(Float.init)
        self.maxFPS = min(screenMax, override ?? screenMax)
        self.batch = SpriteBatch(capacity: capacity)
        let scale = min(renderScale ?? screen.backingScaleFactor, screen.backingScaleFactor)
        self.fullDrawableSize = CGSize(width: frame.width * scale, height: frame.height * scale)
        super.init()

        let device = MetalContext.shared.device
        metalLayer.device = device
        metalLayer.pixelFormat = .bgra8Unorm
        metalLayer.isOpaque = false
        metalLayer.framebufferOnly = true
        metalLayer.maximumDrawableCount = 2
        metalLayer.contentsScale = scale
        metalLayer.drawableSize = fullDrawableSize
        metalLayer.allowsNextDrawableTimeout = false

        let view = NSView(frame: CGRect(origin: .zero, size: frame.size))
        view.wantsLayer = true
        view.layer = metalLayer
        window.contentView = view

        let length = MemoryLayout<Sprite>.stride * capacity
        buffers = (0..<2).map { _ in device.makeBuffer(length: length, options: .storageModeShared)! }
    }

    func start() {
        let suppressed = suppressedLock.withLock { $0 }
        window.alphaValue = suppressed ? 0 : 1
        window.orderFrontRegardless()
        let link = CAMetalDisplayLink(metalLayer: metalLayer)
        link.preferredFrameRateRange = CAFrameRateRange(minimum: 30, maximum: maxFPS, preferred: maxFPS)
        link.delegate = self
        link.isPaused = suppressed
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

    /// Main thread. Hides and suspends rendering (releasing GPU drawables) while
    /// a full-screen video or game occupies this display. The window stays
    /// ordered in at zero alpha: ordering it out and back in around a Space
    /// switch pins it to a single Space.
    func setSuppressed(_ suppressed: Bool) {
        let changed = suppressedLock.withLock { current in
            if current == suppressed { return false }
            current = suppressed
            return true
        }
        guard changed else { return }

        if suppressed {
            window.alphaValue = 0
            pausedLock.withLock { $0 = true }
            guard let link else { return }
            RenderThread.shared.async { [self] in
                frameLock.withLock {
                    link.isPaused = true
                    if !drawablesReleased {
                        metalLayer.drawableSize = CGSize(width: 1, height: 1)
                        drawablesReleased = true
                    }
                }
            }
        } else {
            window.alphaValue = 1
            pausedLock.withLock { $0 = false }
            guard let link else { return }
            RenderThread.shared.async { [self] in
                frameLock.withLock {
                    lastTimestamp = 0
                    if drawablesReleased {
                        metalLayer.drawableSize = fullDrawableSize
                        drawablesReleased = false
                    }
                    link.isPaused = false
                }
            }
        }
    }

    var isSuppressed: Bool { suppressedLock.withLock { $0 } }

    /// Main thread. Resumes an idle surface, e.g. when the cursor comes close.
    func wake() {
        guard !isSuppressed else { return }
        let wasPaused = pausedLock.withLock { paused in
            let was = paused
            paused = false
            return was
        }
        guard wasPaused, let link else { return }
        RenderThread.shared.async { [self] in
            frameLock.withLock {
                guard !suppressedLock.withLock({ $0 }) else { return }
                lastTimestamp = 0
                if drawablesReleased {
                    metalLayer.drawableSize = fullDrawableSize
                    drawablesReleased = false
                }
            }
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
        if suppressedLock.withLock({ $0 }) { return }
        if !reportedForeignThread, Thread.current !== RenderThread.shared {
            reportedForeignThread = true
            Self.log.notice("display link delivered a frame off the render thread")
        }
        let now = update.targetPresentationTimestamp
        if lastTimestamp > 0, now - lastTimestamp > 0.05, activity == .animating {
            let gap = Int((now - lastTimestamp) * 1000)
            let thread = Thread.isMainThread ? "main" : "render"
            Self.log.debug("frame gap \(gap) ms on \(thread, privacy: .public) thread")
        }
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
        applyActivity(next, link: link, world: world)

        let count = batch.sprites.count
        if count == 0 && lastSpriteCount == 0 { return }
        lastSpriteCount = count
        draw(drawable: update.drawable, count: count)
    }

    private func applyActivity(_ next: SceneActivity, link: CAMetalDisplayLink, world: WorldSnapshot) {
        var cap = min(maxFPS, world.settings.frameRate.fps)
        if world.power.saving { cap = min(cap, 30) }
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
            if lastSpriteCount == 0 {
                pause(link)
                metalLayer.drawableSize = CGSize(width: 1, height: 1)
                drawablesReleased = true
            }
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

        guard let commands = MetalContext.shared.queue.makeCommandBuffer() else {
            inFlight.signal()
            return
        }
        MetalContext.shared.encodeSprites(into: commands, texture: drawable.texture, buffer: buffer,
                                          count: count, viewport: frame.size)
        let semaphore = inFlight
        commands.addCompletedHandler { _ in semaphore.signal() }
        commands.present(drawable)
        commands.commit()
    }
}
