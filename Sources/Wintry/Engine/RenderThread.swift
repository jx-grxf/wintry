import Foundation

/// All simulation and drawing runs here, so a busy main thread (settings
/// window, menus) never costs a frame.
final class RenderThread: Thread, @unchecked Sendable {
    static let shared: RenderThread = {
        let thread = RenderThread()
        thread.name = "Wintry render"
        thread.qualityOfService = .userInteractive
        thread.start()
        thread.ready.wait()
        return thread
    }()

    private let ready = DispatchSemaphore(value: 0)
    private(set) var runLoop: RunLoop!
    private var cfRunLoop: CFRunLoop!

    override func main() {
        runLoop = RunLoop.current
        cfRunLoop = CFRunLoopGetCurrent()
        runLoop.add(NSMachPort(), forMode: .default)
        ready.signal()
        while !isCancelled {
            autoreleasepool {
                _ = runLoop.run(mode: .default, before: .distantFuture)
            }
        }
    }

    func async(_ block: @escaping () -> Void) {
        CFRunLoopPerformBlock(cfRunLoop, CFRunLoopMode.defaultMode.rawValue, block)
        CFRunLoopWakeUp(cfRunLoop)
    }
}
