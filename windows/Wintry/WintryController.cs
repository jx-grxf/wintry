using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Dispatching;
using Wintry.Core;
using Wintry.Engine;
using Wintry.Platform;
using Wintry.UI;

namespace Wintry;

internal sealed class WintryController
{
    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wintry");
    private static readonly string SettingsPath = Path.Combine(SettingsDirectory, "settings.json");
    private readonly DispatcherQueue dispatcher;
    private readonly Action exit;
    private readonly SharedState state = new();
    private readonly MessageWindow messages;
    private readonly PowerMonitor power;
    private readonly GlobalHotkeys hotkeys;
    private readonly TrayIcon tray;
    private readonly DispatcherQueueTimer timer;
    private readonly DispatcherQueueTimer saveTimer;
    private readonly ResourceMonitor resource = new();
    private readonly WindowTracker tracker;
    private readonly OverlayManager? overlays;
    private readonly InputMonitor input;
    private readonly Updater updater = new();
    private TrayFlyoutWindow? flyout;
    private SettingsWindow? settingsWindow;
    private WelcomeWindow? welcome;
    private int ticks;
    private bool exiting;

    public WintrySettings Settings { get; private set; }
    public D3DContext? Gpu { get; }
    public bool Paused { get; private set; }
    public bool FireworksRunning => overlays?.FireworksRunning == true;
    public string Reading => resource.Reading;
    public string? Status { get; private set; }
    public string? HotkeyError => hotkeys.Error;
    public PixelRect? TrayBounds => tray.Bounds();
    public Updater Updater => updater;
    public event Action? Changed;
    public event Action? Sampled;

    public WintryController(DispatcherQueue dispatcher, Action exit)
    {
        this.dispatcher = dispatcher;
        this.exit = exit;
        Settings = Load();
        state.Update(w => w with { Settings = Settings });
        messages = new();
        power = new(messages.Handle);
        tray = new(messages.Handle);
        hotkeys = new(messages.Handle);
        tracker = new();
        try
        {
            Gpu = new D3DContext();
            overlays = new(Gpu, state, tracker, ReportRendererError);
        }
        catch (Exception ex)
        {
            ReportRendererError(ex);
        }
        input = new(state, p => overlays?.CursorMoved(p), tracker.Hurry);
        messages.Message = OnMessage;
        timer = dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(250);
        timer.Tick += (_, _) => Tick();
        saveTimer = dispatcher.CreateTimer();
        saveTimer.IsRepeating = false;
        saveTimer.Interval = TimeSpan.FromMilliseconds(350);
        saveTimer.Tick += (_, _) => Save();
    }

    public void Start()
    {
        RefreshPower();
        overlays?.ReloadDisplays();
        hotkeys.Apply(Settings.Hotkeys);
        timer.Start();
        if (!Settings.WelcomeSeen)
            ShowWelcome();
        if (Settings.CheckForUpdates)
            _ = CheckUpdates();
    }

    private WintrySettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<WintrySettings>(File.ReadAllText(SettingsPath), WintrySettings.JsonOptions) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Status = "Wintry couldn’t read its settings.";
            Trace.TraceError(ex.ToString());
        }
        return new();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            string staging = SettingsPath + ".tmp";
            File.WriteAllText(staging, JsonSerializer.Serialize(Settings, WintrySettings.JsonOptions));
            File.Move(staging, SettingsPath, true);
            if (Status == "Wintry couldn’t save its settings.")
                Status = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "Wintry couldn’t save its settings.";
            Trace.TraceError(ex.ToString());
            Sampled?.Invoke();
        }
    }

    public void Change(Func<WintrySettings, WintrySettings> update)
    {
        var next = update(Settings);
        if (next == Settings)
            return;
        bool shortcutsChanged = next.Hotkeys != Settings.Hotkeys;
        Settings = next;
        state.Update(w => w with { Settings = next });
        if (shortcutsChanged)
            hotkeys.Apply(next.Hotkeys);
        RefreshPower();
        overlays?.SettingsChanged();
        saveTimer.Stop();
        saveTimer.Start();
        Changed?.Invoke();
    }

    public bool Enabled(Feature kind) => kind switch
    {
        Feature.Snow => Settings.Snow.Enabled,
        Feature.TopLights => Settings.TopLights.Enabled,
        Feature.TaskbarLights => Settings.TaskbarLights.Enabled,
        Feature.Pointer => Settings.Pointer.Enabled,
        _ => FireworksRunning
    };

    public void Toggle(Feature kind, float fireworksDuration = 30)
    {
        if (kind == Feature.Fireworks)
        {
            if (state.Read().ReduceMotion)
                Status = "Fireworks are paused by Windows animation settings.";
            else
                overlays?.ToggleFireworks(fireworksDuration);
            Changed?.Invoke();
            Sampled?.Invoke();
            return;
        }

        Change(s => kind switch
        {
            Feature.Snow => s with { Snow = s.Snow with { Enabled = !s.Snow.Enabled } },
            Feature.TopLights => s with { TopLights = s.TopLights with { Enabled = !s.TopLights.Enabled } },
            Feature.TaskbarLights => s with { TaskbarLights = s.TaskbarLights with { Enabled = !s.TaskbarLights.Enabled } },
            Feature.Pointer => s with { Pointer = s.Pointer with { Enabled = !s.Pointer.Enabled } },
            _ => s
        });
    }

    public void TogglePause()
    {
        Paused = !Paused;
        tray.SetTip(Paused ? "Wintry (paused)" : "Wintry");
        overlays?.SetPaused(Paused);
        Changed?.Invoke();
    }

    public void ToggleFlyout()
    {
        if (flyout is not null)
        {
            flyout.Close();
            return;
        }
        flyout = new(this);
        flyout.Closed += (_, _) => flyout = null;
        flyout.Show();
    }

    public void ShowSettings()
    {
        flyout?.Close();
        if (settingsWindow is null)
        {
            settingsWindow = new(this);
            settingsWindow.Closed += (_, _) => settingsWindow = null;
        }
        settingsWindow.Activate();
    }

    public void ShowWelcome()
    {
        if (welcome is null)
        {
            welcome = new(this);
            welcome.Closed += (_, _) =>
            {
                welcome = null;
                if (!exiting)
                    Change(s => s with { WelcomeSeen = true });
            };
        }
        welcome.Activate();
    }

    public async Task CheckUpdates()
    {
        Status = null;
        await updater.CheckAsync();
        Sampled?.Invoke();
    }

    public async Task InstallUpdate()
    {
        Status = null;
        try { await updater.InstallAsync(); }
        catch (Exception ex)
        {
            Trace.TraceError(ex.ToString());
            Status = "Wintry couldn’t install the update. Try again later.";
            Sampled?.Invoke();
        }
    }

    private void RefreshPower()
    {
        var (powerState, reduced) = power.Read(Settings.PowerSaving);
        var world = state.Read();
        if (world.Power != powerState || world.ReduceMotion != reduced)
        {
            state.Update(w => w with { Power = powerState, ReduceMotion = reduced });
            overlays?.SettingsChanged();
        }
    }

    private void Tick()
    {
        input.Poll(fallbackOnly: true);
        RefreshPower();
        bool before = FireworksRunning;
        overlays?.Tick();
        if (before != FireworksRunning)
            Changed?.Invoke();
        if (++ticks % 4 == 0)
        {
            resource.Sample(overlays?.FramesPerSecond ?? 0);
            Sampled?.Invoke();
        }
    }

    private void OnMessage(uint message, nuint wp, nint lp)
    {
        if (message == MessageWindow.OpenMessage)
            dispatcher.TryEnqueue(() => { if (flyout is null) ToggleFlyout(); });
        else if (message == MessageWindow.ShellMessage)
            dispatcher.TryEnqueue(() => { tray.Add(); overlays?.ShellRestarted(); });
        else if (message is 0x007E or 0x02E0 or 0x001A)
            dispatcher.TryEnqueue(() => { RefreshPower(); overlays?.ReloadDisplays(); });
        else if (message == 0x0218)
        {
            power.OnBroadcast(wp, lp);
            dispatcher.TryEnqueue(Tick);
        }
        else if (message == 0x0312)
            dispatcher.TryEnqueue(() =>
            {
                switch (wp)
                {
                    case 1: Toggle(Feature.Snow); break;
                    case 2:
                        bool enabled = Settings.TopLights.Enabled || Settings.TaskbarLights.Enabled;
                        Change(s => s with
                        {
                            TopLights = s.TopLights with { Enabled = !enabled },
                            TaskbarLights = s.TaskbarLights with { Enabled = false }
                        });
                        break;
                    case 3: TogglePause(); break;
                    case 4: Toggle(Feature.Fireworks); break;
                }
            });
        else if (message == TrayIcon.Message)
        {
            int signal = (int)(lp & 0xFFFF);
            if (signal is 0x0400 or 0x0401)
                dispatcher.TryEnqueue(ToggleFlyout);
            else if (signal == 0x007B)
                dispatcher.TryEnqueue(() =>
                {
                    switch (tray.ShowMenu(Paused))
                    {
                        case 1: if (flyout is null) ToggleFlyout(); break;
                        case 2: TogglePause(); break;
                        case 3: ShowSettings(); break;
                        case 4: Quit(); break;
                    }
                });
        }
    }

    private void ReportRendererError(Exception ex)
    {
        Trace.TraceError(ex.ToString());
        DebugLog.Write($"Renderer error: {ex}");
        dispatcher.TryEnqueue(() =>
        {
            Status = "An effect couldn’t start. Try restarting Wintry.";
            Sampled?.Invoke();
        });
    }

    public void Quit()
    {
        if (exiting)
            return;
        exiting = true;
        timer.Stop();
        if (saveTimer.IsRunning)
        {
            saveTimer.Stop();
            Save();
        }
        welcome?.Close();
        settingsWindow?.Close();
        flyout?.Close();
        input.Dispose();
        overlays?.Dispose();
        tracker.Dispose();
        Gpu?.Dispose();
        resource.Dispose();
        hotkeys.Dispose();
        tray.Dispose();
        power.Dispose();
        messages.Dispose();
        exit();
    }
}
