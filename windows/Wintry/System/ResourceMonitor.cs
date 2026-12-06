using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Wintry.Platform;

internal sealed class ResourceMonitor : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        public uint Size, Faults;
        public nuint PeakWorkingSet, WorkingSet, PeakPagedPool, PagedPool, PeakNonPagedPool, NonPagedPool;
        public nuint Commit, PeakCommit, PrivateCommit, PrivateWorkingSet;
        public ulong SharedCommit;
    }

    [DllImport("kernel32")]
    private static extern bool K32GetProcessMemoryInfo(nint process, ref MemoryCounters counters, uint size);

    private readonly Process process = Process.GetCurrentProcess();
    private long timestamp = Stopwatch.GetTimestamp();
    private TimeSpan previousCpu;
    public string Reading { get; private set; } = "";

    public void Sample(double fps)
    {
        process.Refresh();
        var cpu = process.TotalProcessorTime;
        var now = Stopwatch.GetTimestamp();
        double seconds = Stopwatch.GetElapsedTime(timestamp, now).TotalSeconds;
        double percent = previousCpu == TimeSpan.Zero ? 0 :
            (cpu - previousCpu).TotalSeconds * 100 / Math.Max(0.001, seconds) / Environment.ProcessorCount;
        previousCpu = cpu;
        timestamp = now;
        var counters = new MemoryCounters { Size = (uint)Marshal.SizeOf<MemoryCounters>() };
        string memory = K32GetProcessMemoryInfo(process.Handle, ref counters, counters.Size)
            ? $"{counters.PrivateWorkingSet / 1_048_576d:0} MB"
            : $"{process.WorkingSet64 / 1_048_576d:0} MB total";
        Reading = $"{fps:0} Hz · {percent:0.0}% CPU · {memory}";
    }

    public void Dispose() => process.Dispose();
}
