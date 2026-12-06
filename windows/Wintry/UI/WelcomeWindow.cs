using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Wintry.Engine;
using Wintry.Platform;
using Windows.UI;
using static Wintry.UI.Controls;

namespace Wintry.UI;

internal sealed class WelcomeWindow : Window
{
    private static readonly string[] FeatureDetails =
    [
        "Settles on windows and slides off when you drag them.",
        "A string of warm bulbs along the top of every screen.",
        "Lights along your Windows taskbar — no permissions needed.",
        "Sparkles that follow your pointer while it moves."
    ];

    private readonly WintryController app;
    private readonly Grid shell = new();
    private readonly StackPanel body = new() { Spacing = 14 };
    private readonly Grid footer = new();
    private int page;

    public WelcomeWindow(WintryController app)
    {
        this.app = app;
        Title = "Welcome to Wintry";
        SystemBackdrop = new MicaBackdrop();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Wintry.ico"));
        Resize(this, 540, 600);

        // Deep winter-night gradient backdrop (matching macOS Welcome)
        var sky = new LinearGradientBrush { StartPoint = new(0.5, 0), EndPoint = new(0.5, 1) };
        sky.GradientStops.Add(new() { Color = Color.FromArgb(240, 8, 13, 34), Offset = 0 });
        sky.GradientStops.Add(new() { Color = Color.FromArgb(240, 22, 29, 72), Offset = 1 });

        shell.Background = sky;
        shell.Padding = new Thickness(28);
        shell.RowSpacing = 16;
        shell.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        shell.RowDefinitions.Add(new() { Height = GridLength.Auto });
        shell.RequestedTheme = ElementTheme.Dark;

        var scroll = new ScrollViewer { Content = body, HorizontalScrollMode = ScrollMode.Disabled };
        Grid.SetRow(scroll, 0);
        Grid.SetRow(footer, 1);
        shell.Children.Add(scroll);
        shell.Children.Add(footer);

        Content = shell;
        ShowPage();
    }

    private void ShowPage()
    {
        body.Children.Clear();
        footer.Children.Clear();
        footer.ColumnDefinitions.Clear();

        switch (page)
        {
            case 0:
                body.Children.Add(new Image
                {
                    Source = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.png"))),
                    Width = 96,
                    Height = 96,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                var title = Heading("Welcome to Wintry", 30);
                title.HorizontalAlignment = HorizontalAlignment.Center;
                var intro = Text("Snow, string lights and a little sparkle for Windows 11.\nIt’s already snowing — drag a window and watch.", 14, secondary: true);
                intro.TextAlignment = TextAlignment.Center;
                body.Children.Add(title);
                body.Children.Add(intro);
                body.Children.Add(Card(new ScenePreviewControl(app.Gpu, Feature.Snow, () => app.Settings, 210), padding: 0, radius: 14));
                break;

            case 1:
                body.Children.Add(Heading("Pick your decorations", 26));
                body.Children.Add(Text("Everything changes right away. You can fine-tune it later in Settings.", 14, secondary: true));
                for (int i = 0; i < 4; i++)
                {
                    var feature = (Feature)i;
                    var row = new Grid { ColumnSpacing = 12 };
                    row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
                    row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
                    var badge = new Border
                    {
                        Width = 34,
                        Height = 34,
                        CornerRadius = new CornerRadius(9),
                        Background = new SolidColorBrush(BadgeColor(i)),
                        Child = new FontIcon
                        {
                            Glyph = FeatureIcons[i],
                            FontSize = 15,
                            Foreground = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255))
                        }
                    };
                    var toggleRow = SwitchRow(FeatureNames[i], FeatureDetails[i], app.Enabled(feature), enabled =>
                    {
                        if (app.Enabled(feature) != enabled)
                            app.Toggle(feature);
                    }, out _);
                    Grid.SetColumn(badge, 0);
                    Grid.SetColumn(toggleRow, 1);
                    row.Children.Add(badge);
                    row.Children.Add(toggleRow);
                    body.Children.Add(Card(row, padding: 12, radius: 12));
                }
                break;

            default:
                var icon = new FontIcon
                {
                    Glyph = "\uE9C9",
                    FontSize = 44,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 24, 0, 4)
                };
                var doneTitle = Heading("Wintry lives in the system tray", 24);
                doneTitle.HorizontalAlignment = HorizontalAlignment.Center;
                var doneCopy = Text("Click the snowflake by the clock for quick switches and fireworks.\nShake your pointer left and right to whip up a flurry.", 14, secondary: true);
                doneCopy.TextAlignment = TextAlignment.Center;
                body.Children.Add(icon);
                body.Children.Add(doneTitle);
                body.Children.Add(doneCopy);

                var error = Text("", 12, secondary: true);
                body.Children.Add(Card(SwitchRow(
                    "Start with Windows",
                    "Wintry starts quietly in the tray when you sign in.",
                    StartupManager.Enabled,
                    enabled =>
                    {
                        try { StartupManager.SetEnabled(enabled); error.Text = ""; }
                        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or global::System.Security.SecurityException)
                        {
                            global::System.Diagnostics.Trace.TraceError(ex.ToString());
                            error.Text = "Windows couldn’t change this startup setting.";
                        }
                    },
                    out _), padding: 14, radius: 12));
                body.Children.Add(error);
                break;
        }

        // Footer with step indicator pills + Back / Continue
        footer.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new() { Width = GridLength.Auto });

        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 3; i++)
        {
            dots.Children.Add(new Border
            {
                Width = i == page ? 20 : 7,
                Height = 7,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.FromArgb(i == page ? (byte)255 : (byte)80, 255, 255, 255))
            });
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (page > 0)
            buttons.Children.Add(Button("Back", () => { page--; ShowPage(); }));
        buttons.Children.Add(Button(page == 2 ? "Done" : "Continue", () =>
        {
            if (page < 2)
            {
                page++;
                ShowPage();
                return;
            }
            Close();
        }, accent: true));

        Grid.SetColumn(dots, 0);
        Grid.SetColumn(buttons, 1);
        footer.Children.Add(dots);
        footer.Children.Add(buttons);
    }

    private static Color BadgeColor(int index) => index switch
    {
        0 => Color.FromArgb(255, 64, 132, 242),
        1 => Color.FromArgb(255, 232, 132, 32),
        2 => Color.FromArgb(255, 48, 176, 88),
        _ => Color.FromArgb(255, 168, 85, 247)
    };
}
