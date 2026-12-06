using System.Runtime.InteropServices;
using Wintry.Core;

namespace Wintry.Platform;

internal sealed class PowerMonitor : IDisposable
{
    private static readonly Guid DisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");
    private readonly nint notification;
    private bool displayOff, suspended;

    public PowerMonitor(nint hwnd) => notification = Native.RegisterPowerSettingNotification(hwnd, DisplayState, 0);

    public void OnBroadcast(nuint code, nint payload)
    {
        switch (code)
        {
            case 4:
                suspended = true;
                DebugLog.Write("System suspending");
                break;
            case 7:
            case 18:
                suspended = false;
                displayOff = false;
                DebugLog.Write("System resumed");
                break;
            case 0x8013 when payload != 0 && Marshal.PtrToStructure<Guid>(payload) == DisplayState &&
                                          Marshal.ReadInt32(payload, 16) >= 4:
                // 0 = off, 1 = on, 2 = dimmed; a dimmed display still shows the overlays.
                int display = Marshal.ReadInt32(payload, 20);
                if (displayOff != (display == 0))
                    DebugLog.Write($"Console display state {display}");
                displayOff = display == 0;
                break;
        }
    }

    public (PowerState State, bool ReduceMotion) Read(PowerMode mode)
    {
        bool haveStatus = Native.GetSystemPowerStatus(out var status);
        bool saving = mode switch
        {
            PowerMode.Always => true,
            PowerMode.OnBattery => haveStatus && status.AcLine == 0,
            PowerMode.OnLowBattery => haveStatus && (status.SystemStatus == 1 ||
                status.AcLine == 0 && (status.BatteryPercent <= 20 || (status.BatteryFlags & 6) != 0)),
            _ => false
        };
        bool reduceMotion = Native.SystemParametersInfo(0x1042, 0, out int animations, 0) && animations == 0;
        return (new(saving, suspended || displayOff), reduceMotion);
    }

    public void Dispose()
    {
        if (notification != 0)
            Native.UnregisterPowerSettingNotification(notification);
    }
}
