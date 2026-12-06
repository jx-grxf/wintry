using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Wintry.Core;
using Wintry.Engine;
using Wintry.Platform;
using Windows.UI;
using Colors = Microsoft.UI.Colors;

namespace Wintry.UI;

internal static class Controls
{
    public static readonly string[] FeatureNames = ["Snow", "Top Lights", "Taskbar Lights", "Pointer", "Fireworks"];

    public static Style? ResourceStyle(string key) =>
        Application.Current.Resources.TryGetValue(key, out var value) ? value as Style : null;

    public static TextBlock Text(string text, double size = 14, bool secondary = false)
    {
        var label = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        if (secondary)
            label.Style = Theme.Style("Secondary");
        return label;
    }

    public static TextBlock Heading(string text, double size = 24, bool bold = false)
    {
        var label = Text(text, size);
        label.FontWeight = bold ? FontWeights.Bold : FontWeights.SemiBold;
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

    /// <summary>A borderless icon button, like the footer buttons in Windows Quick Settings.</summary>
    public static Button IconButton(IconElement icon, string name, Action action)
    {
        var button = new Button
        {
            Content = icon,
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            Background = Theme.Brush(Colors.Transparent),
            BorderBrush = Theme.Brush(Colors.Transparent),
            CornerRadius = new CornerRadius(6)
        };
        ToolTipService.SetToolTip(button, name);
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        return button;
    }

    public static Border Card(UIElement content, double padding = 12, double radius = 8)
    {
        var card = new Border { Child = content, Padding = new Thickness(padding) }.With("Card");
        card.CornerRadius = new CornerRadius(radius);
        return card;
    }

    /// <summary>A rounded square in a feature's tint with a white symbol, as in the macOS sidebar.</summary>
    public static Border Badge(IconElement icon, Color tint, double size = 32, double radius = 8)
    {
        icon.Foreground = Theme.Brush(Colors.White);
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(radius),
            Background = Theme.Brush(tint),
            Child = icon
        };
    }

    public static ToggleSwitch Toggle(string name, bool on, Action<bool> set)
    {
        var toggle = new ToggleSwitch
        {
            IsOn = on,
            OnContent = "",
            OffContent = "",
            MinWidth = 0,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(toggle, name);
        toggle.Toggled += (_, _) => set(toggle.IsOn);
        return toggle;
    }

    /// <summary>
    /// A Windows 11 settings row: optional icon, title and muted description on the left,
    /// the control on the right.
    /// </summary>
    public static Border Row(string title, string? detail, FrameworkElement? control, IconElement? icon = null)
    {
        var grid = new Grid { ColumnSpacing = 16, MinHeight = 36 };
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });

        if (icon is not null)
        {
            icon.Width = 20;
            icon.Height = 20;
            icon.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(icon);
        }

        var copy = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(Text(title, 14));
        if (!string.IsNullOrEmpty(detail))
            copy.Children.Add(Text(detail, 12, secondary: true));
        Grid.SetColumn(copy, 1);
        grid.Children.Add(copy);

        if (control is not null)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            control.HorizontalAlignment = HorizontalAlignment.Right;
            if (control is not ToggleSwitch && AutomationProperties.GetName(control) is null or "")
                AutomationProperties.SetName(control, title);
            Grid.SetColumn(control, 2);
            grid.Children.Add(control);
        }

        var card = new Border { Child = grid, Padding = new Thickness(16, 10, 16, 10), MinHeight = 64 }.With("Card");
        return card;
    }

    public static Border SwitchRow(string title, string? detail, bool on, Action<bool> set, out ToggleSwitch toggle,
        IconElement? icon = null)
    {
        toggle = Toggle(title, on, set);
        return Row(title, detail, toggle, icon);
    }

    public static StackPanel Section(string? title, params UIElement[] rows)
    {
        var section = new StackPanel { Spacing = 4 };
        if (title is not null)
        {
            var header = Heading(title, 14);
            header.Margin = new Thickness(1, 18, 0, 6);
            section.Children.Add(header);
        }
        foreach (var row in rows)
            section.Children.Add(row);
        return section;
    }

    /// <summary>A slider with a right-aligned readout, sized for a settings row.</summary>
    public static FrameworkElement ValueSlider(string name, float value, Action<float> set, double min = 0, double max = 1,
        Func<double, string>? format = null, double width = 220)
    {
        format ??= Percent;
        var readout = Text(format(value), 12, secondary: true);
        readout.TextAlignment = TextAlignment.Right;
        readout.Width = 52;
        readout.TextWrapping = TextWrapping.NoWrap;
        readout.VerticalAlignment = VerticalAlignment.Center;
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            StepFrequency = (max - min) / 100,
            Value = Math.Clamp(value, min, max),
            Width = width,
            IsThumbToolTipEnabled = false,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(slider, name);
        slider.ValueChanged += (_, e) =>
        {
            readout.Text = format(e.NewValue);
            set((float)e.NewValue);
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.Add(slider);
        row.Children.Add(readout);
        return row;
    }

    public static string Percent(double value) => $"{Math.Round(value * 100):0} %";

    public static string Wind(double value) => Math.Abs(value) < 0.02 ? "Calm"
        : value < 0 ? $"← {Math.Round(-value * 100):0} %" : $"{Math.Round(value * 100):0} % →";

    public static ComboBox Select<T>(string name, T selected, Action<T> set, double width = 220) where T : struct, Enum
    {
        var select = new ComboBox { Width = width };
        AutomationProperties.SetName(select, name);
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

    /// <summary>Flurries / Snowfall / Blizzard as one segmented control. No segment is lit for custom values.</summary>
    public static Grid PresetPicker(Func<SnowSettings> current, Action<SnowPreset> apply, double minWidth = 0)
    {
        var grid = new Grid { ColumnSpacing = 4, MinWidth = minWidth };
        var presets = Enum.GetValues<SnowPreset>();
        var buttons = new ToggleButton[presets.Length];
        void Sync()
        {
            var active = current().ActivePreset();
            for (int i = 0; i < presets.Length; i++)
                buttons[i].IsChecked = active == presets[i];
        }
        for (int i = 0; i < presets.Length; i++)
        {
            grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            var preset = presets[i];
            var button = new ToggleButton
            {
                Content = preset.ToString(),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(8, 5, 8, 6)
            };
            button.Click += (_, _) =>
            {
                apply(preset);
                Sync();
            };
            buttons[i] = button;
            Grid.SetColumn(button, i);
            grid.Children.Add(button);
        }
        Sync();
        grid.Tag = (Action)Sync;
        return grid;
    }

    public static Color Rgb(global::System.Numerics.Vector3 rgb) =>
        Color.FromArgb(255, (byte)(Math.Clamp(rgb.X, 0, 1) * 255), (byte)(Math.Clamp(rgb.Y, 0, 1) * 255), (byte)(Math.Clamp(rgb.Z, 0, 1) * 255));

    /// <summary>Colour sets as small bulb swatches; the selected one carries an accent ring.</summary>
    public static StackPanel PalettePicker(LightPalette selected, Action<LightPalette> onSelect)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var rings = new List<(LightPalette Palette, Border Ring)>();
        foreach (var palette in Enum.GetValues<LightPalette>())
        {
            var current = palette;
            var colors = LightsScene.Colors(current);
            var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            foreach (var rgb in colors[..Math.Min(4, colors.Length)])
                dots.Children.Add(new Border
                {
                    Width = 12,
                    Height = 12,
                    CornerRadius = new CornerRadius(6),
                    Background = Theme.Brush(Rgb(rgb)),
                    BorderBrush = Theme.Brush(0, 0, 0, 40),
                    BorderThickness = new Thickness(0.5)
                });
            var button = new Button
            {
                Content = dots,
                Padding = new Thickness(8, 6, 8, 6),
                MinWidth = 0,
                CornerRadius = new CornerRadius(8)
            };
            ToolTipService.SetToolTip(button, Label(current));
            AutomationProperties.SetName(button, Label(current));
            var ring = new Border { Child = button }.With(current == selected ? "RingOn" : "RingOff");
            button.Click += (_, _) =>
            {
                foreach (var (p, r) in rings)
                    r.Style = Theme.Style(p == current ? "RingOn" : "RingOff");
                onSelect(current);
            };
            rings.Add((current, ring));
            row.Children.Add(ring);
        }
        return row;
    }

    public static LightSettings ReadLight(WintrySettings s, Feature feature) =>
        feature == Feature.TopLights ? s.TopLights : s.TaskbarLights;

    public static void ChangeLight(WintryController app, Feature feature, Func<LightSettings, LightSettings> change) =>
        app.Change(s => feature == Feature.TopLights ? s with { TopLights = change(s.TopLights) }
            : s with { TaskbarLights = (TaskbarLightSettings)change(s.TaskbarLights) });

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
}
