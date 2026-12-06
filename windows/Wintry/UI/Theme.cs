using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Wintry.Platform;
using Windows.UI;
using Colors = Microsoft.UI.Colors;

namespace Wintry.UI;

/// <summary>
/// Theme-aware styles for the C#-built windows. Brushes come from ThemeResource setters so they follow
/// each window's RequestedTheme and live Light/Dark switches; looking them up once in
/// Application.Resources always returned the app theme (black text on the dark welcome window).
/// </summary>
internal static class Theme
{
    private const string Xaml = """
        <ResourceDictionary
            xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Style x:Key="Wintry.Card" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource CardBackgroundFillColorDefaultBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource CardStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="8" />
          </Style>
          <Style x:Key="Wintry.Tile" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource CardBackgroundFillColorDefaultBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource CardStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="8" />
          </Style>
          <Style x:Key="Wintry.TileSelected" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource CardBackgroundFillColorSecondaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource AccentFillColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="8" />
          </Style>
          <Style x:Key="Wintry.Divider" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource DividerStrokeColorDefaultBrush}" />
            <Setter Property="Height" Value="1" />
          </Style>
          <Style x:Key="Wintry.KeyCap" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource ControlFillColorDefaultBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource ControlStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="4" />
            <Setter Property="Padding" Value="8,2,8,3" />
          </Style>
          <Style x:Key="Wintry.Secondary" TargetType="TextBlock">
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorSecondaryBrush}" />
          </Style>
          <Style x:Key="Wintry.Critical" TargetType="TextBlock">
            <Setter Property="Foreground" Value="{ThemeResource SystemFillColorCriticalBrush}" />
          </Style>
          <Style x:Key="Wintry.RingOn" TargetType="Border">
            <Setter Property="BorderBrush" Value="{ThemeResource AccentFillColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="2" />
            <Setter Property="CornerRadius" Value="10" />
            <Setter Property="Padding" Value="1" />
          </Style>
          <Style x:Key="Wintry.RingOff" TargetType="Border">
            <Setter Property="BorderBrush" Value="Transparent" />
            <Setter Property="BorderThickness" Value="2" />
            <Setter Property="CornerRadius" Value="10" />
            <Setter Property="Padding" Value="1" />
          </Style>
        </ResourceDictionary>
        """;

    private static ResourceDictionary? styles;

    /// <summary>Call once after XamlControlsResources is merged into the application.</summary>
    public static void Load()
    {
        styles ??= (ResourceDictionary)XamlReader.Load(Xaml);
        if (!Application.Current.Resources.MergedDictionaries.Contains(styles))
            Application.Current.Resources.MergedDictionaries.Add(styles);
    }

    public static Style Style(string key)
    {
        Load();
        return (Style)styles![$"Wintry.{key}"];
    }

    public static T With<T>(this T element, string style) where T : FrameworkElement
    {
        element.Style = Style(style);
        return element;
    }

    public static SolidColorBrush Brush(Color color) => new(color);
    public static SolidColorBrush Brush(byte r, byte g, byte b, byte a = 255) => new(Color.FromArgb(a, r, g, b));
    public static Color Rgb(byte r, byte g, byte b, byte a = 255) => Color.FromArgb(a, r, g, b);

    // Category tints from the macOS settings sidebar. They mark a feature, never an action.
    public static readonly Color SnowTint = Rgb(64, 133, 242);
    public static readonly Color TopLightsTint = Rgb(240, 140, 30);
    public static readonly Color TaskbarTint = Rgb(52, 178, 92);
    public static readonly Color PointerTint = Rgb(162, 92, 232);
    public static readonly Color NewYearTint = Rgb(232, 72, 130);
    public static readonly Color EnergyTint = Rgb(32, 168, 170);
    public static readonly Color NeutralTint = Rgb(128, 134, 146);

    public static Uri Asset(string name) => new(Path.Combine(AppContext.BaseDirectory, "Assets", name));

    /// <summary>The app icon is a full-bleed square; clip it to a rounded tile so it sits like a Windows app icon.</summary>
    public static Border AppIcon(double size, double radius = -1) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(radius < 0 ? Math.Round(size * 0.225) : radius),
        Background = new ImageBrush
        {
            ImageSource = new BitmapImage(Asset("AppIcon.png")) { DecodePixelWidth = (int)Math.Ceiling(size * 3) },
            Stretch = Stretch.UniformToFill
        }
    };

    public static Border RoundImage(string asset, double size) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 2),
        Background = new ImageBrush
        {
            ImageSource = new BitmapImage(Asset(asset)) { DecodePixelWidth = (int)Math.Ceiling(size * 3) },
            Stretch = Stretch.UniformToFill
        }
    };

    /// <summary>
    /// Puts the window's content under the caption buttons and tints them for the current theme.
    /// <paramref name="fixedDark"/> pins the colours for windows that always draw a dark background.
    /// </summary>
    public static void ExtendTitleBar(Window window, UIElement dragRegion, FrameworkElement root, bool fixedDark = false,
        bool tall = false)
    {
        window.ExtendsContentIntoTitleBar = true;
        window.SetTitleBar(dragRegion);
        var bar = window.AppWindow.TitleBar;
        bar.PreferredHeightOption = tall ? TitleBarHeightOption.Tall : TitleBarHeightOption.Standard;
        nint hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);

        void Apply()
        {
            bool dark = fixedDark || root.ActualTheme == ElementTheme.Dark;
            var ink = dark ? Colors.White : Colors.Black;
            bar.ButtonBackgroundColor = Colors.Transparent;
            bar.ButtonInactiveBackgroundColor = Colors.Transparent;
            bar.ButtonForegroundColor = ink;
            bar.ButtonHoverForegroundColor = ink;
            bar.ButtonPressedForegroundColor = ink;
            bar.ButtonInactiveForegroundColor = Rgb(ink.R, ink.G, ink.B, 0x73);
            bar.ButtonHoverBackgroundColor = Rgb(ink.R, ink.G, ink.B, dark ? (byte)0x17 : (byte)0x0F);
            bar.ButtonPressedBackgroundColor = Rgb(ink.R, ink.G, ink.B, dark ? (byte)0x0F : (byte)0x0A);
            int immersiveDark = dark ? 1 : 0;
            Native.DwmSetWindowAttribute(hwnd, 20, ref immersiveDark, 4); // DWMWA_USE_IMMERSIVE_DARK_MODE
        }

        Apply();
        if (!fixedDark)
            root.ActualThemeChanged += (_, _) => Apply();
    }
}

/// <summary>Segoe Fluent Icons code points used by Wintry, each checked against the Windows 11 icon font.</summary>
internal static class Glyphs
{
    public const string Settings = "";      // Setting
    public const string Power = "";         // PowerButton
    public const string Lightbulb = "";     // Lightbulb
    public const string Monitor = "";       // TVMonitor
    public const string Star = "";          // FavoriteStar
    public const string Energy = "";        // LightningBolt
    public const string Keyboard = "";      // KeyboardClassic
    public const string Info = "";          // Info
    public const string Pause = "";         // Pause
    public const string Play = "";          // Play
    public const string Refresh = "";       // Refresh
    public const string Palette = "";       // Color
    public const string Layers = "";        // MapLayers
    public const string Clock = "";         // Recent
    public const string Calendar = "";      // Calendar
    public const string Brightness = "";    // Brightness
    public const string Personalize = "";   // Personalize
    public const string FullScreen = "";    // FullScreen
    public const string Reset = "";         // UpdateRestore
    public const string Globe = "";         // Globe
    public const string Speed = "";         // Stopwatch
    public const string Back = "";          // Back
    public const string Forward = "";       // Forward
}

internal static class Icons
{
    // design/snowflake.svg on a 1024 grid. Segoe Fluent Icons has no snowflake glyph (U+E9C9 is empty).
    private const string Snowflake = "F1 M541,512 L541,112 A29,29 0 0 0 483,112 L483,512 A29,29 0 0 0 541,512 Z M524.3,359.8 L618.9,285.9 A20,20 0 0 0 594.2,254.4 L499.7,328.2 A20,20 0 0 0 524.3,359.8 Z M524.3,328.2 L429.8,254.4 A20,20 0 0 0 405.1,285.9 L499.7,359.8 A20,20 0 0 0 524.3,328.2 Z M522.5,245.4 L595,188.8 A17,17 0 0 0 574,162 L501.5,218.6 A17,17 0 0 0 522.5,245.4 Z M522.5,218.6 L450,162 A17,17 0 0 0 429,188.8 L501.5,245.4 A17,17 0 0 0 522.5,218.6 Z M526.5,486.9 L180.1,286.9 A29,29 0 0 0 151.1,337.1 L497.5,537.1 A29,29 0 0 0 526.5,486.9 Z M386.3,425.2 L369.6,306.4 A20,20 0 0 0 330,312 L346.7,430.8 A20,20 0 0 0 386.3,425.2 Z M359,409.5 L247.8,454.4 A20,20 0 0 0 262.7,491.5 L374,446.5 A20,20 0 0 0 359,409.5 Z M286.3,369.6 L273.5,278.5 A17,17 0 0 0 239.9,283.3 L252.7,374.4 A17,17 0 0 0 286.3,369.6 Z M263.1,356.2 L177.8,390.7 A17,17 0 0 0 190.6,422.2 L275.9,387.8 A17,17 0 0 0 263.1,356.2 Z M497.5,486.9 L151.1,686.9 A29,29 0 0 0 180.1,737.1 L526.5,537.1 A29,29 0 0 0 497.5,486.9 Z M374,577.5 L262.7,532.5 A20,20 0 0 0 247.8,569.6 L359,614.5 A20,20 0 0 0 374,577.5 Z M346.7,593.2 L330,712 A20,20 0 0 0 369.6,717.6 L386.3,598.8 A20,20 0 0 0 346.7,593.2 Z M275.9,636.2 L190.6,601.8 A17,17 0 0 0 177.8,633.3 L263.1,667.8 A17,17 0 0 0 275.9,636.2 Z M252.7,649.6 L239.9,740.7 A17,17 0 0 0 273.5,745.5 L286.3,654.4 A17,17 0 0 0 252.7,649.6 Z M483,512 L483,912 A29,29 0 0 0 541,912 L541,512 A29,29 0 0 0 483,512 Z M499.7,664.2 L405.1,738.1 A20,20 0 0 0 429.8,769.6 L524.3,695.8 A20,20 0 0 0 499.7,664.2 Z M499.7,695.8 L594.2,769.6 A20,20 0 0 0 618.9,738.1 L524.3,664.2 A20,20 0 0 0 499.7,695.8 Z M501.5,778.6 L429,835.2 A17,17 0 0 0 450,862 L522.5,805.4 A17,17 0 0 0 501.5,778.6 Z M501.5,805.4 L574,862 A17,17 0 0 0 595,835.2 L522.5,778.6 A17,17 0 0 0 501.5,805.4 Z M497.5,537.1 L843.9,737.1 A29,29 0 0 0 872.9,686.9 L526.5,486.9 A29,29 0 0 0 497.5,537.1 Z M637.7,598.8 L654.4,717.6 A20,20 0 0 0 694,712 L677.3,593.2 A20,20 0 0 0 637.7,598.8 Z M665,614.5 L776.2,569.6 A20,20 0 0 0 761.3,532.5 L650,577.5 A20,20 0 0 0 665,614.5 Z M737.7,654.4 L750.5,745.5 A17,17 0 0 0 784.1,740.7 L771.3,649.6 A17,17 0 0 0 737.7,654.4 Z M760.9,667.8 L846.2,633.3 A17,17 0 0 0 833.4,601.8 L748.1,636.2 A17,17 0 0 0 760.9,667.8 Z M526.5,537.1 L872.9,337.1 A29,29 0 0 0 843.9,286.9 L497.5,486.9 A29,29 0 0 0 526.5,537.1 Z M650,446.5 L761.3,491.5 A20,20 0 0 0 776.2,454.4 L665,409.5 A20,20 0 0 0 650,446.5 Z M677.3,430.8 L694,312 A20,20 0 0 0 654.4,306.4 L637.7,425.2 A20,20 0 0 0 677.3,430.8 Z M748.1,387.8 L833.4,422.2 A17,17 0 0 0 846.2,390.7 L760.9,356.2 A17,17 0 0 0 748.1,387.8 Z M771.3,374.4 L784.1,283.3 A17,17 0 0 0 750.5,278.5 L737.7,369.6 A17,17 0 0 0 771.3,374.4 Z M586.5,469 L512,426 L437.5,469 L437.5,555 L512,598 L586.5,555 Z";
    // A four-point sparkle on a 24 grid, the stand-in for SF Symbols' "sparkles".
    private const string Sparkle = "F1 M10,1.5 Q10,10 18.5,10 Q10,10 10,18.5 Q10,10 1.5,10 Q10,10 10,1.5 Z " +
        "M18.5,13.5 Q18.5,17.5 22.5,17.5 Q18.5,17.5 18.5,21.5 Q18.5,17.5 14.5,17.5 Q18.5,17.5 18.5,13.5 Z " +
        "M18.5,1 Q18.5,4 21.5,4 Q18.5,4 18.5,7 Q18.5,4 15.5,4 Q18.5,4 18.5,1 Z";

    public static IconElement Glyph(string glyph, double size = 16) => new FontIcon
    {
        Glyph = glyph,
        FontSize = size,
        FontFamily = new FontFamily("Segoe Fluent Icons,Segoe MDL2 Assets")
    };

    public static IconElement SnowflakeIcon(double size = 16) => Path(Snowflake, 1024, size);
    public static IconElement SparkleIcon(double size = 16) => Path(Sparkle, 24, size);

    public static IconElement Feature(Engine.Feature feature, double size = 16) => feature switch
    {
        Engine.Feature.Snow => SnowflakeIcon(size),
        Engine.Feature.TopLights => Glyph(Glyphs.Lightbulb, size),
        Engine.Feature.TaskbarLights => Glyph(Glyphs.Monitor, size),
        Engine.Feature.Pointer => SparkleIcon(size),
        _ => Glyph(Glyphs.Star, size)
    };

    private static IconElement Path(string data, double grid, double size)
    {
        // PathIcon draws its geometry unscaled, so scale the geometry to the icon box.
        var icon = (PathIcon)XamlReader.Load(
            $"<PathIcon xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Data=\"{data}\" />");
        icon.Data.Transform = new ScaleTransform { ScaleX = size / grid, ScaleY = size / grid };
        icon.Width = size;
        icon.Height = size;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        return icon;
    }
}
