using System.Text.Json;

namespace Wintry.Tests;

public sealed class NewYearTests
{
    private static readonly TimeZoneInfo Vienna = TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");
    private static DateTimeOffset Date(int year, int month, int day, int hour = 0, int minute = 0)
    {
        var local = new DateTime(year, month, day, hour, minute, 0);
        return new(local, Vienna.GetUtcOffset(local));
    }

    [Fact]
    public void MidnightIsTheNextFirstOfJanuary()
    {
        Assert.Equal(Date(2027, 1, 1), NewYear.NextMidnight(Date(2026, 12, 5), Vienna));
        Assert.Equal(Date(2028, 1, 1), NewYear.NextMidnight(Date(2027, 1, 1, 0, 5), Vienna));
    }

    [Fact]
    public void CountdownOnlyOnNewYearsEve()
    {
        Assert.Null(NewYear.CountdownTarget(Date(2026, 12, 30, 23, 59), Vienna));
        Assert.Equal(Date(2027, 1, 1), NewYear.CountdownTarget(Date(2026, 12, 31, 8), Vienna));
    }

    [Fact]
    public void CelebratesOnNewYearsDay()
    {
        Assert.True(NewYear.IsCelebrating(Date(2027, 1, 1, 14), Vienna));
        Assert.False(NewYear.IsCelebrating(Date(2027, 1, 2), Vienna));
    }

    [Fact]
    public void OldSettingsDecodeWithSectionDefaults()
    {
        var settings = JsonSerializer.Deserialize<WintrySettings>(
            """{"snow":{"enabled":false},"powerSaving":"never","taskbarLights":{"palette":"evergreen"},"futureSetting":true}""",
            WintrySettings.JsonOptions)!;
        Assert.False(settings.Snow.Enabled);
        Assert.Equal(0.3f, settings.Snow.Amount);
        Assert.Equal(new NewYearSettings(), settings.NewYear);
        Assert.Equal(PowerMode.Never, settings.PowerSaving);
        Assert.False(settings.TaskbarLights.Enabled);
        Assert.Equal(0.25f, settings.TaskbarLights.SwagDepth);
        Assert.Equal(LightPalette.Evergreen, settings.TaskbarLights.Palette);
        Assert.Equal(settings, JsonSerializer.Deserialize<WintrySettings>(
            JsonSerializer.Serialize(settings, WintrySettings.JsonOptions), WintrySettings.JsonOptions));
    }
}
