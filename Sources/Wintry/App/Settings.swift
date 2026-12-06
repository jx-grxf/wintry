import Foundation

enum OverlayPlacement: String, Codable, CaseIterable, Identifiable {
    case aboveEverything
    case aboveWindows
    case desktop

    var id: String { rawValue }

    var title: String {
        switch self {
        case .aboveEverything: "Above everything"
        case .aboveWindows: "Above windows, below menu bar"
        case .desktop: "On the desktop, behind windows"
        }
    }
}

enum LightPattern: String, Codable, CaseIterable, Identifiable {
    case steady, twinkle, wave, chase, alternate
    var id: String { rawValue }
    var title: String { rawValue.capitalized }
}

enum LightPalette: String, Codable, CaseIterable, Identifiable {
    case classic, warmWhite, coolWhite, candyCane, evergreen, rainbow
    var id: String { rawValue }

    var title: String {
        switch self {
        case .classic: "Classic"
        case .warmWhite: "Warm white"
        case .coolWhite: "Cool white"
        case .candyCane: "Candy cane"
        case .evergreen: "Evergreen"
        case .rainbow: "Rainbow"
        }
    }
}

enum LightStyle: String, Codable, CaseIterable, Identifiable {
    case classic, small, edison, fairy, globe
    var id: String { rawValue }

    var title: String {
        switch self {
        case .classic: "Classic bulbs"
        case .small: "Small bulbs"
        case .edison: "Edison bulbs"
        case .fairy: "Fairy lights"
        case .globe: "Glass globes"
        }
    }
}

enum CableColor: String, Codable, CaseIterable, Identifiable {
    case pine, black, white, copper
    var id: String { rawValue }
    var title: String { rawValue.capitalized }
}

enum MouseReaction: String, Codable, CaseIterable, Identifiable {
    case none, swing, fade
    var id: String { rawValue }

    var title: String {
        switch self {
        case .none: "Nothing"
        case .swing: "Lights swing away"
        case .fade: "Lights fade out"
        }
    }
}

enum PointerEffect: String, Codable, CaseIterable, Identifiable {
    case snowfall, sparkles, confetti, comet, fireworks
    var id: String { rawValue }
    var title: String { rawValue.capitalized }
}

enum PowerMode: String, Codable, CaseIterable, Identifiable {
    case never, onLowBattery, onBattery, always
    var id: String { rawValue }

    var title: String {
        switch self {
        case .never: "Never"
        case .always: "Always"
        case .onBattery: "On battery"
        case .onLowBattery: "On low battery or Low Power Mode"
        }
    }
}

enum FrameRateLimit: String, Codable, CaseIterable, Identifiable {
    case display, fps60, fps30
    var id: String { rawValue }

    var title: String {
        switch self {
        case .display: "Display maximum"
        case .fps60: "60 Hz"
        case .fps30: "30 Hz"
        }
    }

    var fps: Float {
        switch self {
        case .display: .infinity
        case .fps60: 60
        case .fps30: 30
        }
    }
}

struct SnowSettings: Codable, Equatable {
    var enabled = true
    var amount = 0.3
    var flakeSize = 0.3
    var fallSpeed = 0.3
    var wind = 0.0
    var settleOnWindows = true
    var settleAtBottom = true
    var capMenuBar = true
    var repelStrength = 0.5
    var placement = OverlayPlacement.aboveEverything
}

struct LightSettings: Codable, Equatable {
    var enabled: Bool
    var opacity = 1.0
    var placement = OverlayPlacement.aboveEverything
    var style = LightStyle.classic
    var pattern = LightPattern.twinkle
    var palette = LightPalette.classic
    var bulbSize = 0.5
    var spacing = 0.5
    var swagWidth = 0.5
    var swagDepth = 0.4
    var cableThickness = 0.4
    var cableColor = CableColor.pine
    var patternSpeed = 0.5
    var mouseReaction = MouseReaction.swing

    static let menuBar = LightSettings(enabled: true)
    static let dock = LightSettings(enabled: false, swagDepth: 0.25)
}

struct PointerSettings: Codable, Equatable {
    var enabled = false
    var effect = PointerEffect.sparkles
    var intensity = 0.5
}

struct NewYearSettings: Codable, Equatable {
    var fireworksAtMidnight = true
    var showCountdown = true
    var intensity = 0.6
    var showLength = 60.0
}

struct WintrySettings: Codable, Equatable {
    var snow = SnowSettings()
    var menuBarLights = LightSettings.menuBar
    var dockLights = LightSettings.dock
    var pointer = PointerSettings()
    var newYear = NewYearSettings()
    var powerSaving = PowerMode.onLowBattery
    /// Snow falls smoothly at 60 Hz; 120 Hz doubles the work for little gain.
    var frameRate = FrameRateLimit.fps60
    var showInFullScreenApps = false

    static let storageKey = "settings.v1"

    static func load(from defaults: UserDefaults = .standard) -> WintrySettings {
        guard let data = defaults.data(forKey: storageKey) else { return WintrySettings() }
        return (try? JSONDecoder().decode(WintrySettings.self, from: data)) ?? WintrySettings()
    }

    func save(to defaults: UserDefaults = .standard) {
        if let data = try? JSONEncoder().encode(self) {
            defaults.set(data, forKey: Self.storageKey)
        }
    }
}

// Settings added in later versions must not reset everything a user tuned,
// so every field falls back to its default when missing from stored JSON.
extension SnowSettings {
    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        let d = SnowSettings()
        enabled = try c.decodeIfPresent(Bool.self, forKey: .enabled) ?? d.enabled
        amount = try c.decodeIfPresent(Double.self, forKey: .amount) ?? d.amount
        flakeSize = try c.decodeIfPresent(Double.self, forKey: .flakeSize) ?? d.flakeSize
        fallSpeed = try c.decodeIfPresent(Double.self, forKey: .fallSpeed) ?? d.fallSpeed
        wind = try c.decodeIfPresent(Double.self, forKey: .wind) ?? d.wind
        settleOnWindows = try c.decodeIfPresent(Bool.self, forKey: .settleOnWindows) ?? d.settleOnWindows
        settleAtBottom = try c.decodeIfPresent(Bool.self, forKey: .settleAtBottom) ?? d.settleAtBottom
        capMenuBar = try c.decodeIfPresent(Bool.self, forKey: .capMenuBar) ?? d.capMenuBar
        repelStrength = try c.decodeIfPresent(Double.self, forKey: .repelStrength) ?? d.repelStrength
        placement = try c.decodeIfPresent(OverlayPlacement.self, forKey: .placement) ?? d.placement
    }
}

extension LightSettings {
    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        let d = LightSettings(enabled: false)
        enabled = try c.decodeIfPresent(Bool.self, forKey: .enabled) ?? d.enabled
        opacity = try c.decodeIfPresent(Double.self, forKey: .opacity) ?? d.opacity
        placement = try c.decodeIfPresent(OverlayPlacement.self, forKey: .placement) ?? d.placement
        style = try c.decodeIfPresent(LightStyle.self, forKey: .style) ?? d.style
        pattern = try c.decodeIfPresent(LightPattern.self, forKey: .pattern) ?? d.pattern
        palette = try c.decodeIfPresent(LightPalette.self, forKey: .palette) ?? d.palette
        bulbSize = try c.decodeIfPresent(Double.self, forKey: .bulbSize) ?? d.bulbSize
        spacing = try c.decodeIfPresent(Double.self, forKey: .spacing) ?? d.spacing
        swagWidth = try c.decodeIfPresent(Double.self, forKey: .swagWidth) ?? d.swagWidth
        swagDepth = try c.decodeIfPresent(Double.self, forKey: .swagDepth) ?? d.swagDepth
        cableThickness = try c.decodeIfPresent(Double.self, forKey: .cableThickness) ?? d.cableThickness
        cableColor = try c.decodeIfPresent(CableColor.self, forKey: .cableColor) ?? d.cableColor
        patternSpeed = try c.decodeIfPresent(Double.self, forKey: .patternSpeed) ?? d.patternSpeed
        mouseReaction = try c.decodeIfPresent(MouseReaction.self, forKey: .mouseReaction) ?? d.mouseReaction
    }
}

extension PointerSettings {
    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        let d = PointerSettings()
        enabled = try c.decodeIfPresent(Bool.self, forKey: .enabled) ?? d.enabled
        effect = try c.decodeIfPresent(PointerEffect.self, forKey: .effect) ?? d.effect
        intensity = try c.decodeIfPresent(Double.self, forKey: .intensity) ?? d.intensity
    }
}

extension NewYearSettings {
    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        let d = NewYearSettings()
        fireworksAtMidnight = try c.decodeIfPresent(Bool.self, forKey: .fireworksAtMidnight) ?? d.fireworksAtMidnight
        showCountdown = try c.decodeIfPresent(Bool.self, forKey: .showCountdown) ?? d.showCountdown
        intensity = try c.decodeIfPresent(Double.self, forKey: .intensity) ?? d.intensity
        showLength = try c.decodeIfPresent(Double.self, forKey: .showLength) ?? d.showLength
    }
}

extension WintrySettings {
    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        let d = WintrySettings()
        snow = try c.decodeIfPresent(SnowSettings.self, forKey: .snow) ?? d.snow
        menuBarLights = try c.decodeIfPresent(LightSettings.self, forKey: .menuBarLights) ?? d.menuBarLights
        dockLights = try c.decodeIfPresent(LightSettings.self, forKey: .dockLights) ?? d.dockLights
        pointer = try c.decodeIfPresent(PointerSettings.self, forKey: .pointer) ?? d.pointer
        newYear = try c.decodeIfPresent(NewYearSettings.self, forKey: .newYear) ?? d.newYear
        powerSaving = try c.decodeIfPresent(PowerMode.self, forKey: .powerSaving) ?? d.powerSaving
        frameRate = try c.decodeIfPresent(FrameRateLimit.self, forKey: .frameRate) ?? d.frameRate
        showInFullScreenApps = try c.decodeIfPresent(Bool.self, forKey: .showInFullScreenApps) ?? d.showInFullScreenApps
    }
}
