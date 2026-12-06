using System.Numerics;
using System.Runtime.InteropServices;
using Wintry.Core;

namespace Wintry.Platform;

internal sealed record MonitorInfo(nint Handle, PixelRect Pixels, PixelRect Work, float Scale, uint RefreshRate, bool Primary)
{
    public DipRect Dips => new(0, 0, Pixels.Width / Scale, Pixels.Height / Scale);

    public Vector2 ToDips(PixelPoint point) => new((point.X - Pixels.Left) / Scale, (Pixels.Bottom - point.Y) / Scale);

    public DipRect ToDips(PixelRect rect) =>
        new((rect.Left - Pixels.Left) / Scale, (Pixels.Bottom - rect.Bottom) / Scale, rect.Width / Scale, rect.Height / Scale);

    public static MonitorInfo[] Enumerate()
    {
        var monitors = new List<MonitorInfo>();
        Native.EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new Native.MonitorDetails { Size = (uint)Marshal.SizeOf<Native.MonitorDetails>() };
            if (!Native.GetMonitorInfo(monitor, ref info))
                return true;
            var mode = new Native.DisplayMode { Size = (ushort)Marshal.SizeOf<Native.DisplayMode>() };
            Native.EnumDisplaySettings(info.Name, -1, ref mode);
            if (Native.GetDpiForMonitor(monitor, 0, out uint dpi, out _) < 0 || dpi == 0)
                dpi = 96;
            monitors.Add(new(monitor, info.Monitor, info.Work, dpi / 96f, mode.Frequency > 1 ? mode.Frequency : 60, (info.Flags & 1) != 0));
            return true;
        }, 0);
        return monitors.ToArray();
    }
}
