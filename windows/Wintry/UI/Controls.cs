using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Wintry.Core;
using Wintry.Engine;
using Wintry.Platform;
using Windows.UI;

namespace Wintry.UI;

internal static class Controls
{
    public static readonly string[] FeatureNames = ["Snow", "Top Lights", "Taskbar Lights", "Pointer", "Fireworks"];
    public static readonly string[] FeatureIcons = ["\uE9C9", "\uE781", "\uE7F4", "\uE8B0", "\uE734"];

    public static Brush? ResourceBrush(string key) =>
        Application.Current.Resources.TryGetValue(key, out var value) ? value as Brush : null;

    public static Style? ResourceStyle(string key) =>
        Application.Current.Resources.TryGetValue(key, out var value) ? value as Style : null;

    public static TextBlock Text(string text, double size = 14, bool secondary = false) => new()
    {
        Text = text,
        FontSize = size,
        TextWrapping = TextWrapping.Wrap,
        Foreground = secondary ? ResourceBrush("TextFillColorSecondaryBrush") : null
    };

    public static TextBlock Heading(string text, double size = 24)
    {
        var label = Text(text, size);
        label.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        return label;
    }

    public static Button Button(string text, Action action, bool accent = false)
    {
        var button = new Button { Content = text };
        if (accent && ResourceStyle("AccentButtonStyle") is { } style)
            button.Style = style;
        button.Click += (_, _) => action();
        return button;
    }

    public static ToggleSwitch Switch(string name, bool enabled, Action<bool> set, string? description = null)
    {
        var toggle = new ToggleSwitch { Header = name, IsOn = enabled };
        if (description is not null)
            ToolTipService.SetToolTip(toggle, description);
        toggle.Toggled += (_, _) => set(toggle.IsOn);
        return toggle;
    }

    public static Grid SwitchRow(string title, string detail, bool enabled, Action<bool> set, out ToggleSwitch toggle)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var copy = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(Text(title, 14));
        copy.Children.Add(Text(detail, 12, secondary: true));
        toggle = new ToggleSwitch
        {
            IsOn = enabled,
            OnContent = "",
            OffContent = "",
            MinWidth = 0,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(toggle, title);
        var current = toggle;
        current.Toggled += (_, _) => set(current.IsOn);
        Grid.SetColumn(copy, 0);
        Grid.SetColumn(current, 1);
        grid.Children.Add(copy);
        grid.Children.Add(current);
        return grid;
    }

    public static Slider Slider(string name, float value, Action<float> set, double min = 0, double max = 1, double step = 0.01)
    {
        var slider = new Slider
        {
            Header = name,
            Minimum = min,
            Maximum = max,
            StepFrequency = step,
            Value = Math.Clamp(value, min, max),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        slider.ValueChanged += (_, e) => set((float)e.NewValue);
        return slider;
    }

    public static ComboBox Select<T>(string name, T selected, Action<T> set) where T : struct, Enum
    {
        var select = new ComboBox { Header = name, HorizontalAlignment = HorizontalAlignment.Stretch };
        var values = Enum.GetValues<T>();
        foreach (var value in values)
            select.Items.Add(Label(value));
        select.SelectedIndex = Array.IndexOf(values, selected);
        select.SelectionChanged += (_, _) =>
        {
            if (select.SelectedIndex >= 0)
                set(values[select.SelectedIndex]);
        };
        return select;
    }

    public static string Label<T>(T value) where T : struct, Enum => value switch
    {
        OverlayPlacement.AboveEverything => "Above everything",
        OverlayPlacement.AboveWindows => "Above windows, below the taskbar",
        OverlayPlacement.Desktop => "On the desktop, behind windows",
        FrameRateLimit.Display => "Display maximum",
        FrameRateLimit.Fps60 => "60 Hz",
        FrameRateLimit.Fps30 => "30 Hz",
        LightStyle.Classic => "Classic C9 bulbs",
        LightStyle.Small => "Small C7 bulbs",
        LightStyle.Edison => "Edison bulbs",
        LightStyle.Fairy => "Fairy lights",
        LightStyle.Globe => "Glass globes",
        MouseReaction.None => "Nothing",
        MouseReaction.Swing => "Lights swing away",
        MouseReaction.Fade => "Lights fade out",
        PowerMode.OnLowBattery => "Low battery or Energy Saver",
        _ => global::System.Text.RegularExpressions.Regex.Replace(value.ToString(), "([a-z])([A-Z])", "$1 $2")
    };

    public static Border Card(UIElement content, double padding = 12, double radius = 10) => new()
    {
        Child = content,
        Padding = new Thickness(padding),
        CornerRadius = new CornerRadius(radius),
        Background = ResourceBrush("CardBackgroundFillColorDefaultBrush"),
        BorderBrush = ResourceBrush("CardStrokeColorDefaultBrush"),
        BorderThickness = new Thickness(1)
    };

    public static void SetEnabledRecursive(UIElement element, bool enabled)
    {
        if (element is Control control)
            control.IsEnabled = enabled;
        if (element is Panel panel)
            foreach (var child in panel.Children)
                SetEnabledRecursive(child, enabled);
        else if (element is Border { Child: { } child })
            SetEnabledRecursive(child, enabled);
    }

    public static void Resize(Window window, int width, int height)
    {
        var monitors = MonitorInfo.Enumerate();
        var monitor = monitors.FirstOrDefault(m => m.Primary) ?? monitors.FirstOrDefault();
        if (monitor is null)
        {
            window.AppWindow.Resize(new(width, height));
            return;
        }
        var work = monitor.Work;
        int w = Math.Min((int)Math.Ceiling(width * monitor.Scale), work.Width);
        int h = Math.Min((int)Math.Ceiling(height * monitor.Scale), work.Height);
        window.AppWindow.MoveAndResize(new(work.Left + (work.Width - w) / 2, work.Top + (work.Height - h) / 2, w, h));
    }

    public static StackPanel BuildQuick(WintryController app, Feature feature, Action? refresh = null)
    {
        var controls = new StackPanel { Spacing = 8 };
        switch (feature)
        {
            case Feature.Snow:
                var presets = new Grid { ColumnSpacing = 6 };
                var allPresets = Enum.GetValues<SnowPreset>();
                var activePreset = app.Settings.Snow.ActivePreset();
                for (int i = 0; i < allPresets.Length; i++)
                {
                    presets.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
                    var preset = allPresets[i];
                    var button = Button(preset.ToString(), () =>
                    {
                        app.Change(s => s with { Snow = s.Snow.Apply(preset) });
                        refresh?.Invoke();
                    }, accent: activePreset == preset);
                    button.HorizontalAlignment = HorizontalAlignment.Stretch;
                    Grid.SetColumn(button, i);
                    presets.Children.Add(button);
                }
                controls.Children.Add(presets);
                controls.Children.Add(Slider("Amount", app.Settings.Snow.Amount, v =>
                    app.Change(s => s with { Snow = s.Snow with { Amount = v } })));
                controls.Children.Add(Slider("Wind", app.Settings.Snow.Wind, v =>
                    app.Change(s => s with { Snow = s.Snow with { Wind = v } }), -1, 1));
                break;
            case Feature.Pointer:
                controls.Children.Add(Select("Effect", app.Settings.Pointer.Effect, v =>
                    app.Change(s => s with { Pointer = s.Pointer with { Effect = v } })));
                controls.Children.Add(Slider("Intensity", app.Settings.Pointer.Intensity, v =>
                    app.Change(s => s with { Pointer = s.Pointer with { Intensity = v } })));
                break;
            default:
                var light = ReadLight(app.Settings, feature);
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
                var styleSelect = Select("Style", light.Style, v => ChangeLight(app, feature, l => l with { Style = v }));
                var patternSelect = Select("Pattern", light.Pattern, v => ChangeLight(app, feature, l => l with { Pattern = v }));
                Grid.SetColumn(styleSelect, 0);
                Grid.SetColumn(patternSelect, 1);
                row.Children.Add(styleSelect);
                row.Children.Add(patternSelect);
                controls.Children.Add(row);
                controls.Children.Add(PalettePicker(light.Palette, v =>
                {
                    ChangeLight(app, feature, l => l with { Palette = v });
                    refresh?.Invoke();
                }));
                controls.Children.Add(Slider("Opacity", light.Opacity, v =>
                    ChangeLight(app, feature, l => l with { Opacity = v }), 0.2, 1));
                break;
        }
        return controls;
    }

    public static StackPanel PalettePicker(LightPalette selected, Action<LightPalette> onSelect)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (var palette in Enum.GetValues<LightPalette>())
        {
            var current = palette;
            var colors = LightsScene.Colors(current);
            var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            int take = Math.Min(3, colors.Length);
            for (int i = 0; i < take; i++)
            {
                var rgb = colors[i];
                dots.Children.Add(new Border
                {
                    Width = 9,
                    Height = 9,
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(Color.FromArgb(255, (byte)(rgb.X * 255), (byte)(rgb.Y * 255), (byte)(rgb.Z * 255)))
                });
            }
            var button = new Button
            {
                Content = dots,
                Padding = new Thickness(7, 5, 7, 5),
                CornerRadius = new CornerRadius(8),
                BorderBrush = current == selected ? ResourceBrush("AccentFillColorDefaultBrush") : ResourceBrush("CardStrokeColorDefaultBrush"),
                BorderThickness = new Thickness(current == selected ? 2 : 1)
            };
            ToolTipService.SetToolTip(button, Label(current));
            AutomationProperties.SetName(button, Label(current));
            button.Click += (_, _) => onSelect(current);
            row.Children.Add(button);
        }
        return row;
    }

    public static LightSettings ReadLight(WintrySettings s, Feature feature) =>
        feature == Feature.TopLights ? s.TopLights : s.TaskbarLights;

    public static void ChangeLight(WintryController app, Feature feature, Func<LightSettings, LightSettings> change) =>
        app.Change(s => feature == Feature.TopLights ? s with { TopLights = change(s.TopLights) }
            : s with { TaskbarLights = (TaskbarLightSettings)change(s.TaskbarLights) });

    public static StackPanel Swatches(LightPalette palette)
    {
        var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        foreach (var rgb in LightsScene.Colors(palette))
        {
            swatches.Children.Add(new Border
            {
                Width = 17,
                Height = 17,
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(255, (byte)(rgb.X * 255), (byte)(rgb.Y * 255), (byte)(rgb.Z * 255)))
            });
        }
        AutomationProperties.SetName(swatches, Label(palette));
        return swatches;
    }
}
