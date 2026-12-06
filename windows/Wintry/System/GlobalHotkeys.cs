using Wintry.Core;

namespace Wintry.Platform;

internal sealed class GlobalHotkeys(nint hwnd) : IDisposable
{
    private readonly List<int> registered = [];
    public string? Error { get; private set; }

    public void Apply(HotkeySettings settings)
    {
        Dispose();
        var unavailable = new List<string>();
        Register(1, settings.Snow, "Snow");
        Register(2, settings.Lights, "Lights");
        Register(3, settings.Pause, "Pause");
        Register(4, settings.Fireworks, "Fireworks");
        Error = unavailable.Count > 0 ? $"Shortcut unavailable for {string.Join(", ", unavailable)}." : null;

        void Register(int id, Hotkey key, string name)
        {
            if (key.Key == 0)
                return;
            if (Native.RegisterHotKey(hwnd, id, (uint)key.Modifiers | 0x4000, key.Key))
                registered.Add(id);
            else
                unavailable.Add(name);
        }
    }

    public void Dispose()
    {
        foreach (int id in registered)
            Native.UnregisterHotKey(hwnd, id);
        registered.Clear();
    }
}
