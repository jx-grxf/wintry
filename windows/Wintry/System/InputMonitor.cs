using System.Numerics;
using System.Runtime.InteropServices;
using Wintry.Core;

namespace Wintry.Platform;

internal sealed class InputMonitor : IDisposable
{
    private readonly SharedState state;
    private readonly Action<PixelPoint> moved;
    private readonly Action dragging;
    private readonly Native.MouseProc callback;
    private readonly nint hook;

    public InputMonitor(SharedState state, Action<PixelPoint> moved, Action dragging)
    {
        this.state = state;
        this.moved = moved;
        this.dragging = dragging;
        callback = OnMouse;
        hook = Native.SetWindowsHookExW(14, callback, Native.GetModuleHandle(null), 0);
        Poll();
    }

    public void Poll(bool fallbackOnly = false)
    {
        if ((!fallbackOnly || hook == 0) && Native.GetCursorPos(out var point))
            SetCursor(point);
    }

    private void SetCursor(PixelPoint point)
    {
        state.CursorLocation = new Vector2(point.X, point.Y);
        moved(point);
    }

    private nint OnMouse(int code, nuint message, nint data)
    {
        if (code >= 0 && message == 0x0200)
        {
            SetCursor(Marshal.PtrToStructure<PixelPoint>(data));
            if ((Native.GetAsyncKeyState(1) & 0x8000) != 0)
                dragging();
        }
        return Native.CallNextHookEx(hook, code, message, data);
    }

    public void Dispose()
    {
        if (hook != 0)
            Native.UnhookWindowsHookEx(hook);
    }
}
