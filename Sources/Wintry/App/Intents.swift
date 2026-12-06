import AppIntents

enum SwitchState: String, AppEnum {
    case on, off, toggle

    static let typeDisplayRepresentation: TypeDisplayRepresentation = "State"
    static let caseDisplayRepresentations: [SwitchState: DisplayRepresentation] = [
        .on: "On", .off: "Off", .toggle: "Toggle",
    ]

    func apply(to value: Bool) -> Bool {
        switch self {
        case .on: true
        case .off: false
        case .toggle: !value
        }
    }
}

enum LightString: String, AppEnum {
    case all, menuBar, dock

    static let typeDisplayRepresentation: TypeDisplayRepresentation = "Lights"
    static let caseDisplayRepresentations: [LightString: DisplayRepresentation] = [
        .all: "All lights", .menuBar: "Menu bar lights", .dock: "Dock lights",
    ]
}

struct SetSnowIntent: AppIntent {
    static let title: LocalizedStringResource = "Set Snow"
    static let description = IntentDescription("Turns Wintry's snow on or off.")

    @Parameter(title: "State", default: .toggle)
    var state: SwitchState

    static var parameterSummary: some ParameterSummary {
        Summary("Turn snow \(\.$state)")
    }

    @MainActor
    func perform() async throws -> some IntentResult {
        let model = AppModel.shared
        model.isPaused = false
        model.settings.snow.enabled = state.apply(to: model.settings.snow.enabled)
        return .result()
    }
}

struct SetLightsIntent: AppIntent {
    static let title: LocalizedStringResource = "Set Lights"
    static let description = IntentDescription("Turns the string lights along the menu bar or the Dock on or off.")

    @Parameter(title: "Lights", default: .all)
    var lights: LightString

    @Parameter(title: "State", default: .toggle)
    var state: SwitchState

    static var parameterSummary: some ParameterSummary {
        Summary("Turn \(\.$lights) \(\.$state)")
    }

    @MainActor
    func perform() async throws -> some IntentResult {
        let model = AppModel.shared
        model.isPaused = false
        switch lights {
        case .menuBar:
            model.settings.menuBarLights.enabled = state.apply(to: model.settings.menuBarLights.enabled)
        case .dock:
            model.settings.dockLights.enabled = state.apply(to: model.settings.dockLights.enabled)
        case .all:
            let anyOn = model.settings.menuBarLights.enabled || model.settings.dockLights.enabled
            let on = state.apply(to: anyOn)
            model.settings.menuBarLights.enabled = on
            model.settings.dockLights.enabled = on
        }
        return .result()
    }
}

struct StartSnowstormIntent: AppIntent {
    static let title: LocalizedStringResource = "Start Snowstorm"
    static let description = IntentDescription("Heavy snow with strong wind for a while, then back to your own settings.")

    @Parameter(title: "Minutes", default: 5, inclusiveRange: (1, 120))
    var minutes: Int

    static var parameterSummary: some ParameterSummary {
        Summary("Start a snowstorm for \(\.$minutes) minutes")
    }

    @MainActor
    func perform() async throws -> some IntentResult {
        AppModel.shared.startSnowstorm(minutes: Double(minutes))
        return .result()
    }
}

struct LaunchFireworksIntent: AppIntent {
    static let title: LocalizedStringResource = "Launch Fireworks"
    static let description = IntentDescription("Fireworks over every screen.")

    @Parameter(title: "Seconds", default: 30, inclusiveRange: (5, 600))
    var seconds: Int

    static var parameterSummary: some ParameterSummary {
        Summary("Launch fireworks for \(\.$seconds) seconds")
    }

    @MainActor
    func perform() async throws -> some IntentResult {
        AppModel.shared.launchFireworks(duration: Double(seconds))
        return .result()
    }
}

struct SetPausedIntent: AppIntent {
    static let title: LocalizedStringResource = "Pause Wintry"
    static let description = IntentDescription("Hides or shows everything without changing your settings.")

    @Parameter(title: "Paused", default: .toggle)
    var state: SwitchState

    static var parameterSummary: some ParameterSummary {
        Summary("Set paused to \(\.$state)")
    }

    @MainActor
    func perform() async throws -> some IntentResult {
        AppModel.shared.isPaused = state.apply(to: AppModel.shared.isPaused)
        return .result()
    }
}

struct WintryShortcuts: AppShortcutsProvider {
    static var appShortcuts: [AppShortcut] {
        AppShortcut(intent: StartSnowstormIntent(), phrases: ["Start a snowstorm in \(.applicationName)"],
                    shortTitle: "Snowstorm", systemImageName: "cloud.snow.fill")
        AppShortcut(intent: LaunchFireworksIntent(), phrases: ["Launch fireworks in \(.applicationName)"],
                    shortTitle: "Fireworks", systemImageName: "fireworks")
        AppShortcut(intent: SetSnowIntent(), phrases: ["Toggle snow in \(.applicationName)"],
                    shortTitle: "Snow", systemImageName: "snowflake")
    }
}
