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
using static Wintry.UI.Controls;
using Colors = Microsoft.UI.Colors;

namespace Wintry.UI;

internal sealed class SettingsWindow : Window
{
    private enum Pane { General, Snow, TopLights, Taskbar, Pointer, NewYear, Energy, Shortcuts, About }

    private static readonly (Pane Pane, string Name, Func<double, IconElement> Icon, Color Tint)[] Panes =
    [
        (Pane.General, "General", s => Icons.Glyph(Glyphs.Settings, s), Theme.NeutralTint),
        (Pane.Snow, "Snow", Icons.SnowflakeIcon, Theme.SnowTint),
        (Pane.TopLights, "Top Lights", s => Icons.Glyph(Glyphs.Lightbulb, s), Theme.TopLightsTint),
        (Pane.Taskbar, "Taskbar Lights", s => Icons.Glyph(Glyphs.Monitor, s), Theme.TaskbarTint),
        (Pane.Pointer, "Pointer", Icons.SparkleIcon, Theme.PointerTint),
        (Pane.NewYear, "New Year", s => Icons.Glyph(Glyphs.Star, s), Theme.NewYearTint),
        (Pane.Energy, "Energy", s => Icons.Glyph(Glyphs.Energy, s), Theme.EnergyTint),
        (Pane.Shortcuts, "Shortcuts", s => Icons.Glyph(Glyphs.Keyboard, s), Theme.NeutralTint),
        (Pane.About, "About", s => Icons.Glyph(Glyphs.Info, s), Theme.NeutralTint)
    ];

    private static readonly string Version = typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3) ?? "";

    private readonly WintryController app;
    private readonly NavigationView navigation = new()
    {
        PaneDisplayMode = NavigationViewPaneDisplayMode.Left,
        OpenPaneLength = 248,
        IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
        IsSettingsVisible = false,
        IsPaneOpen = true,
        IsPaneToggleButtonVisible = false,
        IsTitleBarAutoPaddingEnabled = false,
        AlwaysShowHeader = false
    };
    private readonly ScrollViewer scroll = new() { HorizontalScrollMode = ScrollMode.Disabled };
    private readonly List<Action> readouts = [];
    private Pane pane = Pane.Snow;

    public SettingsWindow(WintryController app)
    {
        this.app = app;
        Title = "Wintry Settings";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Wintry.ico"));
        SystemBackdrop = new MicaBackdrop();
        Resize(this, 940, 760);

        var root = new Grid();
        root.RowDefinitions.Add(new() { Height = new GridLength(48) });
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });

        var titleBar = new Grid { Padding = new Thickness(16, 0, 0, 0), Background = Theme.Brush(Colors.Transparent) };
        var titleContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        titleContent.Children.Add(Theme.AppIcon(18, 4));
        var titleText = Text("Wintry Settings", 12);
        titleText.VerticalAlignment = VerticalAlignment.Center;
        titleContent.Children.Add(titleText);
        titleBar.Children.Add(titleContent);
        root.Children.Add(titleBar);

        navigation.PaneHeader = PaneHeader();
        foreach (var (_, name, icon, tint) in Panes)
        {
            var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            var badge = Badge(icon(13), tint, 24, 6);
            label.Children.Add(badge);
            var text = Text(name, 14);
            text.VerticalAlignment = VerticalAlignment.Center;
            label.Children.Add(text);
            var item = new NavigationViewItem { Content = label };
            AutomationProperties.SetName(item, name);
            navigation.MenuItems.Add(item);
        }
        navigation.Content = scroll;
        Grid.SetRow(navigation, 1);
        root.Children.Add(navigation);
        Content = root;
        Theme.ExtendTitleBar(this, titleBar, root, tall: true);

        navigation.SelectionChanged += (_, e) =>
        {
            if (e.SelectedItem is NavigationViewItem item)
            {
                pane = Panes[navigation.MenuItems.IndexOf(item)].Pane;
                RenderPane();
                scroll.ChangeView(null, 0, null, true);
            }
        };
        navigation.SelectedItem = navigation.MenuItems[(int)pane];
        app.Sampled += Refresh;
        app.Changed += Refresh;
        Closed += (_, _) =>
        {
            app.Sampled -= Refresh;
            app.Changed -= Refresh;
        };
    }

    private UIElement PaneHeader()
    {
        var header = new Grid { ColumnSpacing = 12, Padding = new Thickness(16, 4, 16, 14) };
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(Heading("Wintry", 15));
        copy.Children.Add(Text($"Version {Version}", 12, secondary: true));
        Grid.SetColumn(copy, 1);
        header.Children.Add(Theme.AppIcon(40));
        header.Children.Add(copy);
        return header;
    }

    private void Refresh()
    {
        foreach (var update in readouts)
            update();
    }

    private void RenderPane()
    {
        readouts.Clear();
        var body = new StackPanel { Spacing = 4, Padding = new Thickness(36, 28, 36, 40), MaxWidth = 1000 };
        var title = Heading(Panes[(int)pane].Name, 28);
        title.Margin = new Thickness(0, 0, 0, 16);
        body.Children.Add(title);
        switch (pane)
        {
            case Pane.General: General(body); break;
            case Pane.Snow: Snow(body); break;
            case Pane.TopLights: Lights(body, Feature.TopLights, "A string of lights hanging along the top of every screen."); break;
            case Pane.Taskbar: Lights(body, Feature.TaskbarLights, "Lights draped along the Windows taskbar on every screen."); break;
            case Pane.Pointer: Pointer(body); break;
            case Pane.NewYear: NewYearPane(body); break;
            case Pane.Energy: Energy(body); break;
            case Pane.Shortcuts: Shortcuts(body); break;
            case Pane.About: About(body); break;
        }
        scroll.Content = body;
        Refresh();
    }

    /// <summary>The feature card on top of a pane: tinted symbol, description, main switch and a live preview.</summary>
    private Border Hero(Feature? preview, string subtitle, Func<bool>? isOn = null, Action<bool>? setOn = null)
    {
        var entry = Panes[(int)pane];
        var stack = new StackPanel { Spacing = 14 };
        var top = new Grid { ColumnSpacing = 14 };
        top.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var badge = Badge(entry.Icon(20), entry.Tint, 40, 10);
        badge.VerticalAlignment = VerticalAlignment.Center;
        var copy = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(Heading(entry.Name, 16));
        copy.Children.Add(Text(subtitle, 13, secondary: true));
        Grid.SetColumn(copy, 1);
        top.Children.Add(badge);
        top.Children.Add(copy);
        if (isOn is not null && setOn is not null)
        {
            var toggle = Toggle(entry.Name, isOn(), next =>
            {
                if (next != isOn())
                    setOn(next);
            });
            readouts.Add(() => { if (toggle.IsOn != isOn()) toggle.IsOn = isOn(); });
            Grid.SetColumn(toggle, 2);
            top.Children.Add(toggle);
        }
        stack.Children.Add(top);
        if (preview is { } feature)
            stack.Children.Add(new Border
            {
                Child = new ScenePreviewControl(app.Gpu, feature, () => app.Settings, 168),
                CornerRadius = new CornerRadius(8)
            });
        return Card(stack, padding: 16);
    }

    private FrameworkElement UpdateRows()
    {
        var status = Text("", 12, secondary: true);
        var check = Button("Check now", async () => await app.CheckUpdates());
        var install = Button("Install and restart", async () => await app.InstallUpdate(), accent: true);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(install);
        buttons.Children.Add(check);
        var versionRow = Row($"Version {Version}", null, buttons, Icons.Glyph(Glyphs.Refresh));
        if (versionRow.Child is Grid { Children: [_, StackPanel copy, ..] })
            copy.Children.Add(status);
        readouts.Add(() =>
        {
            status.Text = app.Updater.Status;
            status.Visibility = string.IsNullOrEmpty(app.Updater.Status) ? Visibility.Collapsed : Visibility.Visible;
            install.Visibility = app.Updater.CanInstall ? Visibility.Visible : Visibility.Collapsed;
        });
        return Section("Updates",
            SwitchRow("Check for updates automatically", "Updates come from GitHub Releases and ask before restarting.",
                app.Settings.CheckForUpdates, v => app.Change(s => s with { CheckForUpdates = v }), out _,
                Icons.Glyph(Glyphs.Globe)),
            versionRow);
    }

    private void General(StackPanel body)
    {
        var startupError = Text("", 12);
        startupError.Style = Theme.Style("Critical");
        startupError.Visibility = Visibility.Collapsed;
        var startup = SwitchRow("Start with Windows", "Wintry starts quietly in the system tray when you sign in.",
            StartupManager.Enabled, enabled =>
            {
                try
                {
                    StartupManager.SetEnabled(enabled);
                    startupError.Visibility = Visibility.Collapsed;
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or global::System.Security.SecurityException)
                {
                    global::System.Diagnostics.Trace.TraceError(ex.ToString());
                    startupError.Text = "Windows couldn’t change this startup setting.";
                    startupError.Visibility = Visibility.Visible;
                }
            }, out _, Icons.Glyph(Glyphs.Power));
        body.Children.Add(Section(null, startup, startupError));

        body.Children.Add(Section("Display",
            SwitchRow("Show in full-screen apps", "Off keeps videos, games and presentations clear.",
                app.Settings.ShowInFullScreenApps, v => app.Change(s => s with { ShowInFullScreenApps = v }), out _,
                Icons.Glyph(Glyphs.FullScreen))));

        body.Children.Add(UpdateRows());

        var reset = Button("Reset…", async () =>
        {
            var dialog = new ContentDialog
            {
                XamlRoot = navigation.XamlRoot,
                Title = "Reset all Wintry settings?",
                Content = "Snow, lights, pointer, shortcuts and energy settings go back to their defaults.",
                PrimaryButtonText = "Reset",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                app.Change(s => new WintrySettings { WelcomeSeen = s.WelcomeSeen });
                RenderPane();
            }
        });
        body.Children.Add(Section("Help",
            Row("Welcome tour", "The short introduction from the first launch.", Button("Show", app.ShowWelcome),
                Icons.Glyph(Glyphs.Info)),
            Row("Reset all settings", "Everything goes back to how Wintry started.", reset, Icons.Glyph(Glyphs.Reset))));
    }

    private void Snow(StackPanel body)
    {
        var snow = app.Settings.Snow;
        body.Children.Add(Hero(Feature.Snow, "Flakes fall across every screen and settle where they land.",
            () => app.Settings.Snow.Enabled, v => Set(s => s with { Enabled = v })));

        var presets = PresetPicker(() => app.Settings.Snow, preset =>
        {
            Set(s => s.Apply(preset));
            RenderPane();
        }, 300);
        if (presets.Tag is Action syncPresets)
            readouts.Add(syncPresets);
        body.Children.Add(Section("Flakes",
            Row("Preset", "Custom when you move a slider yourself.", presets),
            Row("Amount", null, ValueSlider("Amount", snow.Amount, v => Set(s => s with { Amount = v }))),
            Row("Flake size", null, ValueSlider("Flake size", snow.FlakeSize, v => Set(s => s with { FlakeSize = v }))),
            Row("Fall speed", null, ValueSlider("Fall speed", snow.FallSpeed, v => Set(s => s with { FallSpeed = v }))),
            Row("Wind", null, ValueSlider("Wind", snow.Wind, v => Set(s => s with { Wind = v }), -1, 1, Wind))));

        var settle = SwitchRow("Settle on windows", SettleDetail(snow.Placement), snow.SettleOnWindows,
            v => Set(s => s with { SettleOnWindows = v }), out var settleToggle);
        settleToggle.IsEnabled = snow.Placement != OverlayPlacement.Desktop;
        body.Children.Add(Section("Settling",
            settle,
            SwitchRow("Snow along the top", "A ragged layer of snow with icicles along the top of each screen.", snow.CapTopEdge,
                v => Set(s => s with { CapTopEdge = v }), out _),
            SwitchRow("Settle at the bottom of the screen", "Sweep it away with the pointer.", snow.SettleAtBottom,
                v => Set(s => s with { SettleAtBottom = v }), out _),
            Row("Pointer pushes snow", null, ValueSlider("Pointer pushes snow", snow.RepelStrength,
                v => Set(s => s with { RepelStrength = v })))));

        body.Children.Add(Section("Placement",
            Row("Show snow", "Tip: shake the pointer left and right to whip up a flurry.", Select("Show snow", snow.Placement, v =>
            {
                Set(s => s with { Placement = v });
                settleToggle.IsEnabled = v != OverlayPlacement.Desktop;
                if (settle.Child is Grid { Children: [StackPanel { Children: [_, TextBlock detail] }, ..] })
                    detail.Text = SettleDetail(v);
            }, 260), Icons.Glyph(Glyphs.Layers))));

        void Set(Func<SnowSettings, SnowSettings> change) => app.Change(s => s with { Snow = change(s.Snow) });
    }

    private static string SettleDetail(OverlayPlacement placement) => placement == OverlayPlacement.Desktop
        ? "Not available while snow stays on the desktop behind windows."
        : "Snow piles up on top of windows and slides off when you move them.";

    private void Lights(StackPanel body, Feature feature, string subtitle)
    {
        var light = ReadLight(app.Settings, feature);
        body.Children.Add(Hero(feature, subtitle, () => app.Enabled(feature), v => Set(l => l with { Enabled = v })));

        body.Children.Add(Section("Bulbs",
            Row("Style", null, Select("Bulb style", light.Style, v => Set(l => l with { Style = v })), Icons.Glyph(Glyphs.Lightbulb)),
            Row("Colours", null, PalettePicker(light.Palette, v => Set(l => l with { Palette = v })), Icons.Glyph(Glyphs.Palette)),
            Row("Opacity", null, ValueSlider("Opacity", light.Opacity, v => Set(l => l with { Opacity = v }), 0.2, 1),
                Icons.Glyph(Glyphs.Brightness))));

        var speed = ValueSlider("Pattern speed", light.PatternSpeed, v => Set(l => l with { PatternSpeed = v }));
        var speedRow = Row("Pattern speed", null, speed, Icons.Glyph(Glyphs.Speed));
        SetEnabledRecursive(speed, light.Pattern != LightPattern.Steady);
        body.Children.Add(Section("Details",
            Row("Pattern", null, Select("Pattern", light.Pattern, v =>
            {
                Set(l => l with { Pattern = v });
                SetEnabledRecursive(speed, v != LightPattern.Steady);
            }), Icons.Glyph(Glyphs.Personalize)),
            speedRow,
            Row("Bulb size", null, ValueSlider("Bulb size", light.BulbSize, v => Set(l => l with { BulbSize = v }))),
            Row("Spacing", null, ValueSlider("Spacing", light.Spacing, v => Set(l => l with { Spacing = v })))));

        body.Children.Add(Section("Cable",
            Row("Colour", null, Select("Cable colour", light.CableColor, v => Set(l => l with { CableColor = v }))),
            Row("Thickness", null, ValueSlider("Cable thickness", light.CableThickness, v => Set(l => l with { CableThickness = v }))),
            Row("Swag width", null, ValueSlider("Swag width", light.SwagWidth, v => Set(l => l with { SwagWidth = v }))),
            Row("Swag depth", null, ValueSlider("Swag depth", light.SwagDepth, v => Set(l => l with { SwagDepth = v })))));

        body.Children.Add(Section("Behaviour",
            Row("When the pointer comes close", null, Select("Pointer reaction", light.MouseReaction,
                v => Set(l => l with { MouseReaction = v }))),
            Row("Show lights", null, Select("Show lights", light.Placement, v => Set(l => l with { Placement = v }), 260),
                Icons.Glyph(Glyphs.Layers))));

        void Set(Func<LightSettings, LightSettings> change) => ChangeLight(app, feature, change);
    }

    private void Pointer(StackPanel body)
    {
        var pointer = app.Settings.Pointer;
        body.Children.Add(Hero(Feature.Pointer, "A trail that follows the pointer while it moves.",
            () => app.Settings.Pointer.Enabled, v => Set(p => p with { Enabled = v })));
        body.Children.Add(Section("Effect",
            Row("Style", null, Select("Effect", pointer.Effect, v => Set(p => p with { Effect = v }))),
            Row("Intensity", null, ValueSlider("Intensity", pointer.Intensity, v => Set(p => p with { Intensity = v })))));
        body.Children.Add(Note("Runs only while the pointer moves and stops drawing when it rests."));

        void Set(Func<PointerSettings, PointerSettings> change) => app.Change(s => s with { Pointer = change(s.Pointer) });
    }

    private void NewYearPane(StackPanel body)
    {
        var config = app.Settings.NewYear;
        body.Children.Add(Hero(Feature.Fireworks, "Fireworks over every screen when the year turns."));

        float[] lengths = [30, 60, 120, 300];
        var length = new ComboBox { Width = 220, ItemsSource = new[] { "30 seconds", "1 minute", "2 minutes", "5 minutes" } };
        AutomationProperties.SetName(length, "Midnight show length");
        length.SelectedIndex = Math.Max(0, Array.IndexOf(lengths, config.ShowLength));
        length.SelectionChanged += (_, _) =>
        {
            if (length.SelectedIndex >= 0)
                Set(s => s with { ShowLength = lengths[length.SelectedIndex] });
        };
        var tryIt = Button("Launch", () => app.Toggle(Feature.Fireworks, 15));
        readouts.Add(() => tryIt.Content = app.FireworksRunning ? "Stop" : "Launch");

        body.Children.Add(Section("Show",
            SwitchRow("Fireworks at midnight", "Starts on its own when the clock turns to January 1.", config.FireworksAtMidnight,
                v => Set(s => s with { FireworksAtMidnight = v }), out _, Icons.Glyph(Glyphs.Calendar)),
            SwitchRow("Countdown on New Year’s Eve", "The tray panel counts down the last hours.", config.ShowCountdown,
                v => Set(s => s with { ShowCountdown = v }), out _, Icons.Glyph(Glyphs.Clock)),
            Row("Rockets", null, ValueSlider("Rockets", config.Intensity, v => Set(s => s with { Intensity = v }))),
            Row("Midnight show length", null, length),
            Row("Try it now", "A 15-second preview over every screen.", tryIt, Icons.Glyph(Glyphs.Star))));
        body.Children.Add(Note("The pointer has a fireworks effect too, under Pointer."));

        void Set(Func<NewYearSettings, NewYearSettings> change) => app.Change(s => s with { NewYear = change(s.NewYear) });
    }

    private void Energy(StackPanel body)
    {
        body.Children.Add(Hero(null, "What Wintry uses right now, and how to make it use less."));
        var reading = Text("", 14);
        reading.FontWeight = FontWeights.SemiBold;
        readouts.Add(() => reading.Text = string.IsNullOrEmpty(app.Reading) ? "Measuring…" : app.Reading);
        body.Children.Add(Section("Right now",
            Row("Frame rate · CPU · memory", "Measured for Wintry alone.", reading, Icons.Glyph(Glyphs.Speed))));
        body.Children.Add(Section("Saving",
            Row("Frame rate", "The most frames per second Wintry draws.", Select("Frame rate", app.Settings.FrameRate,
                v => app.Change(s => s with { FrameRate = v }))),
            Row("Save power", "Halves the snow and caps the frame rate at 30 Hz.", Select("Save power", app.Settings.PowerSaving,
                v => app.Change(s => s with { PowerSaving = v })), Icons.Glyph(Glyphs.Energy)),
            SwitchRow("Lighter snow on high-DPI screens", "Draws snow at half resolution. Hard to tell apart, easier on the GPU.",
                app.Settings.HalfResolutionSnow, v => app.Change(s => s with { HalfResolutionSnow = v }), out _)));
        body.Children.Add(Note("Overlays with nothing to draw release their graphics memory automatically."));
    }

    private void Shortcuts(StackPanel body)
    {
        body.Children.Add(Hero(null, "Work from anywhere, even when Wintry is in the background."));
        var error = Text("", 13);
        error.Style = Theme.Style("Critical");
        var rows = new List<UIElement>
        {
            ShortcutRow("Snow on or off", app.Settings.Hotkeys.Snow, (s, v) => s with { Snow = v }),
            ShortcutRow("Lights on or off", app.Settings.Hotkeys.Lights, (s, v) => s with { Lights = v }),
            ShortcutRow("Pause or resume", app.Settings.Hotkeys.Pause, (s, v) => s with { Pause = v }),
            ShortcutRow("Fireworks", app.Settings.Hotkeys.Fireworks, (s, v) => s with { Fireworks = v }),
            Row("Restore the default shortcuts", "Ctrl + Alt + Win with S, L, P and F.", Button("Reset", () =>
            {
                app.Change(s => s with { Hotkeys = new HotkeySettings() });
                RenderPane();
            }), Icons.Glyph(Glyphs.Reset))
        };
        body.Children.Add(Section("Shortcuts", [.. rows]));
        body.Children.Add(error);
        readouts.Add(() => error.Text = app.HotkeyError ?? "");

        Border ShortcutRow(string name, Hotkey current, Func<HotkeySettings, Hotkey, HotkeySettings> change)
        {
            const string keys = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            var caps = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 4, 0, 0) };
            void ShowCaps(Hotkey hotkey)
            {
                caps.Children.Clear();
                foreach (var part in hotkey.Format().Split(" + "))
                    caps.Children.Add(new Border { Child = Text(part, 12) }.With("KeyCap"));
            }
            ShowCaps(current);

            var editor = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            var flags = new List<(ToggleButton Button, HotkeyModifiers Flag)>();
            foreach (var (label, flag) in new[] { ("Ctrl", HotkeyModifiers.Control), ("Alt", HotkeyModifiers.Alt),
                         ("Shift", HotkeyModifiers.Shift), ("Win", HotkeyModifiers.Windows) })
            {
                var toggle = new ToggleButton
                {
                    Content = label,
                    IsChecked = current.Modifiers.HasFlag(flag),
                    MinWidth = 0,
                    Padding = new Thickness(9, 4, 9, 5)
                };
                AutomationProperties.SetName(toggle, $"{name}: {label}");
                editor.Children.Add(toggle);
                flags.Add((toggle, flag));
            }
            var key = new ComboBox { Width = 76, Margin = new Thickness(4, 0, 0, 0) };
            AutomationProperties.SetName(key, $"{name}: key");
            key.Items.Add("Off");
            foreach (char letter in keys)
                key.Items.Add(letter.ToString());
            key.SelectedIndex = current.Key == 0 ? 0 : Math.Max(0, keys.IndexOf((char)current.Key) + 1);
            editor.Children.Add(key);

            void Apply()
            {
                var modifiers = flags.Aggregate(HotkeyModifiers.None,
                    (all, entry) => entry.Button.IsChecked == true ? all | entry.Flag : all);
                if (key.SelectedIndex > 0 && modifiers == HotkeyModifiers.None)
                {
                    error.Text = $"{name} needs at least one of Ctrl, Alt, Shift or Win.";
                    return;
                }
                uint code = key.SelectedIndex > 0 ? keys[key.SelectedIndex - 1] : 0u;
                var next = new Hotkey(code, modifiers);
                app.Change(s => s with { Hotkeys = change(s.Hotkeys, next) });
                ShowCaps(next);
                error.Text = app.HotkeyError ?? "";
            }
            foreach (var (button, _) in flags)
                button.Click += (_, _) => Apply();
            key.SelectionChanged += (_, _) => Apply();

            var row = Row(name, null, editor, Icons.Glyph(Glyphs.Keyboard));
            if (row.Child is Grid { Children: [_, StackPanel copy, ..] })
                copy.Children.Add(caps);
            return row;
        }
    }

    private void About(StackPanel body)
    {
        var hero = new Grid { ColumnSpacing = 18 };
        hero.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        hero.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        var copy = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(Heading("Wintry", 26, bold: true));
        copy.Children.Add(Text($"Version {Version}", 13, secondary: true));
        var tagline = Text("Snow, string lights and fireworks for the Windows desktop, drawn on the GPU at your display’s refresh rate.", 13);
        tagline.Margin = new Thickness(0, 6, 0, 0);
        copy.Children.Add(tagline);
        Grid.SetColumn(copy, 1);
        hero.Children.Add(Theme.AppIcon(80));
        hero.Children.Add(copy);
        body.Children.Add(Card(hero, padding: 20));

        var author = Row("Made in Austria by Johannes Grof", "@jx-grxf on GitHub",
            new HyperlinkButton { Content = "Profile", NavigateUri = new("https://github.com/jx-grxf") },
            null);
        if (author.Child is Grid authorGrid)
        {
            var photo = Theme.RoundImage("author.png", 32);
            photo.VerticalAlignment = VerticalAlignment.Center;
            authorGrid.Children.Add(photo);
        }
        body.Children.Add(Section("Project",
            author,
            Row("Source code", "github.com/jx-grxf/wintry",
                new HyperlinkButton { Content = "Open on GitHub", NavigateUri = new("https://github.com/jx-grxf/wintry") },
                Icons.Glyph(Glyphs.Globe)),
            Row("Licence", "Free and open source under the MIT License.",
                new HyperlinkButton { Content = "Read", NavigateUri = new("https://github.com/jx-grxf/wintry/blob/main/LICENSE") },
                Icons.Glyph(Glyphs.Info))));
        body.Children.Add(UpdateRows());
    }

    private static TextBlock Note(string text)
    {
        var note = Text(text, 12, secondary: true);
        note.Margin = new Thickness(2, 8, 0, 0);
        return note;
    }
}
