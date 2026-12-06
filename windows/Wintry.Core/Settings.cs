using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wintry.Core;

public enum OverlayPlacement { AboveEverything, AboveWindows, Desktop }
public enum LightPattern { Steady, Twinkle, Wave, Chase, Alternate }
public enum LightPalette { Classic, WarmWhite, CoolWhite, CandyCane, Evergreen, Rainbow }
public enum LightStyle { Classic, Small, Edison, Fairy, Globe }
public enum CableColor { Pine, Black, White, Copper }
public enum MouseReaction { None, Swing, Fade }
public enum PointerEffect { Snowfall, Sparkles, Confetti, Comet, Fireworks }
public enum PowerMode { Never, OnLowBattery, OnBattery, Always }
public enum FrameRateLimit { Display, Fps60, Fps30 }
public enum SnowPreset { Flurries, Snowfall, Blizzard }

public sealed record SnowSettings
{
    public bool Enabled { get; init; } = true;
    public float Amount { get; init; } = 0.3f;
    public float FlakeSize { get; init; } = 0.3f;
    public float FallSpeed { get; init; } = 0.3f;
    public float Wind { get; init; }
    public bool SettleOnWindows { get; init; } = true;
    public bool SettleAtBottom { get; init; } = true;
    public bool CapTopEdge { get; init; } = true;
    public float RepelStrength { get; init; } = 0.5f;
    public OverlayPlacement Placement { get; init; }

    public SnowSettings Apply(SnowPreset preset) => preset switch
    {
        SnowPreset.Flurries => this with { Amount = 0.15f, FlakeSize = 0.25f, FallSpeed = 0.2f, Wind = 0 },
        SnowPreset.Blizzard => this with { Amount = 0.85f, FlakeSize = 0.4f, FallSpeed = 0.75f, Wind = 0.55f },
        _ => this with { Amount = 0.3f, FlakeSize = 0.3f, FallSpeed = 0.3f, Wind = 0 }
    };

    public bool Matches(SnowPreset preset)
    {
        var target = Apply(preset);
        return MathF.Abs(Amount - target.Amount) < 0.01f &&
            MathF.Abs(FlakeSize - target.FlakeSize) < 0.01f &&
            MathF.Abs(FallSpeed - target.FallSpeed) < 0.01f &&
            MathF.Abs(Wind - target.Wind) < 0.01f;
    }

    public SnowPreset? ActivePreset()
    {
        foreach (var preset in Enum.GetValues<SnowPreset>())
            if (Matches(preset))
                return preset;
        return null;
    }
}

public record LightSettings
{
    public bool Enabled { get; init; } = true;
    public float Opacity { get; init; } = 1;
    public OverlayPlacement Placement { get; init; }
    public LightStyle Style { get; init; }
    public LightPattern Pattern { get; init; } = LightPattern.Twinkle;
    public LightPalette Palette { get; init; }
    public float BulbSize { get; init; } = 0.5f;
    public float Spacing { get; init; } = 0.5f;
    public float SwagWidth { get; init; } = 0.5f;
    public float SwagDepth { get; init; } = 0.4f;
    public float CableThickness { get; init; } = 0.4f;
    public CableColor CableColor { get; init; }
    public float PatternSpeed { get; init; } = 0.5f;
    public MouseReaction MouseReaction { get; init; } = MouseReaction.Swing;
}

public sealed record TaskbarLightSettings : LightSettings
{
    public TaskbarLightSettings()
    {
        Enabled = false;
        SwagDepth = 0.25f;
    }
}

public sealed record PointerSettings
{
    public bool Enabled { get; init; }
    public PointerEffect Effect { get; init; } = PointerEffect.Sparkles;
    public float Intensity { get; init; } = 0.5f;
}

public sealed record NewYearSettings
{
    public bool FireworksAtMidnight { get; init; } = true;
    public bool ShowCountdown { get; init; } = true;
    public float Intensity { get; init; } = 0.6f;
    public float ShowLength { get; init; } = 60;
}

[Flags]
public enum HotkeyModifiers : uint { None = 0, Alt = 1, Control = 2, Shift = 4, Windows = 8 }
public readonly record struct Hotkey(uint Key, HotkeyModifiers Modifiers)
{
    public static Hotkey Default(char key) => new(key, HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Windows);

    public string Format()
    {
        if (Key == 0)
            return "Off";
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Windows)) parts.Add("Win");
        parts.Add(((char)Key).ToString());
        return string.Join(" + ", parts);
    }
}

public sealed record HotkeySettings
{
    public Hotkey Snow { get; init; } = Hotkey.Default('S');
    public Hotkey Lights { get; init; } = Hotkey.Default('L');
    public Hotkey Pause { get; init; } = Hotkey.Default('P');
    public Hotkey Fireworks { get; init; } = Hotkey.Default('F');
}

public sealed record WintrySettings
{
    public SnowSettings Snow { get; init; } = new();
    public LightSettings TopLights { get; init; } = new();
    public TaskbarLightSettings TaskbarLights { get; init; } = new();
    public PointerSettings Pointer { get; init; } = new();
    public NewYearSettings NewYear { get; init; } = new();
    public HotkeySettings Hotkeys { get; init; } = new();
    public PowerMode PowerSaving { get; init; } = PowerMode.OnLowBattery;
    public FrameRateLimit FrameRate { get; init; } = FrameRateLimit.Fps60;
    public bool ShowInFullScreenApps { get; init; }
    public bool HalfResolutionSnow { get; init; } = true;
    public bool WelcomeSeen { get; init; }
    public bool CheckForUpdates { get; init; } = true;

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };
}
