using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Wintry.Platform;

internal sealed class FrameClock : IDisposable
{
    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern SafeWaitHandle CreateWaitableTimerEx(nint attributes, string? name, uint flags, uint access);

    [DllImport("kernel32")]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, in long dueTime, int period,
        nint completion, nint argument, bool resume);

    private readonly EventWaitHandle? timer;
    private readonly WaitHandle[]? handles;
    private readonly AutoResetEvent changed;

    public FrameClock(AutoResetEvent changed)
    {
        this.changed = changed;
        // A regular thread timeout can round a 16.7 ms frame interval up by a system timer tick.
        var handle = CreateWaitableTimerEx(0, null, 2, 0x00100002);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return;
        }

        timer = new EventWaitHandle(false, EventResetMode.AutoReset) { SafeWaitHandle = handle };
        handles = [changed, timer];
    }

    public void Wait(double seconds)
    {
        long due = -(long)Math.Max(1, seconds * TimeSpan.TicksPerSecond);
        if (timer != null && SetWaitableTimer(timer.SafeWaitHandle, due, 0, 0, 0, false))
            WaitHandle.WaitAny(handles!);
        else
            changed.WaitOne(Math.Max(1, (int)Math.Ceiling(seconds * 1000)));
    }

    public void Dispose() => timer?.Dispose();
}
