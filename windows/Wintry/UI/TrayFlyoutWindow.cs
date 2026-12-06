using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Wintry.Core;
using Wintry.Engine;
using Wintry.Platform;
using Windows.UI;
using static Wintry.UI.Controls;

namespace Wintry.UI;

internal sealed class TrayFlyoutWindow : Window
{
    private readonly WintryController app;
    private readonly nint hwnd;
    private readonly DispatcherQueueTimer autoHide;
    private readonly TextBlock status = Text("", 12, secondary: true);
    private readonly TextBlock resource = Text("", 11, secondary: true);
    private readonly TextBlock newYearTitle = Heading("Fireworks", 14);
    private readonly TextBlock newYearSubtitle = Text("", 12, secondary: true);
    private readonly Border quick = new();
    private readonly Border[] tileCards = new Border[4];
    private readonly ToggleButton[] toggles = new ToggleButton[4];
    private readonly TextBlock[] tileValues = new TextBlock[4];
    private readonly Button fireworks;
    private readonly Button pause;
    private Feature selected;
    private bool syncing, activated, closing;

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
            presenter.SetBorderAndTitleBar(false, false);
        }
        int rounded = 2; // DWMWCP_ROUND
        Native.DwmSetWindowAttribute(hwnd, 33, ref rounded, 4);

        var root = new StackPanel { Spacing = 10, Padding = new Thickness(16) };

        // Header with app icon and live status
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        header.Children.Add(new Image
        {
            Source = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.png"))),
            Width = 34,
            Height = 34
        });
        var headerCopy = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        headerCopy.Children.Add(Heading("Wintry", 17));
        headerCopy.Children.Add(status);
        header.Children.Add(headerCopy);
        root.Children.Add(header);

        // 2x2 feature tiles (click circle icon to toggle, click tile for quick controls)
        var grid = new Grid { RowSpacing = 8, ColumnSpacing = 8 };
        for (int i = 0; i < 2; i++)
        {
            grid.RowDefinitions.Add(new());
            grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        }
        for (int i = 0; i < 4; i++)
        {
            var feature = (Feature)i;
            var tileContent = new Grid { ColumnSpacing = 10 };
            tileContent.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            tileContent.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });

            var icon = new FontIcon { Glyph = FeatureIcons[i], FontSize = 15 };
            toggles[i] = new ToggleButton
            {
                Content = icon,
                Width = 34,
                Height = 34,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(17),
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(toggles[i], $"Toggle {FeatureNames[i]}");
            toggles[i].Click += (_, _) =>
            {
                if (!syncing)
                {
                    app.Toggle(feature);
                    if (app.Enabled(feature))
                        SelectTile(feature);
                }
            };

            var labels = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            var title = Text(FeatureNames[i], 13);
            title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            tileValues[i] = Text("Off", 11, secondary: true);
            tileValues[i].TextTrimming = TextTrimming.CharacterEllipsis;
            labels.Children.Add(title);
            labels.Children.Add(tileValues[i]);

            var selectButton = new Button
            {
                Content = labels,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(2, 4, 4, 4)
            };
            AutomationProperties.SetName(selectButton, $"{FeatureNames[i]} quick controls");
            selectButton.Click += (_, _) => SelectTile(feature);

            Grid.SetColumn(toggles[i], 0);
            Grid.SetColumn(selectButton, 1);
            tileContent.Children.Add(toggles[i]);
            tileContent.Children.Add(selectButton);

            var card = Card(tileContent, padding: 8, radius: 12);
            tileCards[i] = card;
            Grid.SetRow(card, i / 2);
            Grid.SetColumn(card, i % 2);
            grid.Children.Add(card);
        }
        root.Children.Add(grid);

        // Quick controls card for the selected tile
        root.Children.Add(Card(quick, padding: 12, radius: 12));

        // New Year / Fireworks row
        var yearGrid = new Grid { ColumnSpacing = 10 };
        yearGrid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        yearGrid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        yearGrid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });

        var fireworkBadge = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Background = new SolidColorBrush(Color.FromArgb(255, 224, 64, 128)),
            Child = new FontIcon
            {
                Glyph = "\uE734",
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255))
            }
        };
        var yearCopy = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        yearCopy.Children.Add(newYearTitle);
        yearCopy.Children.Add(newYearSubtitle);
        fireworks = Button("Launch", () => app.Toggle(Feature.Fireworks));
        fireworks.VerticalAlignment = VerticalAlignment.Center;
        ToolTipService.SetToolTip(fireworks, "A 30-second fireworks show over every screen");

        Grid.SetColumn(fireworkBadge, 0);
        Grid.SetColumn(yearCopy, 1);
        Grid.SetColumn(fireworks, 2);
        yearGrid.Children.Add(fireworkBadge);
        yearGrid.Children.Add(yearCopy);
        yearGrid.Children.Add(fireworks);
        root.Children.Add(Card(yearGrid, padding: 10, radius: 12));

        // Footer: Pause | live stats | Settings | Quit
        var footer = new Grid { ColumnSpacing = 6, Margin = new Thickness(0, 2, 0, 0) };
        footer.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new() { Width = GridLength.Auto });

        pause = Button("Pause", app.TogglePause);
        resource.VerticalAlignment = VerticalAlignment.Center;
        resource.HorizontalAlignment = HorizontalAlignment.Right;
        resource.Margin = new Thickness(4, 0, 4, 0);

        var settingsBtn = new Button { Content = new FontIcon { Glyph = "\uE713", FontSize = 14 }, Padding = new Thickness(8) };
        ToolTipService.SetToolTip(settingsBtn, "Settings");
        AutomationProperties.SetName(settingsBtn, "Settings");
        settingsBtn.Click += (_, _) => app.ShowSettings();

        var quitBtn = new Button { Content = new FontIcon { Glyph = "\uE7E8", FontSize = 14 }, Padding = new Thickness(8) };
        ToolTipService.SetToolTip(quitBtn, "Quit Wintry");
        AutomationProperties.SetName(quitBtn, "Quit Wintry");
        quitBtn.Click += (_, _) => app.Quit();

        Grid.SetColumn(pause, 0);
        Grid.SetColumn(resource, 1);
        Grid.SetColumn(settingsBtn, 2);
        Grid.SetColumn(quitBtn, 3);
        footer.Children.Add(pause);
        footer.Children.Add(resource);
        footer.Children.Add(settingsBtn);
        footer.Children.Add(quitBtn);
        root.Children.Add(footer);

        root.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
        Content = new ScrollViewer { Content = root, HorizontalScrollMode = ScrollMode.Disabled };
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

    private bool IsPointerOnTray() => app.TrayBounds is { } icon && Native.GetCursorPos(out var p) &&
        p.X >= icon.Left && p.X <= icon.Right && p.Y >= icon.Top && p.Y <= icon.Bottom;

    private void SelectTile(Feature feature)
    {
        selected = feature;
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Heading(FeatureNames[(int)selected], 14));
        panel.Children.Add(BuildQuick(app, selected, () => SelectTile(selected)));
        quick.Child = panel;
        Sync();
    }

    private string FeatureValue(Feature feature)
    {
        if (!app.Enabled(feature))
            return "Off";
        var s = app.Settings;
        return feature switch
        {
            Feature.Snow => s.Snow.ActivePreset()?.ToString()
                ?? (s.Snow.Amount < 0.2f ? "Light" : s.Snow.Amount < 0.55f ? "Moderate" : "Heavy"),
            Feature.TopLights => Label(s.TopLights.Pattern),
            Feature.TaskbarLights => Label(s.TaskbarLights.Pattern),
            _ => Label(s.Pointer.Effect)
        };
    }

    private string BuildStatusSummary()
    {
        if (app.Status is { Length: > 0 } err)
            return err;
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
        var accentBorder = ResourceBrush("AccentFillColorDefaultBrush");
        var normalBorder = ResourceBrush("CardStrokeColorDefaultBrush");
        for (int i = 0; i < 4; i++)
        {
            var feature = (Feature)i;
            bool on = app.Enabled(feature);
            toggles[i].IsChecked = on;
            toggles[i].IsEnabled = !app.Paused;
            tileValues[i].Text = FeatureValue(feature);
            tileCards[i].BorderBrush = feature == selected ? accentBorder : normalBorder;
            tileCards[i].BorderThickness = new Thickness(feature == selected ? 1.5 : 1);
            ToolTipService.SetToolTip(toggles[i], on ? $"Turn {FeatureNames[i]} off" : $"Turn {FeatureNames[i]} on");
        }
        syncing = false;

        if (quick.Child is StackPanel panel && panel.Children.Count > 1)
            SetEnabledRecursive(panel.Children[1], app.Enabled(selected) && !app.Paused);

        status.Text = BuildStatusSummary();
        resource.Text = app.Reading;
        fireworks.Content = app.FireworksRunning ? "Stop" : "Launch";
        pause.Content = app.Paused ? "Resume" : "Pause";

        var now = DateTimeOffset.Now;
        var target = app.Settings.NewYear.ShowCountdown ? NewYear.CountdownTarget(now) : null;
        if (target is { } midnight)
        {
            newYearTitle.Text = (midnight - now).ToString(@"hh\:mm\:ss");
            newYearSubtitle.Text = $"until {midnight.Year}" +
                (app.Settings.NewYear.FireworksAtMidnight ? ", then fireworks" : "");
        }
        else if (NewYear.IsCelebrating(now))
        {
            newYearTitle.Text = $"Happy New Year {now.Year}!";
            newYearSubtitle.Text = app.FireworksRunning ? "Show is running" : "Launch a show any time";
        }
        else
        {
            newYearTitle.Text = "Fireworks";
            newYearSubtitle.Text = app.FireworksRunning
                ? "Show is running"
                : app.Settings.NewYear.FireworksAtMidnight ? "Automatic at midnight, Dec 31" : "Launch a show any time";
        }
    }

    public void Show()
    {
        var monitorList = MonitorInfo.Enumerate();
        if (monitorList.Length == 0)
        {
            Activate();
            return;
        }

        var bars = TaskbarLocator.Locate(monitorList);
        var anchor = app.TrayBounds;
        var monitor = anchor is { } icon
            ? monitorList.FirstOrDefault(m => m.Pixels.Intersects(icon))
            : null;
        monitor ??= monitorList.FirstOrDefault(m => m.Primary) ?? monitorList[0];
        var bar = bars.FirstOrDefault(b => b.Monitor.Handle == monitor.Handle);
        var work = monitor.Work;
        int inset = (int)Math.Ceiling(10 * monitor.Scale);
        int width = Math.Min((int)Math.Ceiling(410 * monitor.Scale), work.Width);
        int height = Math.Min((int)Math.Ceiling(580 * monitor.Scale), work.Height);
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

        AppWindow.MoveAndResize(new(Math.Clamp(x, work.Left, work.Right - width),
            Math.Clamp(y, work.Top, work.Bottom - height), width, height));
        Activate();
        Native.SetForegroundWindow(hwnd);
    }
}
