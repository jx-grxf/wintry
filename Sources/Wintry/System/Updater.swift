import Foundation
import Observation
import Sparkle

@MainActor
@Observable
final class Updater {
    static let shared = Updater()

    /// `swift run` builds have no Info.plist with a feed; Sparkle would show
    /// an error dialog on every launch there.
    let isAvailable = Bundle.main.object(forInfoDictionaryKey: "SUFeedURL") != nil

    private let controller: SPUStandardUpdaterController?
    private var canCheckObservation: NSKeyValueObservation?

    private(set) var canCheckForUpdates = false

    var automaticallyChecks: Bool {
        didSet { controller?.updater.automaticallyChecksForUpdates = automaticallyChecks }
    }

    private init() {
        if isAvailable {
            let controller = SPUStandardUpdaterController(startingUpdater: true, updaterDelegate: nil,
                                                          userDriverDelegate: nil)
            self.controller = controller
            automaticallyChecks = controller.updater.automaticallyChecksForUpdates
            canCheckForUpdates = controller.updater.canCheckForUpdates
            canCheckObservation = controller.updater.observe(\.canCheckForUpdates) { [weak self] updater, _ in
                let value = updater.canCheckForUpdates
                Task { @MainActor in self?.canCheckForUpdates = value }
            }
        } else {
            controller = nil
            automaticallyChecks = false
        }
    }

    func checkForUpdates() {
        controller?.checkForUpdates(nil)
    }
}
