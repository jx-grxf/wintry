using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Wintry.Engine;
using Wintry.Platform;
using Windows.UI;
using static Wintry.UI.Controls;
using Colors = Microsoft.UI.Colors;

namespace Wintry.UI;

/// <summary>
/// First-run tour. It always draws the winter night sky from the macOS welcome, so it uses its own
/// fixed palette instead of the system Light/Dark brushes.
/// </summary>
internal sealed class WelcomeWindow : Window
{
    private static readonly SolidColorBrush Ink = Theme.Brush(255, 255, 255);
    private static readonly SolidColorBrush Muted = Theme.Brush(0xB8, 0xC5, 0xE2);
    private static readonly SolidColorBrush Frost = Theme.Brush(255, 255, 255, 0x14);
    private static readonly SolidColorBrush FrostEdge = Theme.Brush(255, 255, 255, 0x24);

    private static readonly (Feature Feature, string Title, string Detail, Color Tint)[] Choices =
    [
        (Feature.Snow, "Snow", "Settles on windows and slides off when you drag them.", Theme.SnowTint),
        (Feature.TopLights, "Top lights", "A string of warm bulbs along the top of every screen.", Theme.TopLightsTint),
        (Feature.TaskbarLights, "Taskbar lights", "Bulbs hanging along the Windows taskbar.", Theme.TaskbarTint),
        (Feature.Pointer, "Pointer effect", "Sparkles that follow the pointer while it moves.", Theme.PointerTint)
    ];

    private readonly WintryController app;
    private readonly StackPanel body = new() { Spacing = 14 };
    private readonly Grid footer = new() { ColumnSpacing = 8 };
    private int page;

    public WelcomeWindow(WintryController app)
    {
        this.app = app;
        Title = "Welcome to Wintry";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Wintry.ico"));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
        }
        Resize(this, 520, 600);

        var sky = new LinearGradientBrush { StartPoint = new(0.5, 0), EndPoint = new(0.5, 1) };
        sky.GradientStops.Add(new() { Color = Theme.Rgb(8, 13, 33), Offset = 0 });
        sky.GradientStops.Add(new() { Color = Theme.Rgb(26, 31, 77), Offset = 1 });

        var root = new Grid { Background = sky, RequestedTheme = ElementTheme.Dark };
        root.RowDefinitions.Add(new() { Height = new GridLength(32) });
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });

        // Empty strip under the caption buttons: the window drags from here and the sky runs edge to edge.
        var dragRegion = new Border { Background = Theme.Brush(Colors.Transparent) };
        root.Children.Add(dragRegion);

        body.ChildrenTransitions = new TransitionCollection { new EntranceThemeTransition { FromHorizontalOffset = 28, FromVerticalOffset = 0 } };
        var scroll = new ScrollViewer
        {
            Content = body,
            HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(32, 4, 32, 0)
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        footer.Padding = new Thickness(32, 12, 28, 28);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        Content = root;
        Theme.ExtendTitleBar(this, dragRegion, root, fixedDark: true);
        ShowPage();
    }

    private static TextBlock Line(string text, double size, bool muted = false, bool bold = false, bool center = false) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = muted ? Muted : Ink,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = center ? TextAlignment.Center : TextAlignment.Left,
        HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
        LineHeight = size * 1.4
    };

    private static Border Glass(UIElement child, double padding = 12) => new()
    {
        Child = child,
        Padding = new Thickness(padding),
        CornerRadius = new CornerRadius(10),
        Background = Frost,
        BorderBrush = FrostEdge,
        BorderThickness = new Thickness(1)
    };

    private static Grid ChoiceRow(IconElement icon, Color tint, string title, string detail, bool on, Action<bool> set)
    {
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });

        var badge = Badge(icon, tint, 32, 8);
        badge.VerticalAlignment = VerticalAlignment.Center;
        var copy = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(Line(title, 14, bold: true));
        copy.Children.Add(Line(detail, 12, muted: true));
        var toggle = Toggle(title, on, set);
        Grid.SetColumn(copy, 1);
        Grid.SetColumn(toggle, 2);
        row.Children.Add(badge);
        row.Children.Add(copy);
        row.Children.Add(toggle);
        return row;
    }

    private void ShowPage()
    {
        body.Children.Clear();
        footer.Children.Clear();
        footer.ColumnDefinitions.Clear();

        switch (page)
        {
            case 0: Hello(); break;
            case 1: Choose(); break;
            default: Done(); break;
        }

        footer.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new() { Width = GridLength.Auto });

        var steps = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 3; i++)
            steps.Children.Add(new Border
            {
                Width = i == page ? 18 : 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = i == page ? Ink : Theme.Brush(255, 255, 255, 64)
            });
        AutomationProperties.SetName(steps, $"Step {page + 1} of 3");
        footer.Children.Add(steps);

        if (page > 0)
        {
            var back = Button("Back", () => { page--; ShowPage(); });
            back.Background = Theme.Brush(Colors.Transparent);
            back.BorderBrush = Theme.Brush(Colors.Transparent);
            back.Foreground = Ink;
            back.MinWidth = 80;
            Grid.SetColumn(back, 1);
            footer.Children.Add(back);
        }

        var next = Button(page == 2 ? "Done" : "Continue", () =>
        {
            if (page < 2)
            {
                page++;
                ShowPage();
                return;
            }
            Close();
        }, accent: true);
        next.MinWidth = 120;
        next.KeyboardAccelerators.Add(new() { Key = Windows.System.VirtualKey.Enter });
        Grid.SetColumn(next, 2);
        footer.Children.Add(next);
    }

    private void Hello()
    {
        var icon = Theme.AppIcon(104);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.Margin = new Thickness(0, 8, 0, 6);
        body.Children.Add(icon);
        body.Children.Add(Line("Welcome to Wintry", 30, bold: true, center: true));
        body.Children.Add(Line("Snow, string lights and a little sparkle for Windows 11.\nIt’s already snowing: move a window and watch.",
            14, muted: true, center: true));

        var preview = new Border
        {
            Child = new ScenePreviewControl(app.Gpu, Feature.Snow, () => app.Settings, 190, 11),
            CornerRadius = new CornerRadius(12),
            BorderBrush = FrostEdge,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 8, 0, 0)
        };
        body.Children.Add(preview);
    }

    private void Choose()
    {
        var header = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 6) };
        header.Children.Add(Line("Pick your decorations", 24, bold: true));
        header.Children.Add(Line("Everything changes right away. You can fine-tune it later in Settings.", 14, muted: true));
        body.Children.Add(header);

        foreach (var (feature, title, detail, tint) in Choices)
            body.Children.Add(Glass(ChoiceRow(Icons.Feature(feature, 16), tint, title, detail, app.Enabled(feature), on =>
            {
                if (app.Enabled(feature) != on)
                    app.Toggle(feature);
            })));
    }

    private void Done()
    {
        var flake = Icons.SnowflakeIcon(48);
        flake.Foreground = Ink;
        flake.Margin = new Thickness(0, 28, 0, 8);
        body.Children.Add(flake);
        body.Children.Add(Line("Wintry lives in the system tray", 24, bold: true, center: true));
        body.Children.Add(Line("Click the snowflake by the clock for quick switches and fireworks.\nShake the pointer left and right to whip up a flurry.",
            14, muted: true, center: true));

        var error = Line("", 12, muted: true, center: true);
        var startup = Glass(ChoiceRow(Icons.Glyph(Glyphs.Power, 15), Theme.NeutralTint, "Start with Windows",
            "Wintry starts quietly in the tray when you sign in.", StartupManager.Enabled, enabled =>
            {
                try
                {
                    StartupManager.SetEnabled(enabled);
                    error.Text = "";
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or global::System.Security.SecurityException)
                {
                    global::System.Diagnostics.Trace.TraceError(ex.ToString());
                    error.Text = "Windows couldn’t change this startup setting.";
                }
            }));
        startup.MaxWidth = 400;
        startup.Margin = new Thickness(0, 12, 0, 0);
        body.Children.Add(startup);
        body.Children.Add(error);
    }
}
