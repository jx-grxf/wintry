<div align="center">

<img src="docs/icon.png" width="128" height="128" alt="Wintry icon">

# Wintry

Snow, string lights and fireworks for macOS and Windows 11. Free, open source, drawn on the GPU at your display's refresh rate.

[![Release](https://img.shields.io/github/v/release/jx-grxf/wintry?label=release)](https://github.com/jx-grxf/wintry/releases/latest)
![macOS 14+](https://img.shields.io/badge/macOS-14%2B-111111)
![Windows 11](https://img.shields.io/badge/Windows-11-0078D4)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

**[Download for macOS](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3.dmg)** · **[Download for Windows 11](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3-win-x64-Setup.exe)** · [Windows on ARM](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3-win-arm64-Setup.exe)

[Install](#install) · [Windows docs](windows/README.md) · [Architecture](ARCHITECTURE.md) · [All releases](https://github.com/jx-grxf/wintry/releases) · [Report an issue](https://github.com/jx-grxf/wintry/issues/new)

</div>

> [!TIP]
> Drag a window and the snow on top of it slides off. Shake the pointer left and right to whip up a flurry.

<p align="center">
  <img src="docs/screenshots/panel.png" width="340" alt="Wintry's menu bar panel with switches for snow, menu bar lights, Dock lights and the pointer effect, a fireworks button and the snowfall slider">
</p>

## What it does

Both versions share the same scenes. The list below describes the Mac; [on Windows](#on-windows-11) the lights hang along the top of each screen and the taskbar, and the tray icon by the clock takes the place of the menu bar panel.

**Snow**
- Flakes fall in depth: small and soft far away, larger crystals up front, a few out-of-focus flakes drifting past.
- Wind with gusts that sweep across the screen.
- Snow settles on top of windows and along the bottom of the screen. A ragged layer with icicles hangs from the menu bar.
- Move or close a window and its snow falls off in clumps that can land again further down.
- The pointer pushes flakes aside and sweeps settled snow away.
- Shows above everything, above windows only, or on the desktop behind them.

**String lights**
- Along the menu bar on every screen and along the Dock, following it when it grows or shrinks.
- C9 or C7 bulbs, Edison bulbs with a glowing filament, fairy lights or glass globes in six colour sets: steady, twinkle, wave, chase or alternate.
- Lit bulbs throw coloured light onto the menu bar and the windows below. Now and then one flickers like a loose contact.
- Bulbs swing away or fade when the pointer comes close.
- Cable colour, thickness, swag width and depth.

**New Year**
- Fireworks over every screen at midnight on New Year's Eve: peonies, rings, willows, palms and crackling glitter, with a finale.
- A countdown to midnight in the menu bar panel on December 31.
- Launch a show any time from the panel, with ⌃⌥⌘F or from Shortcuts.

**Pointer**
- Snowfall, sparkles, confetti, a comet or fireworks that follow the pointer. They only run while it moves.

**Menu bar panel and Settings**
- Click a tile's symbol to switch snow, lights or the pointer; click the tile for its quick controls.
- Every preview in Settings runs the overlay's own renderer, so it looks exactly like the real thing.

**Shortcuts**
- Actions for the Shortcuts app: Set Snow, Set Lights, Start Snowstorm, Launch Fireworks and Pause Wintry. A snowstorm runs for as long as you ask and then returns to your own settings.
- Global keyboard shortcuts for snow, lights, pause and fireworks, all changeable in Settings.

**Light on the machine**
- One Metal draw call per overlay. Simulation and drawing run on their own thread, never on the main thread.
- Overlays run at 60 Hz by default; Settings offers the display maximum (120 or 144 Hz) or 30 Hz. The rate drops when nothing moves, and steady lights draw once and stop.
- Power saving halves the snow and caps at 30 Hz: always, on battery, or on low battery and in Low Power Mode.
- Settings → Energy shows the frame rate and the CPU and memory Wintry uses, measured live.
- Snow renders at half the Retina resolution. Overlays with nothing to draw give their buffers back.
- Everything pauses while the displays sleep.

**Privacy**
- The only network request is the update check against this repository's releases, which you can turn off in Settings.
- Settings stay in `UserDefaults` on your Mac.
- Snow on windows reads window positions from the public window list and needs no permission.
- Dock lights need Accessibility access, used only to read the Dock's position and size.

<table>
  <tr>
    <td><img src="docs/screenshots/settings-snow.png" alt="Snow settings with a live preview, presets and sliders"></td>
    <td><img src="docs/screenshots/settings-new-year.png" alt="New Year settings with a fireworks preview, midnight show and countdown switches"></td>
  </tr>
  <tr>
    <td><img src="docs/screenshots/settings-menu-bar.png" alt="Menu bar light settings with a live preview of the string"></td>
    <td><img src="docs/screenshots/settings-about.png" alt="About page with the app icon, version and links"></td>
  </tr>
</table>

## On Windows 11

- Snow settles on windows and slides off when you drag them, as on the Mac.
- String lights along the top of every screen and along the taskbar, secondary taskbars included.
- Five pointer trails, fireworks from the tray and the midnight show on New Year's Eve.
- Full-screen videos hide the effects on their own monitor only. Exclusive full-screen games pause everything.
- Direct3D 11 with one instanced draw per overlay, the same scene code as the previews in Settings.

Build steps, the debug log and the release workflow are in [windows/README.md](windows/README.md).

## Install

### macOS

1. Download [`Wintry-0.2.3.dmg`](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3.dmg).
2. Open it and drag Wintry into Applications.
3. Open Wintry. A short welcome lets you pick what to turn on.

Wintry is signed with a Developer ID and notarized by Apple. It lives in the menu bar: click the snowflake for the panel, the gear opens Settings. New versions arrive through the built-in updater.

### Windows 11

1. Download the installer for your PC: [`x64`](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3-win-x64-Setup.exe) for most PCs, [`ARM64`](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3-win-arm64-Setup.exe) for Snapdragon laptops and Windows on a Mac with Apple silicon.
2. Run it. Windows shows **Windows protected your PC** because the installer isn't code-signed: click **More info**, then **Run anyway**.
3. The welcome tour starts. Wintry then lives behind the snowflake by the clock; if it's hidden, open the **^** menu in the taskbar.

If Edge blocks the download as not commonly downloaded, open the download's **…** menu, choose **Keep**, then **Keep anyway**. Wintry checks this repository's releases for updates; you can turn that off in Settings.

> [!NOTE]
> Microsoft's own signing service takes individual developers only from the US and Canada, and a classic certificate costs a few hundred euros a year. Until that changes, the Windows builds stay unsigned. Every release is built by [GitHub Actions](https://github.com/jx-grxf/wintry/actions/workflows/windows-release.yml) from the tagged source.

## Requirements

- **macOS:** 14 Sonoma or later. On macOS 26 the panel, the welcome and the app icon use Liquid Glass. Building needs Xcode 26 or later.
- **Windows:** Windows 11 on x64 or ARM64. The .NET runtime and Windows App SDK ship with the installer. Building needs the .NET 8 SDK and Visual Studio's MSBuild on Windows.

## Keyboard shortcuts

| macOS | Windows | Action |
|---|---|---|
| ⌃⌥⌘S | Ctrl+Alt+Win+S | Snow on or off |
| ⌃⌥⌘L | Ctrl+Alt+Win+L | Lights on or off |
| ⌃⌥⌘P | Ctrl+Alt+Win+P | Pause everything |
| ⌃⌥⌘F | Ctrl+Alt+Win+F | Launch or stop fireworks |

All of them can be changed in Settings. In a Windows VM on a Mac, the Mac version catches these keys first; quit it or pick other shortcuts in one of the two.

## Development

```sh
swift build
swift test
script/build-app.sh && open build/Wintry.app
```

- `WINTRY_NEW_YEAR_IN=10 build/Wintry.app/Contents/MacOS/Wintry` moves midnight to ten seconds after launch, to try the countdown and the show.
- `WINTRY_MAX_FPS=60` caps the frame rate, which helps when comparing power use.
- `script/release.sh` builds the DMG, notarizes and staples it and writes the signed `appcast.xml`. It needs a Developer ID certificate, a `notarytool` keychain profile and the Sparkle key.

How the overlays, the render thread and the window tracking fit together is described in [ARCHITECTURE.md](ARCHITECTURE.md). The Windows app lives in [`windows/`](windows/README.md).

## License

MIT. See [LICENSE](LICENSE). Made in Austria by [Johannes Grof](https://github.com/jx-grxf).
