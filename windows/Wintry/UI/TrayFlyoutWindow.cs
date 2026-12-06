using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Wintry.Core;
using Wintry.Engine;
using Wintry.Platform;
using static Wintry.UI.Controls;
using Colors = Microsoft.UI.Colors;

namespace Wintry.UI;

/// <summary>The panel that opens from the tray icon, modelled on the macOS menu bar panel.</summary>
internal sealed class TrayFlyoutWindow : Window
{
    private const double PanelWidth = 360;
    private readonly WintryController app;
    private readonly nint hwnd;
    private readonly DispatcherQueueTimer autoHide;
    private readonly StackPanel root = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly StackPanel features = new() { Spacing = 8, Padding = new Thickness(12, 0, 12, 12) };
    private readonly TextBlock status = Text("", 12, secondary: true);
    private readonly TextBlock usage = Text("", 12, secondary: true);
    private readonly TextBlock newYearTitle = Heading("Fireworks", 14);
    private readonly TextBlock newYearSubtitle = Text("", 12, secondary: true);
    private readonly Border quick = new() { Padding = new Thickness(12), MinHeight = 118 };
    private readonly Border[] tiles = new Border[4];
    private readonly ToggleButton[] toggles = new ToggleButton[4];
    private readonly TextBlock[] tileValues = new TextBlock[4];
    private readonly Button fireworks;
    private readonly Button pause;
    private readonly FontIcon pauseIcon = new() { FontSize = 14 };
    private readonly TextBlock pauseLabel = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private readonly List<Action> quickSync = [];
    private Feature selected;
    private bool syncing, activated, closing;
    private MonitorInfo? monitor;
    private ScreenEdge edge = ScreenEdge.Bottom;

    public TrayFlyoutWindow(WintryController app)
    {
        this.app = app;
        Title = "Wintry";
        hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        autoHide = DispatcherQueue.CreateTimer();
        autoHide.IsRepeating = false;
        autoHide.Interval = TimeSpan.FromMilliseconds(180);
        autoHide.Tick += (_, _) => { if (!closing) Close(); };
        SystemBackdrop = new DesktopAcrylicBackdrop();
        AppWindow.IsShownInSwitchers = false;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Wintry.ico"));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
            // A thin system border keeps the Windows 11 flyout outline and shadow without a caption.
            presenter.SetBorderAndTitleBar(true, false);
        }
        int rounded = 2; // DWMWCP_ROUND
        Native.DwmSetWindowAttribute(hwnd, 33, ref rounded, 4);

        root.Children.Add(Header());
        root.Children.Add(features);
        features.Children.Add(Tiles());
        features.Children.Add(Card(quick, padding: 0));
        fireworks = Button("Launch", () => app.Toggle(Feature.Fireworks));
        features.Children.Add(NewYearCard());
        root.Children.Add(new Border().With("Divider"));
        pause = new Button
        {
            Content = PauseContent(),
            Background = Theme.Brush(Colors.Transparent),
            BorderBrush = Theme.Brush(Colors.Transparent),
            Padding = new Thickness(8, 5, 10, 6)
        };
        ToolTipService.SetToolTip(pause, "Hide everything without changing your settings");
        pause.Click += (_, _) => app.TogglePause();
        root.Children.Add(Footer());

        var scroll = new ScrollViewer
        {
            Content = root,
            HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Content = scroll;
        root.SizeChanged += (_, _) => Fit();
        scroll.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Escape)
            {
                e.Handled = true;
                Close();
            }
        };

        app.Changed += Sync;
        app.Sampled += Sync;
        Activated += (_, e) =>
        {
            if (e.WindowActivationState != WindowActivationState.Deactivated)
            {
                activated = true;
                autoHide.Stop();
            }
            else if (activated && !closing)
            {
                // Clicking the tray icon again also deactivates; let that click close the panel instead.
                autoHide.Interval = IsPointerOnTray() ? TimeSpan.FromMilliseconds(180) : TimeSpan.FromMilliseconds(1);
                autoHide.Start();
            }
        };
        Closed += (_, _) =>
        {
            closing = true;
            autoHide.Stop();
            app.Changed -= Sync;
            app.Sampled -= Sync;
        };
        SelectTile(Feature.Snow);
    }

    private Grid Header()
    {
        var header = new Grid { ColumnSpacing = 10, Padding = new Thickness(16, 14, 16, 12) };
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        var icon = Theme.AppIcon(32, 7);
        var copy = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(Heading("Wintry", 15));
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.TextWrapping = TextWrapping.NoWrap;
        copy.Children.Add(status);
        Grid.SetColumn(copy, 1);
        header.Children.Add(icon);
        header.Children.Add(copy);
        return header;
    }

    private Grid Tiles()
    {
        var grid = new Grid { RowSpacing = 8, ColumnSpacing = 8 };
        for (int i = 0; i < 2; i++)
        {
            grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        }
        for (int i = 0; i < 4; i++)
        {
            var feature = (Feature)i;
            var title = Text(FeatureNames[i], 13);
            title.FontWeight = FontWeights.SemiBold;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.TextWrapping = TextWrapping.NoWrap;
            tileValues[i] = Text("Off", 12, secondary: true);
            tileValues[i].TextTrimming = TextTrimming.CharacterEllipsis;
            tileValues[i].TextWrapping = TextWrapping.NoWrap;
            var labels = new StackPanel { Spacing = 0, Margin = new Thickness(0, 42, 0, 0) };
            labels.Children.Add(title);
            labels.Children.Add(tileValues[i]);

            // The whole tile picks the quick controls; the round button on top switches the feature.
            var select = new Button
            {
                Content = labels,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Bottom,
                Background = Theme.Brush(Colors.Transparent),
                BorderBrush = Theme.Brush(Colors.Transparent),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 10, 10, 10)
            };
            AutomationProperties.SetName(select, $"{FeatureNames[i]} options");
            select.Click += (_, _) => SelectTile(feature);

            toggles[i] = new ToggleButton
            {
                Content = Icons.Feature(feature, 16),
                Width = 36,
                Height = 36,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(18),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(11, 10, 0, 0)
            };
            AutomationProperties.SetName(toggles[i], FeatureNames[i]);
            toggles[i].Click += (_, _) =>
            {
                if (syncing)
                    return;
                app.Toggle(feature);
                if (app.Enabled(feature))
                    SelectTile(feature);
            };

            var content = new Grid();
            content.Children.Add(select);
            content.Children.Add(toggles[i]);
            tiles[i] = new Border { Child = content }.With("Tile");
            Grid.SetRow(tiles[i], i / 2);
            Grid.SetColumn(tiles[i], i % 2);
            grid.Children.Add(tiles[i]);
        }
        return grid;
    }

    private Border NewYearCard()
    {
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });

        var badge = Badge(Icons.Glyph(Glyphs.Star, 14), Theme.NewYearTint, 32, 16);
        badge.VerticalAlignment = VerticalAlignment.Center;
        var copy = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
        newYearTitle.TextWrapping = TextWrapping.NoWrap;
        newYearSubtitle.TextTrimming = TextTrimming.CharacterEllipsis;
        newYearSubtitle.TextWrapping = TextWrapping.NoWrap;
        copy.Children.Add(newYearTitle);
        copy.Children.Add(newYearSubtitle);
        fireworks.VerticalAlignment = VerticalAlignment.Center;
        fireworks.MinWidth = 76;
        ToolTipService.SetToolTip(fireworks, "A 30-second fireworks show over every screen");

        Grid.SetColumn(copy, 1);
        Grid.SetColumn(fireworks, 2);
        grid.Children.Add(badge);
        grid.Children.Add(copy);
        grid.Children.Add(fireworks);
        return Card(grid, padding: 10);
    }

    private StackPanel PauseContent()
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        content.Children.Add(pauseIcon);
        content.Children.Add(pauseLabel);
        return content;
    }

    private Grid Footer()
    {
        var footer = new Grid { ColumnSpacing = 2, Padding = new Thickness(8, 8, 10, 10) };
        footer.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new() { Width = GridLength.Auto });

        usage.TextWrapping = TextWrapping.NoWrap;
        usage.TextTrimming = TextTrimming.CharacterEllipsis;
        usage.HorizontalAlignment = HorizontalAlignment.Right;
        usage.VerticalAlignment = VerticalAlignment.Center;
        usage.Margin = new Thickness(6, 0, 6, 0);
        ToolTipService.SetToolTip(usage, "Frame rate, CPU and memory Wintry uses right now");

        var settings = IconButton(Icons.Glyph(Glyphs.Settings, 15), "Settings", app.ShowSettings);
        var quit = IconButton(Icons.Glyph(Glyphs.Power, 15), "Quit Wintry", app.Quit);

        Grid.SetColumn(usage, 1);
        Grid.SetColumn(settings, 2);
        Grid.SetColumn(quit, 3);
        footer.Children.Add(pause);
        footer.Children.Add(usage);
        footer.Children.Add(settings);
        footer.Children.Add(quit);
        return footer;
    }

    private bool IsPointerOnTray() => app.TrayBounds is { } icon && Native.GetCursorPos(out var p) &&
        p.X >= icon.Left && p.X <= icon.Right && p.Y >= icon.Top && p.Y <= icon.Bottom;

    private void SelectTile(Feature feature)
    {
        selected = feature;
        quickSync.Clear();
        quick.Child = QuickControls(feature);
        Sync();
    }

    private static Grid LabeledRow(string label, FrameworkElement control)
    {
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new() { Width = new GridLength(64) });
        row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        var text = Text(label, 13, secondary: true);
        text.VerticalAlignment = VerticalAlignment.Center;
        control.VerticalAlignment = VerticalAlignment.Center;
        control.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(control, 1);
        row.Children.Add(text);
        row.Children.Add(control);
        return row;
    }

    private static FrameworkElement QuickSlider(string name, float value, Action<float> set, double min, double max, Func<double, string> format)
    {
        var slider = ValueSlider(name, value, set, min, max, format, width: double.NaN);
        if (slider is StackPanel { Children: [Slider s, TextBlock readout] } panel)
        {
            // Stretch the slider to the card width; the readout keeps its fixed column.
            var grid = new Grid { ColumnSpacing = 8 };
            grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            panel.Children.Clear();
            s.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(readout, 1);
            grid.Children.Add(s);
            grid.Children.Add(readout);
            return grid;
        }
        return slider;
    }

    private StackPanel QuickControls(Feature feature)
    {
        var controls = new StackPanel { Spacing = 8 };
        var heading = Text(feature switch
        {
            Feature.Snow => "Snowfall",
            Feature.Pointer => "Pointer effect",
            _ => feature == Feature.TopLights ? "Top lights" : "Taskbar lights"
        }, 13);
        heading.FontWeight = FontWeights.SemiBold;
        controls.Children.Add(heading);

        var options = new StackPanel { Spacing = 8 };
        switch (feature)
        {
            case Feature.Snow:
                var presets = PresetPicker(() => app.Settings.Snow, preset =>
                {
                    app.Change(s => s with { Snow = s.Snow.Apply(preset) });
                    SelectTile(Feature.Snow);
                });
                options.Children.Add(presets);
                if (presets.Tag is Action syncPresets)
                    quickSync.Add(syncPresets);
                options.Children.Add(LabeledRow("Amount", QuickSlider("Amount", app.Settings.Snow.Amount,
                    v => app.Change(s => s with { Snow = s.Snow with { Amount = v } }), 0, 1, Percent)));
                options.Children.Add(LabeledRow("Wind", QuickSlider("Wind", app.Settings.Snow.Wind,
                    v => app.Change(s => s with { Snow = s.Snow with { Wind = v } }), -1, 1, Wind)));
                break;

            case Feature.Pointer:
                options.Children.Add(LabeledRow("Effect", Select("Effect", app.Settings.Pointer.Effect,
                    v => app.Change(s => s with { Pointer = s.Pointer with { Effect = v } }), double.NaN)));
                options.Children.Add(LabeledRow("Intensity", QuickSlider("Intensity", app.Settings.Pointer.Intensity,
                    v => app.Change(s => s with { Pointer = s.Pointer with { Intensity = v } }), 0, 1, Percent)));
                break;

            default:
                var light = ReadLight(app.Settings, feature);
                var pickers = new Grid { ColumnSpacing = 8 };
                pickers.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
                pickers.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
                var style = Select("Bulb style", light.Style, v => ChangeLight(app, feature, l => l with { Style = v }), double.NaN);
                var pattern = Select("Pattern", light.Pattern, v => ChangeLight(app, feature, l => l with { Pattern = v }), double.NaN);
                style.HorizontalAlignment = HorizontalAlignment.Stretch;
                pattern.HorizontalAlignment = HorizontalAlignment.Stretch;
                Grid.SetColumn(pattern, 1);
                pickers.Children.Add(style);
                pickers.Children.Add(pattern);
                options.Children.Add(pickers);
                options.Children.Add(PalettePicker(light.Palette, v => ChangeLight(app, feature, l => l with { Palette = v })));
                options.Children.Add(LabeledRow("Opacity", QuickSlider("Opacity", light.Opacity,
                    v => ChangeLight(app, feature, l => l with { Opacity = v }), 0.2, 1, Percent)));
                break;
        }
        controls.Children.Add(options);
        return controls;
    }

    private string FeatureValue(Feature feature)
    {
        if (!app.Enabled(feature))
            return "Off";
        var s = app.Settings;
        return feature switch
        {
            Feature.Snow => s.Snow.ActivePreset()?.ToString()
                ?? (s.Snow.Amount < 0.2f ? "Light snow" : s.Snow.Amount < 0.55f ? "Steady snow" : "Heavy snow"),
            Feature.TopLights => Label(s.TopLights.Pattern),
            Feature.TaskbarLights => Label(s.TaskbarLights.Pattern),
            _ => Label(s.Pointer.Effect)
        };
    }

    private string Summary()
    {
        if (app.Status is { Length: > 0 } error)
            return error;
        if (app.Paused)
            return "Paused";
        var s = app.Settings;
        var parts = new List<string>(3);
        if (s.Snow.Enabled)
            parts.Add("Snowing");
        int lights = (s.TopLights.Enabled ? 1 : 0) + (s.TaskbarLights.Enabled ? 1 : 0);
        if (lights > 0)
            parts.Add(lights == 1 ? "1 light string" : $"{lights} light strings");
        if (s.Pointer.Enabled)
            parts.Add(Label(s.Pointer.Effect));
        return parts.Count == 0 ? "Everything is off" : string.Join(" · ", parts);
    }

    private void Sync()
    {
        syncing = true;
        for (int i = 0; i < 4; i++)
        {
            var feature = (Feature)i;
            bool on = app.Enabled(feature);
            toggles[i].IsChecked = on;
            tileValues[i].Text = FeatureValue(feature);
            var tileStyle = Theme.Style(feature == selected ? "TileSelected" : "Tile");
            if (tiles[i].Style != tileStyle)
                tiles[i].Style = tileStyle;
            ToolTipService.SetToolTip(toggles[i], on ? $"Turn {FeatureNames[i]} off" : $"Turn {FeatureNames[i]} on");
        }
        syncing = false;
        foreach (var update in quickSync)
            update();

        // Paused: everything stays visible but dimmed and locked, as on macOS.
        bool live = !app.Paused;
        features.Opacity = live ? 1 : 0.45;
        features.IsHitTestVisible = live;
        if (quick.Child is StackPanel { Children: [_, var options] })
            SetEnabledRecursive(options, live && app.Enabled(selected));

        status.Text = Summary();
        var statusStyle = Theme.Style(app.Status is { Length: > 0 } ? "Critical" : "Secondary");
        if (status.Style != statusStyle)
            status.Style = statusStyle;
        usage.Text = app.Reading;
        fireworks.Content = app.FireworksRunning ? "Stop" : "Launch";
        pauseIcon.Glyph = app.Paused ? Glyphs.Play : Glyphs.Pause;
        pauseLabel.Text = app.Paused ? "Resume" : "Pause";

        var now = DateTimeOffset.Now;
        var target = app.Settings.NewYear.ShowCountdown ? NewYear.CountdownTarget(now) : null;
        if (target is { } midnight)
        {
            newYearTitle.Text = (midnight - now).ToString(@"hh\:mm\:ss");
            newYearSubtitle.Text = $"until {midnight.Year}" + (app.Settings.NewYear.FireworksAtMidnight ? ", then fireworks" : "");
        }
        else if (NewYear.IsCelebrating(now))
        {
            newYearTitle.Text = $"Happy New Year {now.Year}!";
            newYearSubtitle.Text = app.FireworksRunning ? "The show is running" : "Launch a show any time";
        }
        else
        {
            newYearTitle.Text = "Fireworks";
            newYearSubtitle.Text = app.FireworksRunning
                ? "The show is running"
                : app.Settings.NewYear.FireworksAtMidnight ? "Automatic at midnight on Dec 31" : "Launch a show any time";
        }
    }

    public void Show()
    {
        var monitors = MonitorInfo.Enumerate();
        if (monitors.Length == 0)
        {
            Activate();
            return;
        }

        var anchor = app.TrayBounds;
        monitor = anchor is { } icon ? monitors.FirstOrDefault(m => m.Pixels.Intersects(icon)) : null;
        monitor ??= monitors.FirstOrDefault(m => m.Primary) ?? monitors[0];
        var bar = TaskbarLocator.Locate(monitors).FirstOrDefault(b => b.Monitor.Handle == monitor.Handle);
        edge = bar is { IsVisible: true } ? bar.Edge : ScreenEdge.Bottom;
        var work = monitor.Work;
        int inset = (int)Math.Ceiling(12 * monitor.Scale);
        int width = Math.Min((int)Math.Ceiling(PanelWidth * monitor.Scale), work.Width);
        int height = Math.Min((int)Math.Ceiling(560 * monitor.Scale), work.Height);
        int x = anchor is { } a ? (a.Left + a.Right - width) / 2 : work.Right - width - inset;
        int y = work.Bottom - height - inset;
        if (bar is { IsVisible: true })
        {
            switch (bar.Edge)
            {
                case ScreenEdge.Top: y = bar.Bounds.Bottom + inset; break;
                case ScreenEdge.Bottom: y = bar.Bounds.Top - height - inset; break;
                case ScreenEdge.Left: x = bar.Bounds.Right + inset; y = (anchor?.Top ?? work.Bottom) - height / 2; break;
                case ScreenEdge.Right: x = bar.Bounds.Left - width - inset; y = (anchor?.Top ?? work.Bottom) - height / 2; break;
            }
        }

        AppWindow.MoveAndResize(new(Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - width)),
            Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - height)), width, height));
        Activate();
        Native.SetForegroundWindow(hwnd);
    }

    /// <summary>Sizes the window to its content and keeps the edge nearest the taskbar in place.</summary>
    private void Fit()
    {
        if (monitor is null || root.ActualHeight < 1)
            return;
        var work = monitor.Work;
        int inset = (int)Math.Ceiling(12 * monitor.Scale);
        int height = Math.Min((int)Math.Ceiling(root.ActualHeight * monitor.Scale) + 2, work.Height - 2 * inset);
        var position = AppWindow.Position;
        var size = AppWindow.Size;
        if (Math.Abs(size.Height - height) < 2)
            return;
        int y = edge == ScreenEdge.Top ? position.Y : position.Y + size.Height - height;
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - height));
        AppWindow.MoveAndResize(new(position.X, y, size.Width, height));
    }
}
