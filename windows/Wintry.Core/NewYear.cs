using System.Globalization;

namespace Wintry.Core;

public static class NewYear
{
    public static DateTimeOffset? DebugMidnight { get; } = ReadDebugMidnight();

    private static DateTimeOffset? ReadDebugMidnight() =>
        double.TryParse(Environment.GetEnvironmentVariable("WINTRY_NEW_YEAR_IN"), NumberStyles.Float,
            CultureInfo.InvariantCulture, out var seconds) && seconds is >= 0 and <= 86_400
            ? DateTimeOffset.UtcNow.AddSeconds(seconds) : null;

    public static DateTimeOffset NextMidnight(DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        if (DebugMidnight is { } debug && debug > now)
            return debug;
        zone ??= TimeZoneInfo.Local;
        var local = new DateTime(TimeZoneInfo.ConvertTime(now, zone).Year + 1, 1, 1);
        while (zone.IsInvalidTime(local))
            local = local.AddMinutes(1);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    public static DateTimeOffset? CountdownTarget(DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        var next = NextMidnight(now, zone);
        return next - now <= TimeSpan.FromDays(1) ? next : null;
    }

    public static bool IsCelebrating(DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        var local = TimeZoneInfo.ConvertTime(now, zone ?? TimeZoneInfo.Local);
        return local is { Month: 1, Day: 1 } ||
            (DebugMidnight is { } debug && now >= debug && now - debug < TimeSpan.FromHours(1));
    }
}
