using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Wintry.Core;
using Wintry.Engine;
using Wintry.Platform;
using static Wintry.UI.Controls;

namespace Wintry.UI;

internal sealed class SettingsWindow : Window
{
    private static readonly (string Name, string Glyph)[] Panes =
    [
        ("General", "\uE713"),
        ("Snow", "\uE9C9"),
        ("Top of Screen", "\uE781"),
        ("Taskbar", "\uE7F4"),
        ("Pointer", "\uE8B0"),
        ("New Year", "\uE734"),
        ("Energy", "\uE945"),
        ("Shortcuts", "\uE765"),
        ("About", "\uE946")
    ];

    private readonly WintryController app;
    private readonly NavigationView navigation = new()
    {
        PaneDisplayMode = NavigationViewPaneDisplayMode.Left,
        OpenPaneLength = 200,
        IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
        IsSettingsVisible = false,
        IsPaneOpen = true,
        IsPaneToggleButtonVisible = false,
        AlwaysShowHeader = false
    };
    private readonly ScrollViewer scroll = new() { HorizontalScrollMode = ScrollMode.Disabled };
    private Action? updateReadouts;
    private readonly List<Action> syncSwitches = [];
    private int pane = 1; // Open on Snow like macOS

    public SettingsWindow(WintryController app)
    {
        this.app = app;
        Title = "Wintry Settings";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Wintry.ico"));
        SystemBackdrop = new MicaBackdrop();
        Resize(this, 890, 740);
        foreach (var (name, glyph) in Panes)
            navigation.MenuItems.Add(new NavigationViewItem
            {
                Content = name,
                Icon = new FontIcon { Glyph = glyph }
            });
        navigation.Content = scroll;
        Content = navigation;
        navigation.SelectionChanged += (_, e) =>
        {
            if (e.SelectedItem is NavigationViewItem item)
            {
                pane = navigation.MenuItems.IndexOf(item);
                RenderPane();
                scroll.ChangeView(null, 0, null);
            }
        };
        navigation.SelectedItem = navigation.MenuItems[pane];
        app.Sampled += Refresh;
        app.Changed += Sync;
        Closed += (_, _) =>
        {
            app.Sampled -= Refresh;
            app.Changed -= Sync;
        };
    }

    private void Refresh() => updateReadouts?.Invoke();

    private void Sync()
    {
        foreach (var update in syncSwitches)
            update();
        Refresh();
    }

    private ToggleSwitch BoundSwitch(string title, Func<bool> enabled, Action<bool> set)
    {
        var control = Switch(title, enabled(), next =>
        {
            if (next != enabled())
                set(next);
        });
        syncSwitches.Add(() => control.IsOn = enabled());
        return control;
    }

    private void RenderPane()
    {
        updateReadouts = null;
        syncSwitches.Clear();
        var body = new StackPanel { Spacing = 16, Padding = new Thickness(28, 24, 28, 28), MaxWidth = 720 };
        body.Children.Add(Heading(Panes[pane].Name, 28));
        switch (pane)
        {
            case 0: General(body); break;
            case 1: Snow(body); break;
            case 2: Lights(body, Feature.TopLights, "A string of lights hanging along the top of every display."); break;
            case 3: Lights(body, Feature.TaskbarLights, "Lights along the Windows taskbar on every screen, with no extra permissions needed."); break;
            case 4: Pointer(body); break;
            case 5: NewYearPane(body); break;
            case 6: Energy(body); break;
            case 7: Shortcuts(body); break;
            case 8: About(body); break;
        }
        scroll.Content = body;
        Refresh();
    }

    private void General(StackPanel body)
    {
        body.Children.Add(Text("Startup, full-screen apps, updates and defaults.", 14, secondary: true));

        var startupStatus = Text("", 12, secondary: true);
        var startupCard = new StackPanel { Spacing = 8 };
        startupCard.Children.Add(SwitchRow(
            "Start with Windows",
            "Wintry launches quietly in the system tray when you sign in.",
            StartupManager.Enabled,
            enabled =>
            {
                try { StartupManager.SetEnabled(enabled); startupStatus.Text = ""; }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or global::System.Security.SecurityException)
                {
                    global::System.Diagnostics.Trace.TraceError(ex.ToString());
                    startupStatus.Text = "Windows couldn’t change this startup setting.";
                }
            },
            out _));
        startupCard.Children.Add(startupStatus);
        body.Children.Add(Card(startupCard));

        body.Children.Add(Card(SwitchRow(
            "Show in full-screen apps",
            "Off hides overlays on full-screen videos and pauses everything during Direct3D games.",
            app.Settings.ShowInFullScreenApps,
            v => app.Change(s => s with { ShowInFullScreenApps = v }),
            out _)));

        var updatesPanel = new StackPanel { Spacing = 10 };
        updatesPanel.Children.Add(SwitchRow(
            "Check for updates automatically",
            "Updates come from GitHub Releases and ask before restarting.",
            app.Settings.CheckForUpdates,
            v => app.Change(s => s with { CheckForUpdates = v }),
            out _));
        var updateButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        updateButtons.Children.Add(Button("Check Now", async () => await app.CheckUpdates()));
        var install = Button("Install and restart", async () => await app.InstallUpdate(), accent: true);
        updateButtons.Children.Add(install);
        updatesPanel.Children.Add(updateButtons);
        var updateText = Text("", 12, secondary: true);
        updatesPanel.Children.Add(updateText);
        body.Children.Add(Card(updatesPanel));
        updateReadouts = () =>
        {
            updateText.Text = app.Updater.Status;
            install.Visibility = app.Updater.CanInstall ? Visibility.Visible : Visibility.Collapsed;
        };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(Button("Show Welcome Tour", app.ShowWelcome));
        actions.Children.Add(Button("Reset All Settings…", async () =>
        {
            var dialog = new ContentDialog
            {
                XamlRoot = navigation.XamlRoot,
                Title = "Reset all Wintry settings?",
                Content = "Snow, lights, pointer, shortcuts and energy settings will return to their defaults.",
                PrimaryButtonText = "Reset",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                app.Change(s => new WintrySettings { WelcomeSeen = s.WelcomeSeen });
                RenderPane();
            }
        }));
        body.Children.Add(actions);
    }

    private void Preview(StackPanel body, Feature feature) =>
        body.Children.Add(Card(new ScenePreviewControl(app.Gpu, feature, () => app.Settings), padding: 0, radius: 12));

    private void Snow(StackPanel body)
    {
        body.Children.Add(Text("Flakes fall across every screen and settle on top of windows.", 14, secondary: true));
        Preview(body, Feature.Snow);
        var snow = app.Settings.Snow;
        body.Children.Add(BoundSwitch("Snow", () => app.Settings.Snow.Enabled, v => Set(l => l with { Enabled = v })));

        var activePreset = snow.ActivePreset();
        var presets = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var preset in Enum.GetValues<SnowPreset>())
            presets.Children.Add(Button(preset.ToString(), () =>
            {
                Set(s => s.Apply(preset));
                RenderPane();
            }, accent: activePreset == preset));
        body.Children.Add(presets);

        body.Children.Add(Slider("Amount", snow.Amount, v => Set(s => s with { Amount = v })));
        body.Children.Add(Slider("Wind", snow.Wind, v => Set(s => s with { Wind = v }), -1, 1));
        var settleWindows = Switch("Settle on windows", snow.SettleOnWindows, v => Set(s => s with { SettleOnWindows = v }));
        settleWindows.IsEnabled = snow.Placement != OverlayPlacement.Desktop;
        body.Children.Add(settleWindows);

        body.Children.Add(More(
            Slider("Flake size", snow.FlakeSize, v => Set(s => s with { FlakeSize = v })),
            Slider("Fall speed", snow.FallSpeed, v => Set(s => s with { FallSpeed = v })),
            Switch("Snow and icicles along the top", snow.CapTopEdge, v => Set(s => s with { CapTopEdge = v })),
            Switch("Settle at the bottom of the screen", snow.SettleAtBottom, v => Set(s => s with { SettleAtBottom = v })),
            Slider("Pointer pushes snow", snow.RepelStrength, v => Set(s => s with { RepelStrength = v })),
            Select("Placement", snow.Placement, v =>
            {
                Set(s => s with { Placement = v });
                settleWindows.IsEnabled = v != OverlayPlacement.Desktop;
            }),
            Text("Tip: Shake the pointer left and right to whip up a flurry.", 12, secondary: true)));

        void Set(Func<SnowSettings, SnowSettings> change) => app.Change(s => s with { Snow = change(s.Snow) });
    }

    private void Lights(StackPanel body, Feature feature, string subtitle)
    {
        body.Children.Add(Text(subtitle, 14, secondary: true));
        Preview(body, feature);
        var light = ReadLight(app.Settings, feature);
        body.Children.Add(BoundSwitch(FeatureNames[(int)feature], () => app.Enabled(feature), v => Set(l => l with { Enabled = v })));
        body.Children.Add(Select("Style", light.Style, v => Set(l => l with { Style = v })));

        var paletteHost = new Border();
        void RebuildPalette(LightPalette current) =>
            paletteHost.Child = PalettePicker(current, v => { Set(l => l with { Palette = v }); RebuildPalette(v); });
        RebuildPalette(light.Palette);
        var paletteBlock = new StackPanel { Spacing = 6 };
        paletteBlock.Children.Add(Text("Colours", 14));
        paletteBlock.Children.Add(paletteHost);
        body.Children.Add(paletteBlock);

        var speedSlider = Slider("Pattern speed", light.PatternSpeed, v => Set(l => l with { PatternSpeed = v }));
        speedSlider.IsEnabled = light.Pattern != LightPattern.Steady;
        body.Children.Add(Select("Pattern", light.Pattern, v =>
        {
            Set(l => l with { Pattern = v });
            speedSlider.IsEnabled = v != LightPattern.Steady;
        }));
        body.Children.Add(Slider("Opacity", light.Opacity, v => Set(l => l with { Opacity = v }), 0.2, 1));
        body.Children.Add(More(
            speedSlider,
            Slider("Bulb size", light.BulbSize, v => Set(l => l with { BulbSize = v })),
            Slider("Spacing", light.Spacing, v => Set(l => l with { Spacing = v })),
            Slider("Swag width", light.SwagWidth, v => Set(l => l with { SwagWidth = v })),
            Slider("Swag depth", light.SwagDepth, v => Set(l => l with { SwagDepth = v })),
            Slider("Cable thickness", light.CableThickness, v => Set(l => l with { CableThickness = v })),
            Select("Cable colour", light.CableColor, v => Set(l => l with { CableColor = v })),
            Select("Pointer reaction", light.MouseReaction, v => Set(l => l with { MouseReaction = v })),
            Select("Placement", light.Placement, v => Set(l => l with { Placement = v }))));

        void Set(Func<LightSettings, LightSettings> change) => ChangeLight(app, feature, change);
    }

    private void Pointer(StackPanel body)
    {
        body.Children.Add(Text("Festive particles that follow your pointer while it moves.", 14, secondary: true));
        Preview(body, Feature.Pointer);
        body.Children.Add(BoundSwitch("Pointer effect", () => app.Settings.Pointer.Enabled,
            v => app.Change(s => s with { Pointer = s.Pointer with { Enabled = v } })));
        body.Children.Add(BuildQuick(app, Feature.Pointer));
    }

    private void NewYearPane(StackPanel body)
    {
        body.Children.Add(Text("Fireworks over every screen at midnight on New Year’s Eve.", 14, secondary: true));
        Preview(body, Feature.Fireworks);
        var config = app.Settings.NewYear;
        body.Children.Add(Switch("Fireworks at midnight", config.FireworksAtMidnight, v => Set(s => s with { FireworksAtMidnight = v })));
        body.Children.Add(Switch("Show the New Year’s Eve countdown", config.ShowCountdown, v => Set(s => s with { ShowCountdown = v })));
        body.Children.Add(Slider("Intensity", config.Intensity, v => Set(s => s with { Intensity = v })));
        float[] lengths = [30, 60, 120, 300];
        var length = new ComboBox { Header = "Midnight show length", ItemsSource = new[] { "30 seconds", "1 minute", "2 minutes", "5 minutes" } };
        length.SelectedIndex = Math.Max(0, Array.IndexOf(lengths, config.ShowLength));
        length.SelectionChanged += (_, _) =>
        {
            if (length.SelectedIndex >= 0)
                Set(s => s with { ShowLength = lengths[length.SelectedIndex] });
        };
        body.Children.Add(length);
        var button = Button("Try fireworks for 15 seconds", () => app.Toggle(Feature.Fireworks, 15), accent: true);
        body.Children.Add(button);
        updateReadouts = () => button.Content = app.FireworksRunning ? "Stop fireworks" : "Try fireworks for 15 seconds";

        void Set(Func<NewYearSettings, NewYearSettings> change) => app.Change(s => s with { NewYear = change(s.NewYear) });
    }

    private void Energy(StackPanel body)
    {
        body.Children.Add(Text("Live performance and power-saving options.", 14, secondary: true));
        var readout = Heading("", 18);
        body.Children.Add(Card(readout));
        updateReadouts = () => readout.Text = string.IsNullOrEmpty(app.Reading) ? "Measuring…" : app.Reading;
        body.Children.Add(Select("Frame rate", app.Settings.FrameRate, v => app.Change(s => s with { FrameRate = v })));
        body.Children.Add(Select("Power saving", app.Settings.PowerSaving, v => app.Change(s => s with { PowerSaving = v })));
        body.Children.Add(Switch("Reduce snow resolution on high-DPI displays", app.Settings.HalfResolutionSnow,
            v => app.Change(s => s with { HalfResolutionSnow = v })));
        body.Children.Add(Text("Power saving halves the snow and caps rendering at 30 Hz. Overlays with nothing to draw release their GPU buffers automatically.", 12, secondary: true));
    }

    private void Shortcuts(StackPanel body)
    {
        var error = Text("", 13);
        body.Children.Add(Text("Global keyboard shortcuts work from any app. Choose a letter or number and at least one modifier.", 14, secondary: true));
        Add("Snow", app.Settings.Hotkeys.Snow, (s, v) => s with { Snow = v });
        Add("Lights", app.Settings.Hotkeys.Lights, (s, v) => s with { Lights = v });
        Add("Pause", app.Settings.Hotkeys.Pause, (s, v) => s with { Pause = v });
        Add("Fireworks", app.Settings.Hotkeys.Fireworks, (s, v) => s with { Fireworks = v });
        body.Children.Add(Button("Reset shortcuts to defaults", () =>
        {
            app.Change(s => s with { Hotkeys = new HotkeySettings() });
            RenderPane();
        }));
        body.Children.Add(error);
        updateReadouts = () => error.Text = app.HotkeyError ?? "";

        void Add(string name, Hotkey current, Func<HotkeySettings, Hotkey, HotkeySettings> change)
        {
            var options = new StackPanel { Spacing = 8 };
            var topRow = new Grid();
            topRow.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            var heading = Heading(name, 15);
            var badge = Text(current.Format(), 12, secondary: true);
            badge.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(heading, 0);
            Grid.SetColumn(badge, 1);
            topRow.Children.Add(heading);
            topRow.Children.Add(badge);

            var key = new ComboBox { Header = "Key", MinWidth = 110 };
            key.Items.Add("Off");
            foreach (char letter in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789")
                key.Items.Add(letter.ToString());
            key.SelectedIndex = current.Key == 0 ? 0 : Math.Max(0, "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".IndexOf((char)current.Key) + 1);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            var modifiers = new List<(CheckBox Box, HotkeyModifiers Flag)>();
            foreach (var (label, flag) in new[] { ("Ctrl", HotkeyModifiers.Control), ("Alt", HotkeyModifiers.Alt),
                         ("Shift", HotkeyModifiers.Shift), ("Win", HotkeyModifiers.Windows) })
            {
                var box = new CheckBox { Content = label, IsChecked = current.Modifiers.HasFlag(flag), MinWidth = 0 };
                row.Children.Add(box);
                modifiers.Add((box, flag));
            }
            options.Children.Add(topRow);
            options.Children.Add(key);
            options.Children.Add(row);
            options.Children.Add(Button("Save shortcut", () =>
            {
                var selected = modifiers.Aggregate(HotkeyModifiers.None,
                    (flags, entry) => entry.Box.IsChecked == true ? flags | entry.Flag : flags);
                if (key.SelectedIndex > 0 && selected == HotkeyModifiers.None)
                {
                    error.Text = "Select at least one modifier.";
                    return;
                }
                uint code = key.SelectedIndex > 0 ? (uint)((string)key.SelectedItem)[0] : 0;
                var nextKey = new Hotkey(code, selected);
                app.Change(s => s with { Hotkeys = change(s.Hotkeys, nextKey) });
                badge.Text = nextKey.Format();
                Refresh();
            }));
            body.Children.Add(Card(options));
        }
    }

    private void About(StackPanel body)
    {
        var hero = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        hero.Children.Add(new Image
        {
            Source = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.png"))),
            Width = 76,
            Height = 76
        });
        var heroCopy = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        heroCopy.Children.Add(Heading($"Wintry {typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3)}", 22));
        heroCopy.Children.Add(Text("Snow, string lights and fireworks for the Windows 11 desktop.", 14, secondary: true));
        heroCopy.Children.Add(Text("Free, open source (MIT). Made in Austria.", 12, secondary: true));
        hero.Children.Add(heroCopy);
        body.Children.Add(hero);

        var author = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        author.Children.Add(new Image
        {
            Width = 32,
            Height = 32,
            Source = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "author.png")))
        });
        author.Children.Add(new HyperlinkButton { Content = "Johannes Grof", NavigateUri = new("https://github.com/jx-grxf") });
        author.Children.Add(new HyperlinkButton { Content = "GitHub Repository", NavigateUri = new("https://github.com/jx-grxf/wintry") });
        body.Children.Add(Card(author));

        var updatesCard = new StackPanel { Spacing = 10 };
        updatesCard.Children.Add(Switch("Automatically check for updates", app.Settings.CheckForUpdates,
            v => app.Change(s => s with { CheckForUpdates = v })));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(Button("Check for updates", async () => await app.CheckUpdates()));
        var install = Button("Install and restart", async () => await app.InstallUpdate(), accent: true);
        buttons.Children.Add(install);
        updatesCard.Children.Add(buttons);
        var updates = Text("", 12, secondary: true);
        updatesCard.Children.Add(updates);
        body.Children.Add(Card(updatesCard));

        updateReadouts = () =>
        {
            updates.Text = app.Updater.Status;
            install.Visibility = app.Updater.CanInstall ? Visibility.Visible : Visibility.Collapsed;
        };
    }

    private static Expander More(params UIElement[] elements)
    {
        var panel = new StackPanel { Spacing = 10 };
        foreach (var element in elements)
            panel.Children.Add(element);
        return new Expander
        {
            Header = "More Options",
            Content = panel,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
    }
}
